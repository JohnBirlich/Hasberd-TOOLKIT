using System.Text.Encodings.Web;
using System.Text.Json;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Sequential installation manager.
/// Exit code contract:
/// - 0 => Succeeded
/// - 3010 / 1641 => SucceededRebootRequired
/// - 1602 / 1223 => CancelledByUser
/// - null (delegated handle) => LaunchedUnverified (never falsely reported as installed)
/// - any other non-zero => Failed
/// </summary>
public sealed class InstallationQueueService : IInstallationQueueService
{
    private const int MaxHistoryRecords = 500;

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IPathService _paths;
    private readonly IAppAvailabilityService _availability;
    private readonly IProcessRunner _runner;
    private readonly ILoggerService _logger;
    private readonly IMissingAppsDownloadService? _missingDownloader;
    private readonly Func<string, SourceEntry?>? _sourceLookup;
    private readonly IFileVerificationService _verification;
    private readonly Func<InstallQueueItem, FileSecurityAssessment, Task<bool>>? _confirmUnsignedAsync;
    private readonly UnsignedFileApprovalStore _approvalStore;
    private readonly Lock _historyLock = new();

    private int _runningState;
    private volatile bool _stopRequested;

    public InstallationQueueService(
        IPathService paths,
        IAppAvailabilityService availability,
        IProcessRunner runner,
        ILoggerService logger,
        IMissingAppsDownloadService? missingDownloader = null,
        Func<string, SourceEntry?>? sourceLookup = null,
        IFileVerificationService? verification = null,
        Func<InstallQueueItem, FileSecurityAssessment, Task<bool>>? confirmUnsignedAsync = null,
        UnsignedFileApprovalStore? approvalStore = null)
    {
        _paths = paths;
        _availability = availability;
        _runner = runner;
        _logger = logger;
        _missingDownloader = missingDownloader;
        _sourceLookup = sourceLookup;
        _verification = verification ?? new FileVerificationService();
        _confirmUnsignedAsync = confirmUnsignedAsync;
        _approvalStore = approvalStore ?? new UnsignedFileApprovalStore();
    }

    public bool IsRunning => Volatile.Read(ref _runningState) != 0;
    public bool IsStopRequested => _stopRequested;

    public void RequestStopAfterCurrent()
    {
        if (IsRunning && !_stopRequested)
        {
            _stopRequested = true;
            _logger.Warn("InstallQueue", "Запрошена остановка очереди. Текущий установщик завершит работу штатно (без принудительного закрытия).");
        }
    }

    public async Task<InstallQueueProgress> ExecuteQueueAsync(
        IReadOnlyList<InstallQueueItem> items,
        InstallExecutionOptions options,
        IProgress<InstallQueueProgress>? progress = null,
        Action<InstallQueueItem>? onItemUpdated = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(options);

        // Atomic CAS prevents duplicate concurrent execution from rapid double-clicks.
        if (Interlocked.CompareExchange(ref _runningState, 1, 0) != 0)
        {
            throw new InvalidOperationException("Очередь установки уже выполняется.");
        }

        _stopRequested = false;

        int total = items.Count;
        int succeeded = 0;
        int failed = 0;
        int skipped = 0;

        _logger.Info("InstallQueue", $"Запуск очереди установки: элементов {total}, тихий режим при поддержке: {(options.PreferSilentWhenSupported ? "Да" : "Нет")}.");

        try
        {
            for (int i = 0; i < total; i++)
            {
                InstallQueueItem item = items[i];

                if (_stopRequested)
                {
                    item.Status = InstallItemStatus.StoppedBeforeStart;
                    item.StatusMessage = "Остановлено пользователем до запуска";
                    item.CompletedAt = DateTime.Now;
                    skipped++;
                    onItemUpdated?.Invoke(item);
                    RecordItemHistory(item, "Stopped");
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                    continue;
                }

                // Skip entries that are already completed unless user explicitly re-queued them.
                if (item.Status is InstallItemStatus.Succeeded or InstallItemStatus.SucceededRebootRequired)
                {
                    succeeded++;
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                    continue;
                }

                // The built-in runtime package must use the exact same pinned validation
                // as the dedicated page, never the ordinary optional unsigned-file gate.
                if (VcRuntimesService.IsDedicatedRuntime(item.Entry))
                {
                    item.Status = InstallItemStatus.Running;
                    item.StartedAt = DateTime.Now;
                    item.StatusMessage = "Проверка целостности комплекта Visual C++ Runtimes...";
                    onItemUpdated?.Invoke(item);
                    ReportProgress(progress, i, total, succeeded, failed, skipped, item, isRunning: true);

                    var runtimes = new VcRuntimesService(_paths, _runner, this, _logger);
                    var runtimeResult = await runtimes.RunInstallAllAsync(item.RunAsAdmin, item.ProfileKey).ConfigureAwait(false);
                    item.CompletedAt = DateTime.Now;
                    item.ExitCode = runtimeResult.ExitCode;
                    item.StatusMessage = runtimeResult.Summary;
                    item.AppliedArguments = runtimeResult.Arguments;
                    item.Status = runtimeResult.VerificationBlocked ? InstallItemStatus.BlockedSecurity
                        : runtimeResult.CancelledByUser ? InstallItemStatus.CancelledByUser
                        : runtimeResult.ExitCode is 3010 or 1641 && runtimeResult.Succeeded ? InstallItemStatus.SucceededRebootRequired
                        : runtimeResult.Succeeded ? InstallItemStatus.Succeeded
                        : runtimeResult.ProcessStarted && runtimeResult.ExitCode is null ? InstallItemStatus.LaunchedUnverified
                        : InstallItemStatus.Failed;
                    if (runtimeResult.Succeeded) succeeded++;
                    else if (item.Status is InstallItemStatus.CancelledByUser or InstallItemStatus.LaunchedUnverified) skipped++;
                    else failed++;
                    if (runtimeResult.VerificationBlocked)
                        RecordItemHistory(item, "BlockedSecurity");
                    onItemUpdated?.Invoke(item);
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                    continue;
                }

                if (item.Entry.ParsedProgramType == ProgramType.Portable &&
                    TryResolvePortableSource(item.Entry, out string? portableSource))
                {
                    item.Status = InstallItemStatus.Running;
                    item.StartedAt = DateTime.Now;
                    item.StatusMessage = "Копирование Portable-папки на рабочий стол...";
                    onItemUpdated?.Invoke(item);
                    ReportProgress(progress, i, total, succeeded, failed, skipped, item, isRunning: true);

                    string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    if (string.IsNullOrWhiteSpace(desktop))
                    {
                        desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop");
                    }

                    PortableDeploymentResult deployment = await Task.Run(() =>
                        PortableDeploymentService.Deploy(portableSource!, desktop, item.Entry.Name)).ConfigureAwait(false);
                    item.CompletedAt = DateTime.Now;
                    item.ExitCode = deployment.IsSuccess ? 0 : null;
                    item.Status = deployment.IsSuccess ? InstallItemStatus.Succeeded : InstallItemStatus.Failed;
                    item.StatusMessage = deployment.IsSuccess
                        ? $"Скопировано на рабочий стол: {deployment.DestinationPath}"
                        : $"Не удалось скопировать Portable-папку: {deployment.Message}";
                    item.ResolvedExecutablePath = portableSource;
                    if (deployment.IsSuccess) succeeded++; else failed++;
                    onItemUpdated?.Invoke(item);
                    RecordItemHistory(item, "PortableCopy");
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                    continue;
                }

                string? exePath = ResolveExecutable(item);
                bool resolvedByDownload = false;
                string? downloadedExecutableHash = null;
                if ((string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) &&
                    options.DownloadMissingFromOfficialSources &&
                    _missingDownloader is not null)
                {
                    item.Status = InstallItemStatus.Running;
                    item.StartedAt = DateTime.Now;
                    item.StatusMessage = "Файла нет на флешке — загрузка с официального сайта...";
                    onItemUpdated?.Invoke(item);
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);

                    SourceEntry? src = _sourceLookup?.Invoke(item.Entry.EffectiveSourceId);
                    var dlProg = new Progress<DownloadProgressInfo>(p =>
                    {
                        item.StatusMessage = p.TotalBytes.HasValue
                            ? $"Загрузка с оф. сайта: {ByteSizeFormatter.Format(p.BytesReceived)} / {ByteSizeFormatter.Format(p.TotalBytes.Value)} ({p.Percent:0.#}%)"
                            : $"Загрузка с оф. сайта: {ByteSizeFormatter.Format(p.BytesReceived)}...";
                        onItemUpdated?.Invoke(item);
                    });

                    BatchDownloadItemResult dlRes = await _missingDownloader.DownloadSingleMissingAsync(
                        item.Entry,
                        src,
                        new BatchDownloadOptions(AutoExtractPortableZips: options.AutoExtractPortableZips),
                        dlProg).ConfigureAwait(false);

                    if (dlRes.IsSuccess && !string.IsNullOrWhiteSpace(dlRes.ResolvedExecutablePath) &&
                        !FileVerificationService.IsArchiveContainer(dlRes.ResolvedExecutablePath) &&
                        File.Exists(dlRes.ResolvedExecutablePath))
                    {
                        exePath = dlRes.ResolvedExecutablePath;
                        if (!string.IsNullOrWhiteSpace(exePath))
                        {
                            ApplyVariantMetadataForResolvedPath(item, exePath);
                        }
                        resolvedByDownload = dlRes.Status == BatchDownloadItemStatus.Downloaded;
                        downloadedExecutableHash = dlRes.ExpectedSha256;
                        item.VerificationResult = dlRes.Verification;
                        item.StatusMessage = $"Загружено ({dlRes.SourceUsed}) — проверка безопасности перед запуском...";
                        onItemUpdated?.Invoke(item);
                    }
                    else
                    {
                        item.VerificationResult = dlRes.Verification;
                        item.Status = dlRes.Status switch
                        {
                            BatchDownloadItemStatus.BlockedSecurity => InstallItemStatus.BlockedSecurity,
                            BatchDownloadItemStatus.Failed => InstallItemStatus.Failed,
                            _ => InstallItemStatus.SkippedMissing
                        };
                        item.StatusMessage = dlRes.Status switch
                        {
                            BatchDownloadItemStatus.BlockedSecurity => $"Заблокировано проверкой безопасности — {dlRes.Message}",
                            BatchDownloadItemStatus.SkippedUserFile => "Пользовательский файл отсутствует на флешке — пропущено",
                            BatchDownloadItemStatus.ManualWebsiteRequired => "Нет прямой ссылки (требуется ручная загрузка с оф. сайта) — пропущено",
                            BatchDownloadItemStatus.Downloaded => "Скачан архив, но установщик не распакован или не найден — пропущено",
                            _ => $"Не удалось скачать с оф. сайта — переход к следующему ({dlRes.Message})"
                        };
                        item.CompletedAt = DateTime.Now;
                        item.ExitCode = null;
                        if (item.Status is InstallItemStatus.Failed or InstallItemStatus.BlockedSecurity) failed++; else skipped++;
                        _logger.Warn("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
                        onItemUpdated?.Invoke(item);
                        string historyMode = item.Status switch
                        {
                            InstallItemStatus.BlockedSecurity => "BlockedSecurity",
                            InstallItemStatus.Failed => "DownloadFailed",
                            _ => "Skipped"
                        };
                        RecordItemHistory(item, historyMode);
                        ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                        continue;
                    }
                }

                if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                {
                    item.Status = InstallItemStatus.SkippedMissing;
                    item.StatusMessage = "Установщик не найден на USB — пропущено";
                    item.StartedAt = DateTime.Now;
                    item.CompletedAt = item.StartedAt;
                    item.ExitCode = null;
                    skipped++;
                    _logger.Warn("InstallQueue", $"Пропущено «{item.Entry.Name}»: файл не найден ({item.OverrideExecutableRelativePath ?? item.Entry.EffectiveExecutablePath}).");
                    onItemUpdated?.Invoke(item);
                    RecordItemHistory(item, "Skipped");
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                    continue;
                }

                // Mandatory pre-launch security gate: SHA-256 + Authenticode policy (cannot be bypassed by any option or caller).
                {
                    item.Status = InstallItemStatus.Running;
                    item.StartedAt ??= DateTime.Now;
                    item.ResolvedExecutablePath = exePath;
                    item.StatusMessage = "Проверка SHA-256 и цифровой подписи Authenticode...";
                    onItemUpdated?.Invoke(item);

                    SourceEntry? itemSource = _sourceLookup?.Invoke(item.Entry.EffectiveSourceId);
                    // A completed download already resolved its digest scope. Do not
                    // fall back to archive metadata when launching an extracted executable.
                    string? expectedSha = resolvedByDownload
                        ? downloadedExecutableHash
                        : (!string.IsNullOrWhiteSpace(item.ExpectedSha256)
                            ? item.ExpectedSha256
                            : (!string.IsNullOrWhiteSpace(item.Entry.Sha256) ? item.Entry.Sha256 : itemSource?.Sha256));
                    string? expectedPublisher = itemSource?.Publisher;

                    FileVerificationResult verification;
                    try
                    {
                        verification = await _verification.VerifyFileAsync(
                            exePath,
                            string.IsNullOrWhiteSpace(expectedSha) ? null : expectedSha,
                            expectedPublisher).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        verification = new FileVerificationResult(
                            FilePath: exePath,
                            FileExists: File.Exists(exePath),
                            FileSizeBytes: 0,
                            ActualSha256: null,
                            ExpectedSha256: expectedSha,
                            HashMatches: null,
                            SignatureStatus: SignatureStatus.Error,
                            SignerSubject: null,
                            SignerIssuer: null,
                            PublisherMatches: null,
                            Summary: $"Исключение при проверке файла: {ex.Message}",
                            TrustDiagnostic: ex.Message);
                    }

                    item.VerificationResult = verification;
                    FileSecurityAssessment assessment = SecurityGatePolicy.Evaluate(
                        verification,
                        requirePublisherMatch: !string.IsNullOrWhiteSpace(expectedPublisher));

                    if (assessment.IsHardBlocked)
                    {
                        item.Status = InstallItemStatus.BlockedSecurity;
                        item.StatusMessage = assessment.UserReason;
                        item.CompletedAt = DateTime.Now;
                        item.ExitCode = null;
                        failed++;
                        _logger.Error("InstallQueue", $"ЗАБЛОКИРОВАНО «{item.Entry.Name}» ({exePath}): {assessment.UserReason} | {verification.Summary}");
                        onItemUpdated?.Invoke(item);
                        RecordItemHistory(item, "BlockedSecurity");
                        ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                        continue;
                    }

                    if (assessment.RequiresExplicitConfirmation)
                    {
                        bool approved = _approvalStore.IsApproved(exePath, verification.ActualSha256);
                        if (!approved)
                        {
                            if (_confirmUnsignedAsync is not null)
                            {
                                item.StatusMessage = "Ожидание подтверждения запуска неподписанного файла...";
                                onItemUpdated?.Invoke(item);
                                approved = await _confirmUnsignedAsync(item, assessment).ConfigureAwait(false);
                            }

                            if (approved && !string.IsNullOrWhiteSpace(verification.ActualSha256))
                            {
                                _approvalStore.RecordApproval(exePath, verification.ActualSha256);
                                _logger.Warn("InstallQueue", $"Пользователь явно подтвердил запуск неподписанного файла «{item.Entry.Name}» ({Path.GetFileName(exePath)}, SHA-256: {verification.ActualSha256}).");
                            }
                        }

                        if (!approved)
                        {
                            item.Status = InstallItemStatus.CancelledByUser;
                            item.StatusMessage = "Запуск неподписанного файла отклонён пользователем (подтверждение не получено).";
                            item.CompletedAt = DateTime.Now;
                            item.ExitCode = null;
                            skipped++;
                            _logger.Warn("InstallQueue", $"Отклонён запуск неподписанного файла «{item.Entry.Name}» ({exePath}).");
                            onItemUpdated?.Invoke(item);
                            RecordItemHistory(item, "UnsignedDeclined");
                            ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                            continue;
                        }
                    }
                    else
                    {
                        _logger.Info("InstallQueue", $"Проверка безопасности пройдена для «{item.Entry.Name}»: {verification.Summary}");
                    }
                }

                string workingDir = ResolveWorkingDirectory(item.Entry, exePath);
                string variantArgs = item.ResolvedVariantArguments ?? item.Entry.Arguments ?? string.Empty;
                string variantSilentArgs = item.ResolvedVariantSilentArguments ?? item.Entry.SilentArguments ?? string.Empty;
                bool variantSupportsSilent = item.ResolvedVariantSupportsSilentInstall ?? item.Entry.SupportsSilentInstall;
                bool variantRunAsAdmin = item.ResolvedVariantRunAsAdmin ?? item.Entry.RunAsAdmin;
                bool canSilent = (options.PreferSilentWhenSupported || item.UseSilentMode) &&
                                 variantSupportsSilent &&
                                 !string.IsNullOrWhiteSpace(variantSilentArgs);

                bool isMsi = Path.GetExtension(exePath).Equals(".msi", StringComparison.OrdinalIgnoreCase);
                bool isBatch = Path.GetExtension(exePath).Equals(".bat", StringComparison.OrdinalIgnoreCase) ||
                               Path.GetExtension(exePath).Equals(".cmd", StringComparison.OrdinalIgnoreCase);

                string launchFile;
                string launchArgs;
                string modeLabel;

                if (isMsi)
                {
                    launchFile = "msiexec.exe";
                    string msiExtra = canSilent
                        ? variantSilentArgs.Trim()
                        : variantArgs.Trim();
                    launchArgs = string.IsNullOrWhiteSpace(msiExtra)
                        ? $"/i \"{exePath}\""
                        : $"/i \"{exePath}\" {msiExtra}";
                    modeLabel = canSilent ? "Silent (MSI)" : "Interactive (MSI)";
                }
                else if (isBatch)
                {
                    // Never send blind Enter keypresses; run the batch file natively from its own folder.
                    launchFile = OperatingSystem.IsWindows() ? "cmd.exe" : exePath;
                    string batExtra = variantArgs.Trim();
                    launchArgs = OperatingSystem.IsWindows()
                        ? (string.IsNullOrWhiteSpace(batExtra)
                            ? $"/c \"\"{exePath}\"\""
                            : $"/c \"\"{exePath}\" {batExtra}\"")
                        : batExtra;
                    modeLabel = "Interactive (BAT)";
                }
                else
                {
                    launchFile = exePath;
                    launchArgs = canSilent
                        ? variantSilentArgs.Trim()
                        : variantArgs.Trim();
                    modeLabel = canSilent ? "Silent" : "Interactive";
                }

                item.ResolvedExecutablePath = exePath;
                item.WorkingDirectory = workingDir;
                item.AppliedArguments = launchArgs;
                item.StartedAt = DateTime.Now;
                item.CompletedAt = null;
                item.ExitCode = null;
                item.Status = InstallItemStatus.Running;
                item.StatusMessage = canSilent
                    ? $"Выполняется тихая установка ({variantSilentArgs.Trim()})..."
                    : "Выполняется интерактивная установка...";

                onItemUpdated?.Invoke(item);
                ReportProgress(progress, i, total, succeeded, failed, skipped, item, isRunning: true);

                bool elevate = item.RunAsAdmin || variantRunAsAdmin;
                string relDisplay = _paths.IsOnSameDrive(exePath) ? _paths.ToPortablePath(exePath).Path : exePath;
                _logger.Info("InstallQueue", $"[{i + 1}/{total}] Запуск «{item.Entry.Name}» ({modeLabel}, Admin={elevate}): {relDisplay} | WD: {workingDir} | Args: {launchArgs}");

                var request = new ProcessRunRequest(
                    FileName: launchFile,
                    Arguments: launchArgs,
                    WorkingDirectory: workingDir,
                    RunAsAdmin: elevate,
                    CaptureOutput: false);

                ProcessRunResult runResult = await _runner.RunAndWaitAsync(request).ConfigureAwait(false);
                item.CompletedAt = DateTime.Now;
                item.ExitCode = runResult.ExitCode;

                ClassifyOutcome(item, runResult, ref succeeded, ref failed, ref skipped);
                onItemUpdated?.Invoke(item);
                RecordItemHistory(item, modeLabel);
                ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _runningState, 0);
        }

        var finalProgress = new InstallQueueProgress(
            CurrentIndex: total,
            TotalCount: total,
            SucceededCount: succeeded,
            FailedCount: failed,
            SkippedCount: skipped,
            Percent: total > 0 ? 100.0 : 0.0,
            ActiveItem: null,
            IsRunning: false,
            StopRequested: _stopRequested);

        progress?.Report(finalProgress);
        _logger.Info("InstallQueue", $"Очередь завершена. Успешно: {succeeded}, ошибок: {failed}, пропущено/остановлено: {skipped}.");
        return finalProgress;
    }

    public IReadOnlyList<InstallHistoryRecord> LoadHistory()
    {
        lock (_historyLock)
        {
            try
            {
                if (!File.Exists(_paths.InstallHistoryPath))
                {
                    return [];
                }

                string json = File.ReadAllText(_paths.InstallHistoryPath);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return [];
                }

                InstallHistoryConfig? parsed = JsonSerializer.Deserialize<InstallHistoryConfig>(json, ReadOptions);
                return parsed?.Records is { Count: > 0 }
                    ? parsed.Records.AsReadOnly()
                    : [];
            }
            catch (Exception ex)
            {
                _logger.Warn("InstallHistory", $"Не удалось прочитать install-history.json: {ex.Message}");
                return [];
            }
        }
    }

    public void AppendHistoryRecord(InstallHistoryRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        lock (_historyLock)
        {
            try
            {
                Directory.CreateDirectory(_paths.LogsDirectory);
                var records = new List<InstallHistoryRecord> { record };

                if (File.Exists(_paths.InstallHistoryPath))
                {
                    try
                    {
                        string existing = File.ReadAllText(_paths.InstallHistoryPath);
                        InstallHistoryConfig? parsed = JsonSerializer.Deserialize<InstallHistoryConfig>(existing, ReadOptions);
                        if (parsed?.Records is not null)
                        {
                            records.AddRange(parsed.Records.Take(MaxHistoryRecords - 1));
                        }
                    }
                    catch
                    {
                        // Keep the new record even if an older history file was malformed.
                    }
                }

                var payload = new InstallHistoryConfig { Records = records };
                string json = JsonSerializer.Serialize(payload, WriteOptions) + Environment.NewLine;
                AtomicFileWriter.WriteAllText(_paths.InstallHistoryPath, json);
            }
            catch (Exception ex)
            {
                _logger.Warn("InstallHistory", $"Не удалось сохранить запись в install-history.json: {ex.Message}");
            }
        }
    }

    public bool ClearHistory(out string? errorMessage)
    {
        lock (_historyLock)
        {
            try
            {
                Directory.CreateDirectory(_paths.LogsDirectory);
                var payload = new InstallHistoryConfig { Records = [] };
                string json = JsonSerializer.Serialize(payload, WriteOptions) + Environment.NewLine;
                AtomicFileWriter.WriteAllText(_paths.InstallHistoryPath, json);
                _logger.Info("InstallHistory", "История установок очищена пользователем.");
                errorMessage = null;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errorMessage = ex.Message;
                return false;
            }
        }
    }

    private bool TryResolvePortableSource(AppEntry entry, out string? sourceFolder)
    {
        sourceFolder = null;
        var configuredPaths = new List<string?> { entry.Path, entry.MainExecutable };
        if (entry.Variants is not null)
        {
            foreach (AppVariant variant in entry.Variants)
            {
                if (variant.ParsedProgramType == ProgramType.Portable)
                {
                    configuredPaths.Add(variant.Path);
                    configuredPaths.Add(variant.MainExecutable);
                }
            }
        }

        foreach (string? configuredPath in configuredPaths)
        {
            string? resolved = _paths.TryResolvePath(configuredPath);
            if (string.IsNullOrWhiteSpace(resolved)) continue;
            string candidate = Path.GetFullPath(resolved);
            if (File.Exists(candidate) ||
                (!Directory.Exists(candidate) && Path.GetExtension(candidate).Equals(".exe", StringComparison.OrdinalIgnoreCase)))
            {
                candidate = Path.GetDirectoryName(candidate) ?? candidate;
            }

            for (int depth = 0; depth < 5 && !string.IsNullOrWhiteSpace(candidate); depth++)
            {
                if (string.Equals(Path.GetFileName(candidate), "Portable", StringComparison.OrdinalIgnoreCase) &&
                    Directory.Exists(candidate))
                {
                    sourceFolder = candidate;
                    return true;
                }

                string possiblePortable = Path.Combine(candidate, "Portable");
                if (Directory.Exists(possiblePortable))
                {
                    sourceFolder = possiblePortable;
                    return true;
                }

                string? parent = Path.GetDirectoryName(candidate);
                if (string.Equals(parent, candidate, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    break;
                candidate = parent ?? string.Empty;
            }
        }

        return false;
    }

    private string? ResolveExecutable(InstallQueueItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.OverrideExecutableRelativePath))
        {
            string? overridden = _paths.TryResolvePath(item.OverrideExecutableRelativePath);
            if (!string.IsNullOrWhiteSpace(overridden))
            {
                ApplyVariantMetadataForResolvedPath(item, overridden);
            }
            return overridden;
        }

        bool preferInstaller = item.Entry.ParsedProgramType == ProgramType.Installer || item.Entry.IsBrowser;

        // Prefer the explicit canonical MainExecutable first so a stray/alphabetically-earlier EXE
        // inside the same Installer/ folder can never silently hijack execution.
        if (!string.IsNullOrWhiteSpace(item.Entry.MainExecutable))
        {
            string? explicitMain = _paths.TryResolvePath(item.Entry.MainExecutable);
            if (!string.IsNullOrWhiteSpace(explicitMain) && File.Exists(explicitMain))
            {
                ApplyVariantMetadataForResolvedPath(item, explicitMain);
                // If primary is not the preferred type but a preferred-type variant exists, use it.
                if (preferInstaller && item.Entry.ParsedProgramType != ProgramType.Installer)
                {
                    string? preferred = ResolvePreferredVariantExecutable(item, preferInstaller);
                    if (!string.IsNullOrWhiteSpace(preferred))
                    {
                        ApplyVariantMetadataForResolvedPath(item, preferred);
                        return preferred;
                    }
                }
                return explicitMain;
            }
        }

        // Next check explicit declared legacy aliases (e.g. StarDesk.exe, OfficeProPlus.exe, torbrowser-install-win64.exe).
        foreach (string alias in item.Entry.AdditionalExecutables)
        {
            if (string.IsNullOrWhiteSpace(alias)) continue;
            string? resolvedAlias = _paths.TryResolvePath(alias);
            if (!string.IsNullOrWhiteSpace(resolvedAlias) && File.Exists(resolvedAlias))
            {
                ApplyVariantMetadataForResolvedPath(item, resolvedAlias);
                return resolvedAlias;
            }
        }

        // Try variants (supports entries where primary is missing but an alternative exists).
        string? fromVariant = ResolvePreferredVariantExecutable(item, preferInstaller);
        if (!string.IsNullOrWhiteSpace(fromVariant))
        {
            ApplyVariantMetadataForResolvedPath(item, fromVariant);
            return fromVariant;
        }

        var snap = _availability.Inspect(item.Entry);
        string? fromSnapshot = preferInstaller
            ? (snap.InstallerExecutablePath ?? snap.ResolvedPrimaryExecutable)
            : snap.ResolvedPrimaryExecutable;

        if (!string.IsNullOrWhiteSpace(fromSnapshot))
        {
            ApplyVariantMetadataForResolvedPath(item, fromSnapshot);
        }

        return fromSnapshot;
    }

    private string? ResolvePreferredVariantExecutable(InstallQueueItem item, bool preferInstaller)
    {
        var variants = item.Entry.GetEffectiveVariants();
        // Prefer requested type, then any available.
        foreach (bool passPreferred in new[] { true, false })
        {
            foreach (AppVariant variant in variants)
            {
                bool isInstaller = variant.ParsedProgramType == ProgramType.Installer;
                if (passPreferred && preferInstaller != isInstaller) continue;

                string? candidate = ResolveVariantExecutablePath(variant);
                if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private string? ResolveVariantExecutablePath(AppVariant variant)
    {
        if (!string.IsNullOrWhiteSpace(variant.MainExecutable))
        {
            string? main = _paths.TryResolvePath(variant.MainExecutable);
            if (!string.IsNullOrWhiteSpace(main) && File.Exists(main)) return main;
        }

        if (!string.IsNullOrWhiteSpace(variant.Path))
        {
            string? path = _paths.TryResolvePath(variant.Path);
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) return path;
        }

        return null;
    }

    private void ApplyVariantMetadataForResolvedPath(InstallQueueItem item, string resolvedPath)
    {
        AppVariant? match = null;
        foreach (AppVariant variant in item.Entry.GetEffectiveVariants())
        {
            string? candidate = ResolveVariantExecutablePath(variant);
            if (!string.IsNullOrWhiteSpace(candidate) &&
                string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(resolvedPath), StringComparison.OrdinalIgnoreCase))
            {
                match = variant;
                break;
            }
        }

        // Fallback: if we couldn't match by exact path, use primary entry metadata.
        match ??= new AppVariant
        {
            ProgramType = item.Entry.ProgramType,
            Path = item.Entry.Path,
            MainExecutable = item.Entry.MainExecutable,
            Arguments = item.Entry.Arguments,
            SilentArguments = item.Entry.SilentArguments,
            SupportsSilentInstall = item.Entry.SupportsSilentInstall,
            RunAsAdmin = item.Entry.RunAsAdmin
        };

        item.ResolvedVariantProgramType = match.ProgramType;
        item.ResolvedVariantArguments = match.Arguments ?? string.Empty;
        item.ResolvedVariantSilentArguments = match.SilentArguments ?? string.Empty;
        item.ResolvedVariantSupportsSilentInstall = match.SupportsSilentInstall;
        item.ResolvedVariantRunAsAdmin = match.RunAsAdmin ?? (match.ParsedProgramType == ProgramType.Installer);
    }

    private string ResolveWorkingDirectory(AppEntry entry, string resolvedExePath)
    {
        if (!string.IsNullOrWhiteSpace(entry.WorkingDirectory))
        {
            string? custom = _paths.TryResolvePath(entry.WorkingDirectory);
            if (custom is not null && Directory.Exists(custom))
            {
                return custom;
            }
        }

        return Path.GetDirectoryName(resolvedExePath) ?? _paths.BaseDirectory;
    }

    private void ClassifyOutcome(
        InstallQueueItem item,
        ProcessRunResult result,
        ref int succeeded,
        ref int failed,
        ref int skipped)
    {
        if (result.CancelledByUac || result.ExitCode is 1602 or 1223)
        {
            item.Status = InstallItemStatus.CancelledByUser;
            item.StatusMessage = result.CancelledByUac
                ? "Отменено пользователем (UAC)"
                : $"Установка отменена пользователем (код {result.ExitCode})";
            skipped++;
            _logger.Warn("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
            return;
        }

        if (!result.Started)
        {
            item.Status = InstallItemStatus.Failed;
            item.StatusMessage = string.IsNullOrWhiteSpace(result.ErrorMessage)
                ? "Не удалось запустить установщик"
                : $"Ошибка запуска: {result.ErrorMessage}";
            failed++;
            _logger.Error("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
            return;
        }

        if (result.ExitCode is null)
        {
            // Never falsely equate process delegation with verified installation success.
            item.Status = InstallItemStatus.LaunchedUnverified;
            item.StatusMessage = "Запущено (код завершения недоступен — проверьте установку вручную)";
            skipped++;
            _logger.Warn("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
            return;
        }

        if (result.ExitCode.Value == 0)
        {
            item.Status = InstallItemStatus.Succeeded;
            item.StatusMessage = $"Завершено успешно (код 0, {item.DurationSeconds:F1} с)";
            succeeded++;
            _logger.Info("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
            return;
        }

        if (result.ExitCode.Value is 3010 or 1641)
        {
            item.Status = InstallItemStatus.SucceededRebootRequired;
            item.StatusMessage = $"Установлено, требуется перезагрузка ПК (код {result.ExitCode.Value})";
            succeeded++;
            _logger.Info("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
            return;
        }

        item.Status = InstallItemStatus.Failed;
        item.StatusMessage = string.IsNullOrWhiteSpace(result.ErrorMessage)
            ? $"Завершено с ошибкой (код {result.ExitCode.Value})"
            : $"Ошибка (код {result.ExitCode.Value}): {result.ErrorMessage}";
        failed++;
        _logger.Error("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
    }

    private void RecordItemHistory(InstallQueueItem item, string mode)
    {
        string relPath = !string.IsNullOrWhiteSpace(item.ResolvedExecutablePath) && _paths.IsOnSameDrive(item.ResolvedExecutablePath)
            ? _paths.ToPortablePath(item.ResolvedExecutablePath).Path
            : (item.OverrideExecutableRelativePath ?? item.Entry.EffectiveExecutablePath);

        AppendHistoryRecord(new InstallHistoryRecord
        {
            Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Profile = item.ProfileKey,
            AppId = item.Entry.Id,
            AppName = item.Entry.Name,
            ProgramType = item.Entry.ProgramType,
            Mode = mode,
            RelativePath = relPath,
            Arguments = item.AppliedArguments,
            Status = item.Status.ToString(),
            ExitCode = item.ExitCode,
            DurationSeconds = Math.Round(item.DurationSeconds, 1),
            Message = item.StatusMessage
        });
    }

    private void ReportProgress(
        IProgress<InstallQueueProgress>? progress,
        int completedOrCurrent,
        int total,
        int succeeded,
        int failed,
        int skipped,
        InstallQueueItem? activeItem,
        bool isRunning)
    {
        double pct = total > 0 ? Math.Clamp(completedOrCurrent * 100.0 / total, 0.0, 100.0) : 0.0;
        progress?.Report(new InstallQueueProgress(
            CurrentIndex: completedOrCurrent,
            TotalCount: total,
            SucceededCount: succeeded,
            FailedCount: failed,
            SkippedCount: skipped,
            Percent: pct,
            ActiveItem: activeItem,
            IsRunning: isRunning,
            StopRequested: _stopRequested));
    }
}

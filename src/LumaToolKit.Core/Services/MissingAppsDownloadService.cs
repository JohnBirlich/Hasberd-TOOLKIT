using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Concrete resilient batch & single-item downloader for missing USB application files.
/// Security guarantees:
/// - Resolves candidates exclusively from verified official sources (GitHub Releases -> winget-pkgs -> HTTPS URLs).
/// - Validates SHA-256 against manifest/configured hash; deletes corrupted/tampered files immediately.
/// - For .zip archives: validates SHA-256 and the extracted executable in staging before publishing.
/// - For executables: evaluates <see cref="SecurityGatePolicy"/>; deletes and rejects files with
///   invalid, tampered, revoked, or untrusted Authenticode signatures; never treats verification errors as success.
/// - Preserves unsigned files with an explicit warning badge so the user can approve/decline per-file before launch.
/// - Never throws on per-server errors; always advances cleanly to the next candidate or next app.
/// - Never executes downloaded files automatically.
/// </summary>
public sealed class MissingAppsDownloadService : IMissingAppsDownloadService
{
    private readonly IPathService _paths;
    private readonly IAppAvailabilityService _availability;
    private readonly IOnlineAppSearchService _onlineSearch;
    private readonly IDownloadService _downloader;
    private readonly IFileVerificationService _verification;
    private readonly ILoggerService _logger;

    public MissingAppsDownloadService(
        IPathService paths,
        IAppAvailabilityService availability,
        IOnlineAppSearchService onlineSearch,
        IDownloadService downloader,
        IFileVerificationService verification,
        ILoggerService logger)
    {
        _paths = paths;
        _availability = availability;
        _onlineSearch = onlineSearch;
        _downloader = downloader;
        _verification = verification;
        _logger = logger;
    }

    public async Task<BatchDownloadItemResult> DownloadSingleMissingAsync(
        AppEntry app,
        SourceEntry? source,
        BatchDownloadOptions? options = null,
        IProgress<DownloadProgressInfo>? fileProgress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);
        options ??= new BatchDownloadOptions();

        string? officialSite = !string.IsNullOrWhiteSpace(source?.OfficialWebsite)
            ? source.OfficialWebsite
            : null;

        if (cancellationToken.IsCancellationRequested)
        {
            return new BatchDownloadItemResult(
                app.Id, app.Name, BatchDownloadItemStatus.Cancelled,
                "Отменено пользователем.", null, null, null, null, officialSite, 0, 0);
        }

        // System built-in Windows apps (e.g. Microsoft Edge)
        if (app.ParsedProgramType == ProgramType.System)
        {
            return new BatchDownloadItemResult(
                app.Id, app.Name, BatchDownloadItemStatus.AlreadyPresent,
                "Системное приложение Windows (загрузка не требуется).", "Windows", null, null, null, officialSite, 0, 0);
        }

        // Check whether file is already present on USB / active storage root
        // (do NOT skip populating USB browser installer merely because the browser is installed on C:\Program Files)
        if (!options.OverwriteExisting)
        {
            var inspected = _availability.Inspect(app);
            string? localExe = inspected.ResolvedPrimaryExecutable;
            bool isOnStorageRoot = !string.IsNullOrWhiteSpace(localExe) &&
                                   localExe.StartsWith(_paths.ActiveStorageRoot, StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(localExe) && isOnStorageRoot && File.Exists(localExe))
            {
                return new BatchDownloadItemResult(
                    app.Id, app.Name, BatchDownloadItemStatus.AlreadyPresent,
                    "Файл уже присутствует на носителе.", "Локально",
                    localExe, localExe,
                    null, officialSite, 0, 0);
            }
        }

        // User-supplied custom files/scripts (OfficeProPlus, StarDesk, install_all.bat)
        if (source?.IsUserFile == true || app.IsRuntime)
        {
            string note = !string.IsNullOrWhiteSpace(source?.DistributionNote)
                ? source.DistributionNote
                : "Пользовательский файл — поместите на флешку вручную.";
            _logger.Info("BatchDownload", $"Пропуск «{app.Name}»: пользовательский файл.");
            return new BatchDownloadItemResult(
                app.Id, app.Name, BatchDownloadItemStatus.SkippedUserFile,
                note, "Пользовательский файл", null, null, null, officialSite, 0, 0);
        }

        // 1. Resolve candidates with bounded timeout so unreachable GitHub/winget API never hangs batch
        var candidates = new List<OnlineDownloadCandidate>();
        var failureReasons = new List<string>();
        var securityReasons = new List<string>();
        FileVerificationResult? lastSecurityVerification = null;
        int timeoutSec = Math.Clamp(options.PerServerTimeoutSeconds, 5, 180);

        bool hasAnyAutomatedSource = source is not null &&
            (!string.IsNullOrWhiteSpace(source.GitHubRepo) ||
             !string.IsNullOrWhiteSpace(source.WingetId) ||
             !string.IsNullOrWhiteSpace(source.DirectDownloadUrl) ||
             source.FallbackDownloadUrls.Count > 0);

        if (!hasAnyAutomatedSource || source is null)
        {
            string msg = officialSite is not null
                ? "Нет прямой ссылки (страница загрузки HTML / защита сайта) — скачайте вручную с официального сайта."
                : "Источник загрузки не указан в sources.json.";
            _logger.Info("BatchDownload", $"«{app.Name}»: требуется ручная загрузка ({officialSite ?? "нет URL"}).");
            return new BatchDownloadItemResult(
                app.Id, app.Name, BatchDownloadItemStatus.ManualWebsiteRequired,
                msg, null, null, null, null, officialSite, 0, 0);
        }

        try
        {
            using var resolveTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSec));
            using var linkedResolve = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, resolveTimeout.Token);
            OnlineResolveResult resolved = await _onlineSearch.ResolveAppOnlineAsync(app, source, linkedResolve.Token)
                .ConfigureAwait(false);
            candidates.AddRange(resolved.Candidates);
            failureReasons.AddRange(resolved.DiagnosticMessages);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new BatchDownloadItemResult(
                app.Id, app.Name, BatchDownloadItemStatus.Cancelled,
                "Отменено пользователем.", null, null, null, null, officialSite, 0, 0);
        }
        catch (Exception ex)
        {
            string reason = ex is OperationCanceledException
                ? $"Таймаут поиска ({timeoutSec} с)"
                : ex.Message;
            failureReasons.Add(reason);
            _logger.Warn("BatchDownload", $"«{app.Name}»: ошибка онлайн-поиска ({reason}), пробую прямые резервные URL...");
        }

        // Always append directDownloadUrl & fallbackDownloadUrls if online API timed out or missed them
        AppendConfiguredDirectUrls(app, source, candidates);

        if (candidates.Count == 0)
        {
            string detail = failureReasons.Count > 0
                ? $"Не удалось получить ссылку ({failureReasons[0]}). Пропущено."
                : "Прямые файлы для Windows x64 не найдены — скачайте вручную с официального сайта.";
            _logger.Warn("BatchDownload", $"«{app.Name}»: {detail}");
            return new BatchDownloadItemResult(
                app.Id, app.Name,
                failureReasons.Count > 0 ? BatchDownloadItemStatus.Failed : BatchDownloadItemStatus.ManualWebsiteRequired,
                detail, null, null, null, null, officialSite, 0, 0);
        }

        // 2. Try each verified HTTPS candidate sequentially; on connection/HTTP/HTML/security failure, move to next candidate
        string targetFolder = ResolveTargetFolder(app, source);
        string expectedExeName = Path.GetFileName(app.EffectiveExecutablePath);

        foreach (OnlineDownloadCandidate cand in candidates)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return new BatchDownloadItemResult(
                    app.Id, app.Name, BatchDownloadItemStatus.Cancelled,
                    "Отменено пользователем.", null, null, null, null, officialSite, 0, 0);
            }

            if (!DownloadService.TryValidateUrl(cand.DownloadUrl, out _, out string? urlErr))
            {
                string reason = $"{cand.Host}: {urlErr}";
                failureReasons.Add(reason);
                _logger.Warn("BatchDownload", $"«{app.Name}»: отклонён небезопасный URL ({cand.DownloadUrl}): {urlErr}");
                continue;
            }

            string targetFileName = ChooseTargetFileName(cand, expectedExeName, app.Id);
            string destPath = Path.Combine(targetFolder, targetFileName);

            try
            {
                using ZipInstallStaging? zip = targetFileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    ? new ZipInstallStaging(targetFolder, targetFileName)
                    : null;
                using var dlCts = new CancellationTokenSource(TimeSpan.FromMinutes(10));
                using var linkedDl = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, dlCts.Token);

                DownloadResult dl = await _downloader.DownloadFileAsync(
                    cand.DownloadUrl,
                    zip?.DownloadPath ?? destPath,
                    fileProgress,
                    linkedDl.Token).ConfigureAwait(false);

                if (!dl.Success || string.IsNullOrEmpty(dl.SavedFilePath))
                {
                    if (dl.Cancelled && cancellationToken.IsCancellationRequested)
                    {
                        return new BatchDownloadItemResult(
                            app.Id, app.Name, BatchDownloadItemStatus.Cancelled,
                            "Отменено пользователем.", null, null, null, null, officialSite, 0, 0);
                    }

                    string err = dl.ErrorMessage ?? "Неизвестная ошибка загрузки.";
                    failureReasons.Add($"{cand.Host}: {err}");
                    _logger.Warn("BatchDownload", $"«{app.Name}» ({cand.OriginLabel}, {cand.Host}) не удалось скачать: {err}");
                    continue;
                }

                string? expectedSha = !string.IsNullOrWhiteSpace(cand.Sha256)
                    ? cand.Sha256
                    : (!string.IsNullOrWhiteSpace(source.Sha256) ? source.Sha256 : app.Sha256);
                string? normalizedExpectedSha = string.IsNullOrWhiteSpace(expectedSha) ? null : expectedSha.Trim();

                string resolvedExe = dl.SavedFilePath;
                int extractedCount = 0;
                FileVerificationResult? finalVerification = null;
                string? exeExpectedSha = normalizedExpectedSha;
                bool isArchive = FileVerificationService.IsArchiveContainer(dl.SavedFilePath);

                if (options.VerifyHashAndSignature)
                {
                    FileVerificationResult downloadVerify = await _verification.VerifyFileAsync(
                        dl.SavedFilePath,
                        normalizedExpectedSha,
                        source.Publisher,
                        cancellationToken).ConfigureAwait(false);

                    // Archive containers (.zip / .7z) cannot hold Authenticode signatures — verify SHA-256 first!
                    if (downloadVerify.ExpectedHashMalformed || downloadVerify.HashMatches == false)
                    {
                        TryDeleteFile(dl.SavedFilePath);
                        string mismatch = downloadVerify.ExpectedHashMalformed
                            ? $"{cand.Host}: некорректный формат эталонного SHA-256 (файл удалён)."
                            : $"{cand.Host}: не совпал SHA-256 (файл удалён).";
                        securityReasons.Add(mismatch);
                        lastSecurityVerification = downloadVerify;
                        _logger.Error("BatchDownload", $"«{app.Name}»: {mismatch}");
                        continue;
                    }

                    if (!isArchive)
                    {
                        FileSecurityAssessment assessment = SecurityGatePolicy.Evaluate(
                            downloadVerify,
                            requirePublisherMatch: !string.IsNullOrWhiteSpace(source.Publisher));
                        if (assessment.IsHardBlocked)
                        {
                            // Remove tampered, revoked, untrusted, or unverifiable binaries so they cannot be run!
                            TryDeleteFile(dl.SavedFilePath);
                            string secErr = $"{cand.Host}: {assessment.UserReason} (файл удалён)";
                            securityReasons.Add(secErr);
                            lastSecurityVerification = downloadVerify;
                            _logger.Error("BatchDownload", $"«{app.Name}»: {secErr}");
                            continue;
                        }

                        finalVerification = downloadVerify;
                    }
                    else
                    {
                        finalVerification = downloadVerify;
                        // SHA-256 from winget/GitHub applies to the archive itself, not the unpacked inner EXE.
                        exeExpectedSha = null;
                    }
                }

                if (options.AutoExtractPortableZips && zip is not null)
                {
                    ZipExtractResult ex = await Task.Run(() => zip.Extract(_downloader), cancellationToken)
                        .ConfigureAwait(false);
                    if (ex.Success)
                    {
                        extractedCount = ex.ExtractedFileCount;
                        string? matchedExe = ex.DiscoveredExecutables.FirstOrDefault(p =>
                            string.Equals(Path.GetFileName(p), expectedExeName, StringComparison.OrdinalIgnoreCase))
                            ?? ex.DiscoveredExecutables.FirstOrDefault();

                        if (!string.IsNullOrWhiteSpace(matchedExe))
                        {
                            resolvedExe = matchedExe;

                            if (options.VerifyHashAndSignature)
                            {
                                FileVerificationResult exeVerify = await _verification.VerifyFileAsync(
                                    matchedExe,
                                    expectedSha256: null,
                                    source.Publisher,
                                    cancellationToken).ConfigureAwait(false);
                                FileSecurityAssessment exeAssessment = SecurityGatePolicy.Evaluate(
                                    exeVerify,
                                    requirePublisherMatch: !string.IsNullOrWhiteSpace(source.Publisher));
                                if (exeAssessment.IsHardBlocked)
                                {
                                    string secErr = $"{cand.Host}: внутри ZIP обнаружен небезопасный файл «{Path.GetFileName(matchedExe)}» — {exeAssessment.UserReason} (распаковка не применена)";
                                    securityReasons.Add(secErr);
                                    lastSecurityVerification = exeVerify;
                                    _logger.Error("BatchDownload", $"«{app.Name}»: {secErr}");
                                    continue;
                                }

                                finalVerification = exeVerify;
                            }
                        }
                    }
                    else
                    {
                        string zipErr = $"{cand.Host}: повреждённый или небезопасный ZIP-архив ({ex.ErrorMessage}).";
                        failureReasons.Add(zipErr);
                        _logger.Warn("BatchDownload", $"«{app.Name}»: {zipErr}");
                        continue;
                    }
                }

                string savedPath = dl.SavedFilePath;
                if (zip is not null)
                {
                    await Task.Run(() => zip.Commit(options.OverwriteExisting, cancellationToken), cancellationToken).ConfigureAwait(false);
                    savedPath = zip.CommittedArchivePath;
                    resolvedExe = string.Equals(resolvedExe, dl.SavedFilePath, StringComparison.Ordinal)
                        ? savedPath : zip.CommittedExecutablePath(resolvedExe);
                    if (finalVerification is not null)
                        finalVerification = finalVerification with { FilePath = resolvedExe };
                }

                string? actualSha = finalVerification?.ActualSha256;
                string verifyNote = finalVerification?.Summary ?? string.Empty;
                string unsignedHint = finalVerification?.SignatureStatus == SignatureStatus.Unsigned
                    ? " • перед запуском потребуется подтверждение"
                    : string.Empty;

                string sizeStr = ByteSizeFormatter.Format(dl.BytesDownloaded);
                string okMsg = extractedCount > 0
                    ? $"{cand.OriginLabel} ({sizeStr}) • распаковано файлов: {extractedCount}{(string.IsNullOrWhiteSpace(verifyNote) ? string.Empty : " • " + verifyNote)}{unsignedHint}"
                    : string.IsNullOrWhiteSpace(verifyNote)
                        ? $"{cand.OriginLabel} ({sizeStr})"
                        : $"{cand.OriginLabel} ({sizeStr}) • {verifyNote}{unsignedHint}";

                _logger.Info("BatchDownload", $"«{app.Name}» загружено: {savedPath} ({okMsg})");
                return new BatchDownloadItemResult(
                    app.Id,
                    app.Name,
                    BatchDownloadItemStatus.Downloaded,
                    okMsg,
                    cand.OriginLabel,
                    savedPath,
                    resolvedExe,
                    actualSha,
                    officialSite,
                    dl.BytesDownloaded,
                    extractedCount,
                    Verification: finalVerification,
                    ExpectedSha256: exeExpectedSha);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return new BatchDownloadItemResult(
                    app.Id, app.Name, BatchDownloadItemStatus.Cancelled,
                    "Отменено пользователем.", null, null, null, null, officialSite, 0, 0);
            }
            catch (Exception ex)
            {
                failureReasons.Add($"{cand.Host}: {ex.Message}");
                _logger.Warn("BatchDownload", $"«{app.Name}» ({cand.Host}) исключение: {ex.Message}");
            }
        }

        // Distinguish security blocks (hash mismatch / invalid or revoked signature / untrusted publisher) from server errors
        if (securityReasons.Count > 0)
        {
            string secSummary = $"Заблокировано проверкой безопасности — {securityReasons[0]}";
            _logger.Error("BatchDownload", $"«{app.Name}»: {secSummary}");
            return new BatchDownloadItemResult(
                app.Id, app.Name, BatchDownloadItemStatus.BlockedSecurity,
                secSummary, null, null, null, lastSecurityVerification?.ActualSha256, officialSite, 0, 0,
                Verification: lastSecurityVerification);
        }

        string failSummary = failureReasons.Count > 0
            ? $"Сервер недоступен — пропущено ({failureReasons[0]})"
            : "Не удалось скачать ни с одного официального адреса — пропущено.";
        _logger.Warn("BatchDownload", $"«{app.Name}»: все {candidates.Count} вариант(а) не сработали. {failSummary}");

        return new BatchDownloadItemResult(
            app.Id, app.Name, BatchDownloadItemStatus.Failed,
            failSummary, null, null, null, null, officialSite, 0, 0);
    }

    public async Task<BatchDownloadSummary> DownloadBatchAsync(
        IReadOnlyList<AppEntry> apps,
        IReadOnlyDictionary<string, SourceEntry> sourcesById,
        BatchDownloadOptions? options = null,
        IProgress<BatchDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(apps);
        ArgumentNullException.ThrowIfNull(sourcesById);
        options ??= new BatchDownloadOptions();

        var results = new List<BatchDownloadItemResult>(apps.Count);
        int total = apps.Count;
        bool wasCancelled = false;

        _logger.Info("BatchDownload", $"Запуск пакетной докачки отсутствующих приложений: {total} шт.");

        for (int i = 0; i < total; i++)
        {
            AppEntry app = apps[i];
            sourcesById.TryGetValue(app.EffectiveSourceId, out SourceEntry? source);

            if (cancellationToken.IsCancellationRequested)
            {
                wasCancelled = true;
                var cancelledItem = new BatchDownloadItemResult(
                    app.Id, app.Name, BatchDownloadItemStatus.Cancelled,
                    "Пропущено из-за отмены.", null, null, null, null, source?.OfficialWebsite, 0, 0);
                results.Add(cancelledItem);
                progress?.Report(new BatchDownloadProgress(i + 1, total, app.Id, app.Name, "Отменено", 0, cancelledItem));
                continue;
            }

            progress?.Report(new BatchDownloadProgress(
                i + 1, total, app.Id, app.Name,
                $"[{i + 1}/{total}] Проверка и поиск официального источника: {app.Name}...",
                null, null));

            int capturedIndex = i + 1;
            var fileProg = new Progress<DownloadProgressInfo>(p =>
            {
                string dlText = p.TotalBytes.HasValue
                    ? $"[{capturedIndex}/{total}] {app.Name}: {ByteSizeFormatter.Format(p.BytesReceived)} / {ByteSizeFormatter.Format(p.TotalBytes.Value)} ({p.Percent:0.#}%)"
                    : $"[{capturedIndex}/{total}] {app.Name}: {ByteSizeFormatter.Format(p.BytesReceived)}...";
                progress?.Report(new BatchDownloadProgress(
                    capturedIndex, total, app.Id, app.Name, dlText, p.Percent, null));
            });

            BatchDownloadItemResult itemResult = await DownloadSingleMissingAsync(
                app, source, options, fileProg, cancellationToken).ConfigureAwait(false);

            if (itemResult.Status == BatchDownloadItemStatus.Cancelled)
            {
                wasCancelled = true;
            }

            results.Add(itemResult);
            progress?.Report(new BatchDownloadProgress(
                i + 1, total, app.Id, app.Name,
                $"[{i + 1}/{total}] {app.Name}: {itemResult.StatusBadgeText}",
                itemResult.IsSuccess ? 100 : 0,
                itemResult));
        }

        int downloaded = results.Count(r => r.Status == BatchDownloadItemStatus.Downloaded);
        int already = results.Count(r => r.Status == BatchDownloadItemStatus.AlreadyPresent);
        int userFiles = results.Count(r => r.Status == BatchDownloadItemStatus.SkippedUserFile);
        int manual = results.Count(r => r.Status == BatchDownloadItemStatus.ManualWebsiteRequired);
        int blocked = results.Count(r => r.Status == BatchDownloadItemStatus.BlockedSecurity);
        int failed = results.Count(r => r.Status == BatchDownloadItemStatus.Failed);
        int cancelled = results.Count(r => r.Status == BatchDownloadItemStatus.Cancelled);

        string blockedPart = blocked > 0 ? $", заблокировано (подпись/хеш) {blocked}" : string.Empty;
        string summaryText = wasCancelled
            ? $"Остановлено: загружено {downloaded}, уже было {already}{blockedPart}, ошибок {failed}, отменено {cancelled}."
            : $"Готово: загружено {downloaded}, уже было {already}, вручную с сайта {manual}, пользовательских {userFiles}{blockedPart}, недоступно (пропущено) {failed}.";

        _logger.Info("BatchDownload", summaryText);

        return new BatchDownloadSummary(
            Items: results,
            DownloadedCount: downloaded,
            AlreadyPresentCount: already,
            SkippedUserFileCount: userFiles,
            ManualWebsiteCount: manual,
            FailedCount: failed,
            CancelledCount: cancelled,
            WasCancelled: wasCancelled,
            SummaryText: summaryText,
            BlockedSecurityCount: blocked);
    }

    private string ResolveTargetFolder(AppEntry app, SourceEntry? source)
    {
        string? relFolder = UsbHierarchyCatalog.TryExtractRootRelativeFolder(app, _paths.CurrentFolderOverrides);
        if (!string.IsNullOrWhiteSpace(relFolder))
        {
            return Path.GetFullPath(Path.Combine(
                _paths.ActiveStorageRoot,
                relFolder.Replace('/', Path.DirectorySeparatorChar)));
        }

        bool isBasic = app.Profiles is { Count: > 0 } &&
                       app.Profiles.Contains(ProfileKeys.Basic, StringComparer.OrdinalIgnoreCase);
        string profileFolder = app.IsShared
            ? "Shared"
            : isBasic
                ? "Basic"
                : "Advanced";
        string catFolder = string.IsNullOrWhiteSpace(app.Category) ? "Other" : app.Category;
        string appFolder = UsbHierarchyCatalog.SanitizeFolderSegment(app.Name);
        string sub = source?.HasPortableVersion == false
            ? "Installer"
            : UsbHierarchyCatalog.GetStorageSubfolder(app.ParsedProgramType);

        return Path.Combine(_paths.ProgramsDirectory, profileFolder, catFolder, appFolder, sub);
    }

    private static string ChooseTargetFileName(OnlineDownloadCandidate cand, string expectedExeName, string appId)
    {
        if (cand.IsArchive ||
            cand.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
            cand.FileName.EndsWith(".7z", StringComparison.OrdinalIgnoreCase))
        {
            return string.IsNullOrWhiteSpace(cand.FileName) ? $"{appId}.zip" : cand.FileName;
        }

        string candExt = Path.GetExtension(cand.FileName);
        string expExt = Path.GetExtension(expectedExeName);

        // Preserve canonical filename from apps.json when binary extension matches so local detection finds it instantly
        if (!string.IsNullOrWhiteSpace(expectedExeName) &&
            !string.IsNullOrWhiteSpace(expExt) &&
            (string.IsNullOrWhiteSpace(candExt) || expExt.Equals(candExt, StringComparison.OrdinalIgnoreCase)))
        {
            return expectedExeName;
        }

        if (!string.IsNullOrWhiteSpace(cand.FileName) && cand.FileName.Contains('.'))
        {
            return cand.FileName;
        }

        return !string.IsNullOrWhiteSpace(expectedExeName) ? expectedExeName : $"{appId}-setup.exe";
    }

    private static void AppendConfiguredDirectUrls(
        AppEntry app,
        SourceEntry source,
        List<OnlineDownloadCandidate> candidates)
    {
        var urls = new List<(string Url, string Label)>();
        if (!string.IsNullOrWhiteSpace(source.DirectDownloadUrl))
        {
            urls.Add((source.DirectDownloadUrl, "Официальный URL"));
        }
        foreach (string fb in source.FallbackDownloadUrls)
        {
            if (!string.IsNullOrWhiteSpace(fb))
            {
                urls.Add((fb, "Официальный URL (резерв)"));
            }
        }

        foreach ((string raw, string label) in urls)
        {
            if (!DownloadService.TryValidateUrl(raw, out Uri? uri, out _) || uri is null)
            {
                continue;
            }

            if (candidates.Any(c => string.Equals(c.DownloadUrl, uri.AbsoluteUri, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            string urlFile = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
            bool isArchive = urlFile.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                             urlFile.EndsWith(".7z", StringComparison.OrdinalIgnoreCase);
            string fileName = isArchive
                ? urlFile
                : (!string.IsNullOrWhiteSpace(Path.GetFileName(app.EffectiveExecutablePath))
                    ? Path.GetFileName(app.EffectiveExecutablePath)
                    : (string.IsNullOrWhiteSpace(urlFile) ? $"{app.Id}.exe" : urlFile));

            candidates.Add(new OnlineDownloadCandidate(
                DisplayName: $"{app.Name} ({label})",
                OriginLabel: label,
                Version: "latest",
                Architecture: source.Architecture,
                FileName: fileName,
                DownloadUrl: uri.AbsoluteUri,
                Host: uri.Host,
                Sha256: string.IsNullOrWhiteSpace(source.Sha256) ? null : source.Sha256,
                SizeBytes: null,
                IsPortable: app.ParsedProgramType == ProgramType.Portable && source.HasPortableVersion != false,
                IsArchive: isArchive,
                InstallerType: isArchive ? Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant() : "exe",
                ReleasePageUrl: source.OfficialWebsite,
                Notes: source.DistributionNote));
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Ignore cleanup failure
        }
    }
}

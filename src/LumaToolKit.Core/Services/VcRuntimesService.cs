using System.Security.Cryptography;
using System.Text;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Dedicated handler for Visual C++ Runtimes All-in-One (Jul 2025).
/// Inspects the read-only preview and verifies every file against the pinned publisher release.
/// Executes only a freshly verified local staging copy and writes an execution log.
/// </summary>
public sealed class VcRuntimesService : IVcRuntimesService
{
    public const string ScriptFileName = "install_all.bat";
    private const int MaxPreviewChars = 32_768;
    public const string AppId = "vc-runtimes";

    // Derived from TechPowerUp's July 2025 archive only after verifying its published SHA-256:
    // 5156B13E06D2CF7E5C43B2C50C36F7334E0FD3A217519725D12DB130A9D8A6AE
    // https://www.techpowerup.com/download/visual-c-redistributable-runtime-package-all-in-one/
    private static readonly IReadOnlyDictionary<string, (long Size, string Sha256)> OfficialFiles =
        new Dictionary<string, (long, string)>(StringComparer.OrdinalIgnoreCase)
        {
            ["install_all.bat"] = (1_633, "492EE4C16AC45A5483088583C9CAA08252D3A1BB3922DBBEC834D61673538F17"),
            ["vcredist2005_x64.exe"] = (3_175_832, "0551A61C85B718E1FA015B0C3E3F4C4EEA0637055536C00E7969286B4FA663E0"),
            ["vcredist2005_x86.exe"] = (2_707_352, "4EE4DA0FE62D5FA1B5E80C6E6D88A4A2F8B3B140C35DA51053D0D7B72A381D29"),
            ["vcredist2008_x64.exe"] = (5_207_896, "B811F2C047A3E828517C234BD4AA4883E1EC591D88FAD21289AE68A6915A6665"),
            ["vcredist2008_x86.exe"] = (4_479_832, "6B3E4C51C6C0E5F68C8A72B497445AF3DBF976394CBB62AA23569065C28DEEB6"),
            ["vcredist2010_x64.exe"] = (10_274_136, "CC7EC044218C72A9A15FCA2363BAED8FC51095EE3B2A7593476771F9EBA3D223"),
            ["vcredist2010_x86.exe"] = (8_990_552, "67313B3D1BC86E83091E8DE22981F14968F1A7FB12EB7AD467754C40CD94CC3D"),
            ["vcredist2012_x64.exe"] = (7_186_992, "681BE3E5BA9FD3DA02C09D7E565ADFA078640ED66A0D58583EFAD2C1E3CC4064"),
            ["vcredist2012_x86.exe"] = (6_554_576, "B924AD8062EAF4E70437C8BE50FA612162795FF0839479546CE907FFA8D6E386"),
            ["vcredist2013_x64.exe"] = (7_200_744, "A4BBA7701E355AE29C403431F871A537897C363E215CAFE706615E270984F17C"),
            ["vcredist2013_x86.exe"] = (6_510_136, "53B605D1100AB0A88B867447BBF9274B5938125024BA01F5105A9E178A3DCDBD"),
            ["vcredist2015_2017_2019_2022_x64.exe"] = (25_635_768, "CC0FF0EB1DC3F5188AE6300FAEF32BF5BEEBA4BDD6E8E445A9184072096B713B"),
            ["vcredist2015_2017_2019_2022_x86.exe"] = (13_953_392, "0C09F2611660441084CE0DF425C51C11E147E6447963C3690F97E0B25C55ED64"),
        };
    private readonly IReadOnlyDictionary<string, (long Size, string Sha256)> _expectedFiles;

    public static bool IsDedicatedRuntime(AppEntry entry) =>
        entry.IsRuntime || string.Equals(entry.Id, AppId, StringComparison.OrdinalIgnoreCase);

    private readonly IPathService _paths;
    private readonly IProcessRunner _runner;
    private readonly IInstallationQueueService _history;
    private readonly ILoggerService _logger;

    public VcRuntimesService(
        IPathService paths,
        IProcessRunner runner,
        IInstallationQueueService history,
        ILoggerService logger)
        : this(paths, runner, history, logger, OfficialFiles)
    {
    }

    internal VcRuntimesService(IPathService paths, IProcessRunner runner,
        IInstallationQueueService history, ILoggerService logger,
        IReadOnlyDictionary<string, (long Size, string Sha256)> expectedFiles)
    {
        _expectedFiles = expectedFiles;
        _paths = paths;
        _runner = runner;
        _history = history;
        _logger = logger;
    }

    public RuntimePackageStatus InspectPackage()
    {
        string folder = _paths.VcRuntimesDirectory;
        string relFolder = _paths.ToPortablePath(folder).Path;
        string batPath = Path.Combine(folder, ScriptFileName);

        var warnings = new List<string>();
        bool folderExists = Directory.Exists(folder);

        if (!folderExists)
        {
            warnings.Add($"Папка пакета не найдена: {relFolder}");
            return new RuntimePackageStatus(
                FolderExists: false,
                InstallBatExists: false,
                HasCompanionFiles: false,
                IsReady: false,
                FolderPath: folder,
                RelativeFolderPath: relFolder,
                InstallBatPath: batPath,
                CompanionFileCount: 0,
                ExecutableCount: 0,
                TotalSizeBytes: 0,
                FormattedTotalSize: "0 Б",
                BatScriptContent: string.Empty,
                DetectedFiles: [],
                Warnings: warnings,
                Summary: "Пакет Visual C++ Runtimes отсутствует. Скопируйте распакованный архив в указанную папку.");
        }

        bool batExists = File.Exists(batPath);
        if (!batExists)
        {
            warnings.Add($"Не найден файл {ScriptFileName} внутри {relFolder}.");
        }

        var files = new List<string>();
        long totalSize = 0;
        int exeCount = 0;
        int companionCount = 0;

        try
        {
            foreach (string file in EnumeratePackageFiles(folder))
            {
                string name = Path.GetFileName(file);
                files.Add(name);
                long length = new FileInfo(file).Length;
                totalSize += length;

                if (!name.Equals(ScriptFileName, StringComparison.OrdinalIgnoreCase))
                    companionCount++;

                if (Path.GetExtension(file).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                    Path.GetExtension(file).Equals(".msi", StringComparison.OrdinalIgnoreCase))
                    exeCount++;

                if (!_expectedFiles.TryGetValue(name, out var expected))
                {
                    warnings.Add($"Лишний файл: {name}.");
                    continue;
                }

                using var input = File.OpenRead(file);
                if (input.Length != expected.Size ||
                    !Convert.ToHexString(SHA256.HashData(input)).Equals(expected.Sha256, StringComparison.OrdinalIgnoreCase))
                    warnings.Add($"Файл не совпадает с оригиналом: {name}.");
            }

            var found = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
            if (found.Count != files.Count)
                warnings.Add("Найдены файлы с совпадающими именами.");
            foreach (string expectedName in _expectedFiles.Keys)
                if (!found.Contains(expectedName))
                    warnings.Add($"Отсутствует обязательный файл: {expectedName}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"Проверка каталога не завершена: {ex.Message}");
        }

        files.Sort(StringComparer.OrdinalIgnoreCase);
        bool hasCompanions = exeCount > 0;
        string batContent = string.Empty;
        if (batExists)
        {
            try
            {
                if ((File.GetAttributes(batPath) & FileAttributes.ReparsePoint) == 0)
                {
                    using var reader = new StreamReader(batPath, Encoding.UTF8);
                    char[] buffer = new char[MaxPreviewChars + 1];
                    int read = reader.ReadBlock(buffer, 0, buffer.Length);
                    batContent = new string(buffer, 0, Math.Min(read, MaxPreviewChars));
                    if (read > MaxPreviewChars)
                        batContent += Environment.NewLine + "... (обрезано для предпросмотра)";
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"Не удалось прочитать {ScriptFileName}: {ex.Message}");
            }
        }

        bool isReady = batExists && hasCompanions && warnings.Count == 0;
        string summary = isReady
            ? $"Целостность проверена: {ScriptFileName} и все {exeCount} установщиков совпадают с Jul 2025."
            : "Запуск заблокирован. Нужен полный оригинальный комплект Visual C++ Runtimes Jul 2025 без изменений.";

        return new RuntimePackageStatus(
            FolderExists: folderExists,
            InstallBatExists: batExists,
            HasCompanionFiles: hasCompanions,
            IsReady: isReady,
            FolderPath: folder,
            RelativeFolderPath: relFolder,
            InstallBatPath: batPath,
            CompanionFileCount: companionCount,
            ExecutableCount: exeCount,
            TotalSizeBytes: totalSize,
            FormattedTotalSize: ByteSizeFormatter.Format(totalSize),
            BatScriptContent: batContent,
            DetectedFiles: files,
            Warnings: warnings,
            Summary: summary);
    }

    public async Task<RuntimeRunResult> RunInstallAllAsync(
        bool runAsAdmin,
        string activeProfileKey,
        Action<string>? onOutputLine = null)
    {
        // A prior inspection is for the UI, not authorization. Build and verify a local
        // copy afresh so that removable files cannot be swapped out after this check.
        string source = _paths.VcRuntimesDirectory;
        string staged;
        try
        {
            staged = await Task.Run(() => PrepareVerifiedCopy(source)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            string msg = $"Запуск заблокирован: {ex.Message}";
            _logger.Warn("VcRuntimes", msg);
            return new RuntimeRunResult(false, false, null, source, string.Empty, runAsAdmin, 0, msg, null, msg)
            {
                VerificationBlocked = true
            };
        }

        bool waitWasUnverified = false;
        try
        {
            var result = await RunVerifiedCopyAsync(source, staged, runAsAdmin, activeProfileKey, onOutputLine)
                .ConfigureAwait(false);
            waitWasUnverified = result.ProcessStarted && result.ExitCode is null;
            return result;
        }
        finally
        {
            // A delegated launch without a handle may still need the working files.
            if (waitWasUnverified)
                _logger.Warn("VcRuntimes", $"Временный комплект сохранён: {staged}. Завершение процесса не подтверждено.");
            else
                DeleteStagingDirectory(staged);
        }
    }

    private async Task<RuntimeRunResult> RunVerifiedCopyAsync(string source, string staged, bool runAsAdmin,
        string activeProfileKey, Action<string>? onOutputLine)
    {
        string scriptPath = Path.Combine(staged, ScriptFileName);
        string fileName = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : scriptPath;
        string arguments = OperatingSystem.IsWindows() ? $"/d /s /v:off /c \"\"{scriptPath}\"\"" : string.Empty;

        _logger.Info("VcRuntimes", $"Запуск {ScriptFileName} (Admin={runAsAdmin}) | WD: {staged}");
        DateTime started = DateTime.Now;

        if (runAsAdmin)
        {
            onOutputLine?.Invoke("Запуск от имени администратора: вывод отображается в отдельном окне консоли Windows (ограничение UAC).");
        }

        var request = new ProcessRunRequest(
            FileName: fileName,
            Arguments: arguments,
            WorkingDirectory: staged,
            RunAsAdmin: runAsAdmin,
            CaptureOutput: !runAsAdmin);

        ProcessRunResult result = await _runner.RunAndWaitAsync(request, onOutputLine).ConfigureAwait(false);
        double duration = Math.Max(0, (DateTime.Now - started).TotalSeconds);

        bool succeeded = result.Started && result.ExitCode is 0 or 3010 or 1641;
        bool cancelled = result.CancelledByUac || result.ExitCode is 1223 or 1602;

        string summary;
        if (cancelled)
        {
            summary = "Запуск Visual C++ Runtimes отменён пользователем (UAC).";
            _logger.Warn("VcRuntimes", summary);
        }
        else if (!result.Started)
        {
            summary = $"Не удалось запустить {ScriptFileName}: {result.ErrorMessage}";
            _logger.Error("VcRuntimes", summary);
        }
        else if (result.ExitCode == 0)
        {
            summary = $"install_all.bat завершился с кодом 0 ({duration:F1} с). BAT не возвращает отдельные коды установщиков.";
            _logger.Info("VcRuntimes", summary);
        }
        else if (result.ExitCode is 3010 or 1641)
        {
            summary = $"install_all.bat завершился успешно, рекомендуется перезагрузка ПК (код {result.ExitCode}, {duration:F1} с).";
            _logger.Info("VcRuntimes", summary);
        }
        else if (result.ExitCode is null)
        {
            summary = $"Скрипт {ScriptFileName} был запущен ({duration:F1} с), но код завершения недоступен — проверьте установку вручную.";
            _logger.Warn("VcRuntimes", summary);
        }
        else
        {
            summary = $"install_all.bat завершился с кодом {result.ExitCode} ({duration:F1} с). " +
                      "Если установка не завершилась, запустите Luma-ToolKit от имени администратора и повторите. " +
                      "Часть пакетов могла уже быть установлена.";
            _logger.Warn("VcRuntimes", summary);
        }

        string? savedLogPath = TrySaveOutputLog(staged, runAsAdmin, result, summary);

        _history.AppendHistoryRecord(new InstallHistoryRecord
        {
            Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Profile = ProfileKeys.Normalize(activeProfileKey),
            AppId = VcRuntimesService.AppId,
            AppName = "Visual C++ Runtimes All-in-One (Jul 2025)",
            ProgramType = nameof(ProgramType.Package),
            Mode = runAsAdmin ? "BAT (Admin)" : "BAT (Interactive)",
            RelativePath = _paths.ToPortablePath(Path.Combine(source, ScriptFileName)).Path,
            Arguments = arguments,
            Status = cancelled
                ? nameof(InstallItemStatus.CancelledByUser)
                : succeeded
                    ? (result.ExitCode is 3010 or 1641
                        ? nameof(InstallItemStatus.SucceededRebootRequired)
                        : nameof(InstallItemStatus.Succeeded))
                    : result.Started && result.ExitCode is null
                        ? nameof(InstallItemStatus.LaunchedUnverified)
                        : nameof(InstallItemStatus.Failed),
            ExitCode = result.ExitCode,
            DurationSeconds = Math.Round(duration, 1),
            Message = summary
        });

        string outputText = string.IsNullOrWhiteSpace(result.CapturedOutput)
            ? summary
            : result.CapturedOutput;

        return new RuntimeRunResult(
            Succeeded: succeeded,
            CancelledByUser: cancelled,
            ExitCode: result.ExitCode,
            WorkingDirectory: staged,
            Arguments: arguments,
            RanElevated: runAsAdmin,
            DurationSeconds: duration,
            OutputLog: outputText,
            SavedOutputLogPath: savedLogPath,
            Summary: summary)
        {
            ProcessStarted = result.Started
        };
    }

    private static IEnumerable<string> EnumeratePackageFiles(string folder)
    {
        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Ссылки на каталоги не допускаются в пакете.");

        foreach (string path in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.TopDirectoryOnly))
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException($"Лишний каталог или ссылка в пакете: {Path.GetFileName(path)}.");

            if (!Path.GetFileName(path).Equals(".gitkeep", StringComparison.OrdinalIgnoreCase))
                yield return path;
        }
    }

    private string PrepareVerifiedCopy(string source)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in EnumeratePackageFiles(source))
        {
            string name = Path.GetFileName(path);
            if (!_expectedFiles.ContainsKey(name) || !found.TryAdd(name, path))
                throw new IOException($"Лишний или повторяющийся файл: {name}.");
        }
        foreach (string name in _expectedFiles.Keys)
            if (!found.ContainsKey(name))
                throw new IOException($"Отсутствует обязательный файл: {name}.");

        string staged = Directory.CreateTempSubdirectory("LumaVc-").FullName;
        try
        {
            // The upstream BAT expands its own folder without quotes. Reject shell
            // metacharacters rather than running from an ambiguous working directory.
            if (OperatingSystem.IsWindows() && staged.Any(c => char.IsControl(c) || "&|<>^()%!".Contains(c)))
                throw new IOException("Временная папка содержит символы, несовместимые с исходным BAT.");

            foreach (var (name, expected) in _expectedFiles)
            {
                string original = found[name];
                if ((File.GetAttributes(original) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"Ссылка на файл не допускается: {name}.");
                using var input = File.OpenRead(original);
                if (input.Length != expected.Size)
                    throw new IOException($"Размер файла не совпадает с оригиналом: {name}.");
                using var output = new FileStream(Path.Combine(staged, name), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                byte[] buffer = new byte[81_920];
                long remaining = expected.Size;
                while (remaining > 0)
                {
                    int count = (int)Math.Min(remaining, buffer.Length);
                    input.ReadExactly(buffer.AsSpan(0, count));
                    output.Write(buffer, 0, count);
                    remaining -= count;
                }
                if (input.ReadByte() != -1)
                    throw new IOException($"Размер файла изменился при копировании: {name}.");
                output.Position = 0;
                if (!Convert.ToHexString(SHA256.HashData(output)).Equals(expected.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"Файл не совпадает с оригиналом: {name}.");
            }

            return staged;
        }
        catch
        {
            DeleteStagingDirectory(staged);
            throw;
        }
    }

    private void DeleteStagingDirectory(string path)
    {
        try { Directory.Delete(path, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("VcRuntimes", $"Не удалось удалить временный пакет после проверки или запуска: {ex.Message}");
        }
    }

    private string? TrySaveOutputLog(string workDir, bool runAsAdmin, ProcessRunResult result, string summary)
    {
        try
        {
            Directory.CreateDirectory(_paths.LogsDirectory);
            string fileName = $"vc-runtimes-{DateTime.Now:yyyyMMdd-HHmmss}.log";
            string fullPath = Path.Combine(_paths.LogsDirectory, fileName);

            var sb = new StringBuilder();
            sb.AppendLine($"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Script: {ScriptFileName}");
            sb.AppendLine($"WorkingDirectory: {workDir}");
            sb.AppendLine($"RunAsAdmin: {runAsAdmin}");
            sb.AppendLine($"ExitCode: {result.ExitCode?.ToString() ?? "N/A"}");
            sb.AppendLine($"Summary: {summary}");
            sb.AppendLine(new string('-', 60));
            if (!string.IsNullOrWhiteSpace(result.CapturedOutput))
            {
                sb.AppendLine(result.CapturedOutput);
            }
            else if (runAsAdmin)
            {
                sb.AppendLine("(Вывод консоли недоступен для перехвата при запуске с повышением прав UAC.)");
            }

            File.WriteAllText(fullPath, sb.ToString(), new UTF8Encoding(false));
            return fullPath;
        }
        catch
        {
            return null;
        }
    }
}

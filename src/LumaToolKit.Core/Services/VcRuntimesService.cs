using System.Text;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Dedicated handler for Visual C++ Runtimes All-in-One (Jul 2025).
/// Reads install_all.bat in read-only mode for preview before confirmation, verifies companion files,
/// runs strictly with WorkingDirectory = package folder, and writes an execution log to Data/Logs.
/// </summary>
public sealed class VcRuntimesService : IVcRuntimesService
{
    public const string ScriptFileName = "install_all.bat";
    private const int MaxPreviewChars = 32_768;

    private readonly IPathService _paths;
    private readonly IProcessRunner _runner;
    private readonly IInstallationQueueService _history;
    private readonly ILoggerService _logger;

    public VcRuntimesService(
        IPathService paths,
        IProcessRunner runner,
        IInstallationQueueService history,
        ILoggerService logger)
    {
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
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(file);
                if (name.Equals(".gitkeep", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string relInside = Path.GetRelativePath(folder, file).Replace('\\', '/');
                files.Add(relInside);

                try { totalSize += new FileInfo(file).Length; } catch { /* ignore */ }

                if (!string.Equals(relInside, ScriptFileName, StringComparison.OrdinalIgnoreCase))
                {
                    companionCount++;
                }

                string ext = Path.GetExtension(file);
                if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".msi", StringComparison.OrdinalIgnoreCase))
                {
                    exeCount++;
                }
            }
        }
        catch (Exception ex)
        {
            warnings.Add($"Ошибка чтения каталога: {ex.Message}");
        }

        files.Sort(StringComparer.OrdinalIgnoreCase);

        bool hasCompanions = companionCount > 0 && exeCount > 0;
        if (batExists && !hasCompanions)
        {
            warnings.Add("Рядом с install_all.bat не найдены установочные файлы vcredist*.exe / *.msi. Скопируйте весь распакованный комплект целиком.");
        }

        string batContent = string.Empty;
        if (batExists)
        {
            try
            {
                string raw = File.ReadAllText(batPath, Encoding.UTF8);
                batContent = raw.Length > MaxPreviewChars
                    ? raw[..MaxPreviewChars] + Environment.NewLine + "... (обрезано для предпросмотра)"
                    : raw;
            }
            catch (Exception ex)
            {
                warnings.Add($"Не удалось прочитать {ScriptFileName}: {ex.Message}");
            }
        }

        bool isReady = folderExists && batExists && hasCompanions;
        string summary = isReady
            ? $"Пакет готов к запуску: {ScriptFileName} + {exeCount} установщик(ов) ({ByteSizeFormatter.Format(totalSize)})."
            : batExists
                ? "Найден install_all.bat, но отсутствуют сопутствующие установщики vcredist."
                : "Пакет Visual C++ Runtimes не распакован в папку Runtimes.";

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
        var status = InspectPackage();
        if (!status.FolderExists || !status.InstallBatExists)
        {
            string msg = $"Запуск невозможен: {status.Summary}";
            _logger.Warn("VcRuntimes", msg);
            return new RuntimeRunResult(
                Succeeded: false,
                CancelledByUser: false,
                ExitCode: null,
                WorkingDirectory: status.FolderPath,
                Arguments: string.Empty,
                RanElevated: runAsAdmin,
                DurationSeconds: 0,
                OutputLog: msg,
                SavedOutputLogPath: null,
                Summary: msg);
        }

        // Launch strictly inside the package's own directory. Never send blind Enter keypresses.
        string fileName = OperatingSystem.IsWindows() ? "cmd.exe" : status.InstallBatPath;
        string arguments = OperatingSystem.IsWindows() ? $"/c \"{ScriptFileName}\"" : string.Empty;

        _logger.Info("VcRuntimes", $"Запуск {ScriptFileName} (Admin={runAsAdmin}) | WD: {status.FolderPath}");
        DateTime started = DateTime.Now;

        if (runAsAdmin)
        {
            onOutputLine?.Invoke("Запуск от имени администратора: вывод отображается в отдельном окне консоли Windows (ограничение UAC).");
        }

        var request = new ProcessRunRequest(
            FileName: fileName,
            Arguments: arguments,
            WorkingDirectory: status.FolderPath,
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
            summary = $"install_all.bat завершился успешно (код 0, {duration:F1} с).";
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

        string? savedLogPath = TrySaveOutputLog(status.FolderPath, runAsAdmin, result, summary);

        _history.AppendHistoryRecord(new InstallHistoryRecord
        {
            Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Profile = ProfileKeys.Normalize(activeProfileKey),
            AppId = "vc-runtimes",
            AppName = "Visual C++ Runtimes All-in-One (Jul 2025)",
            ProgramType = nameof(ProgramType.Package),
            Mode = runAsAdmin ? "BAT (Admin)" : "BAT (Interactive)",
            RelativePath = _paths.ToPortablePath(status.InstallBatPath).Path,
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
            WorkingDirectory: status.FolderPath,
            Arguments: arguments,
            RanElevated: runAsAdmin,
            DurationSeconds: duration,
            OutputLog: outputText,
            SavedOutputLogPath: savedLogPath,
            Summary: summary);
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

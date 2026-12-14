using System.ComponentModel;
using System.Diagnostics;
using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Safe process starter obeying all portable constraints:
/// - Explicit user action only.
/// - WorkingDirectory is always the executable's own folder (or configured relative override).
/// - No elevation unless RunAsAdmin is enabled or explicitly requested.
/// - Never moves, copies, or modifies files on USB or system drive.
/// </summary>
public sealed class ProgramLauncherService : IProgramLauncherService
{
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorAccessDenied = 5;
    private const int ErrorBadExeFormat = 193;
    private const int ErrorElevationRequired = 740;
    private const int ErrorCancelled = 1223;

    private readonly IPathService _paths;
    private readonly ILoggerService _logger;
    private readonly IAppAvailabilityService _availability;

    public ProgramLauncherService(
        IPathService paths,
        ILoggerService logger,
        IAppAvailabilityService? availability = null)
    {
        _paths = paths;
        _logger = logger;
        _availability = availability ?? new AppAvailabilityService(paths);
    }

    public LaunchResult Launch(
        AppEntry entry,
        bool forceRunAsAdmin = false,
        string? overrideExecutablePath = null,
        string? workingDirectoryOverride = null)
    {
        ArgumentNullException.ThrowIfNull(entry);

        string? resolvedPath;
        string displayConfiguredPath;

        if (!string.IsNullOrWhiteSpace(overrideExecutablePath))
        {
            resolvedPath = _paths.TryResolvePath(overrideExecutablePath);
            displayConfiguredPath = overrideExecutablePath;
        }
        else
        {
            var snapshot = _availability.Inspect(entry);
            resolvedPath = snapshot.ResolvedPrimaryExecutable;
            displayConfiguredPath = !string.IsNullOrWhiteSpace(entry.MainExecutable)
                ? entry.MainExecutable
                : entry.Path;

            if (resolvedPath is null && entry.ParsedProgramType != ProgramType.System)
            {
                if (string.IsNullOrWhiteSpace(displayConfiguredPath))
                {
                    const string msg = "Для программы не указан путь к исполняемому файлу.";
                    _logger.Warn("Launcher", $"{entry.Name}: {msg}");
                    return new LaunchResult(LaunchStatus.InvalidPath, msg);
                }

                resolvedPath = _paths.TryResolvePath(displayConfiguredPath);
            }
        }

        if (resolvedPath is null)
        {
            string msg = entry.ParsedProgramType == ProgramType.System
                ? $"Системное приложение «{entry.Name}» не найдено в Windows."
                : $"Некорректный путь к файлу: {displayConfiguredPath}";
            _logger.Warn("Launcher", $"{entry.Name}: {msg}");
            return new LaunchResult(
                entry.ParsedProgramType == ProgramType.System ? LaunchStatus.FileNotFound : LaunchStatus.InvalidPath,
                msg);
        }

        string? targetRoot = Path.GetPathRoot(resolvedPath);
        if (!string.IsNullOrEmpty(targetRoot) && !Directory.Exists(targetRoot))
        {
            string msg = $"Накопитель {targetRoot} недоступен. Проверьте подключение USB-флешки.";
            _logger.Error("Launcher", $"{entry.Name}: {msg}");
            return new LaunchResult(LaunchStatus.DriveUnavailable, msg, resolvedPath);
        }

        if (!File.Exists(resolvedPath))
        {
            string msg = $"Файл не найден: {displayConfiguredPath}";
            _logger.Warn("Launcher", $"{entry.Name}: файл отсутствует ({resolvedPath}).");
            return new LaunchResult(LaunchStatus.FileNotFound, msg, resolvedPath);
        }

        // Preserve executable's own folder as WorkingDirectory unless a valid explicit or configured override is specified.
        string workingDir = Path.GetDirectoryName(resolvedPath) ?? _paths.BaseDirectory;
        if (!string.IsNullOrWhiteSpace(workingDirectoryOverride) && Directory.Exists(workingDirectoryOverride))
        {
            workingDir = Path.GetFullPath(workingDirectoryOverride);
        }
        else if (!string.IsNullOrWhiteSpace(entry.WorkingDirectory))
        {
            string? customWorkDir = _paths.TryResolvePath(entry.WorkingDirectory);
            if (customWorkDir is not null && Directory.Exists(customWorkDir))
            {
                workingDir = customWorkDir;
            }
        }

        bool elevate = forceRunAsAdmin || entry.RunAsAdmin;
        string arguments = entry.Arguments?.Trim() ?? string.Empty;

        try
        {
            bool isMsi = Path.GetExtension(resolvedPath).Equals(".msi", StringComparison.OrdinalIgnoreCase);
            var startInfo = new ProcessStartInfo
            {
                FileName = isMsi ? "msiexec.exe" : resolvedPath,
                WorkingDirectory = workingDir,
                Arguments = isMsi
                    ? (string.IsNullOrEmpty(arguments) ? $"/i \"{resolvedPath}\"" : $"/i \"{resolvedPath}\" {arguments}")
                    : arguments,
                UseShellExecute = true,
                Verb = elevate ? "runas" : string.Empty
            };

            using Process? process = Process.Start(startInfo);
            int? pid = null;
            if (process is not null)
            {
                try
                {
                    pid = process.Id;
                }
                catch
                {
                    // Process may have delegated to an existing instance or exited immediately.
                }
            }

            string modeLabel = elevate ? " (от имени администратора)" : string.Empty;
            string argsLabel = string.IsNullOrEmpty(arguments) ? string.Empty : $" | args: {arguments}";
            string relLog = _paths.IsOnSameDrive(resolvedPath) ? _paths.ToPortablePath(resolvedPath).Path : resolvedPath;
            _logger.Info("Launcher", $"Запущена программа \"{entry.Name}\" [{entry.ProgramType}]{modeLabel}: {relLog} (WD: {workingDir}){argsLabel}");

            return new LaunchResult(
                LaunchStatus.Success,
                $"Запуск «{entry.Name}»{modeLabel}...",
                resolvedPath,
                workingDir,
                pid);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            string msg = $"Запуск «{entry.Name}» отменён пользователем (UAC).";
            _logger.Warn("Launcher", msg);
            return new LaunchResult(LaunchStatus.CancelledByUser, msg, resolvedPath, workingDir, NativeErrorCode: ex.NativeErrorCode);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode is ErrorFileNotFound or ErrorPathNotFound)
        {
            string msg = $"Файл или путь не найден: {displayConfiguredPath}";
            _logger.Error("Launcher", $"{entry.Name}: {msg}", ex);
            return new LaunchResult(LaunchStatus.FileNotFound, msg, resolvedPath, workingDir, NativeErrorCode: ex.NativeErrorCode);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorAccessDenied)
        {
            string msg = $"Нет прав доступа для запуска «{entry.Name}».";
            _logger.Error("Launcher", $"{entry.Name}: {msg}", ex);
            return new LaunchResult(LaunchStatus.AccessDenied, msg, resolvedPath, workingDir, NativeErrorCode: ex.NativeErrorCode);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorElevationRequired)
        {
            string msg = $"«{entry.Name}» требует прав администратора. Используйте контекстное меню или включите опцию в настройках карточки.";
            _logger.Warn("Launcher", $"{entry.Name}: требуется повышение прав (код 740).");
            return new LaunchResult(LaunchStatus.AccessDenied, msg, resolvedPath, workingDir, NativeErrorCode: ex.NativeErrorCode);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorBadExeFormat)
        {
            string msg = $"Файл «{Path.GetFileName(resolvedPath)}» не является корректным приложением Windows x64/x86 или повреждён.";
            _logger.Error("Launcher", $"{entry.Name}: {msg}", ex);
            return new LaunchResult(LaunchStatus.Error, msg, resolvedPath, workingDir, NativeErrorCode: ex.NativeErrorCode);
        }
        catch (Exception ex)
        {
            string msg = $"Ошибка запуска «{entry.Name}»: {ex.Message}";
            _logger.Error("Launcher", msg, ex);
            return new LaunchResult(LaunchStatus.Error, msg, resolvedPath, workingDir);
        }
    }

    public bool OpenFolderInExplorer(string folderPath, string? selectFilePath, out string? errorMessage)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(selectFilePath) && File.Exists(selectFilePath))
            {
                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{selectFilePath}\"",
                    UseShellExecute = true
                });
                errorMessage = null;
                return true;
            }

            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            {
                errorMessage = $"Папка не найдена: {folderPath}";
                return false;
            }

            using var dirProc = Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{folderPath}\"",
                UseShellExecute = true
            });

            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error("Explorer", $"Не удалось открыть папку: {folderPath}", ex);
            errorMessage = ex.Message;
            return false;
        }
    }

    public bool OpenTextFile(string filePath, out string? errorMessage)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                errorMessage = $"Файл не найден: {filePath}";
                return false;
            }

            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = filePath,
                UseShellExecute = true
            });
            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error("Explorer", $"Не удалось открыть файл: {filePath}", ex);
            errorMessage = ex.Message;
            return false;
        }
    }

    public bool OpenUrl(string url, string? browserExecutablePath, out string? errorMessage)
    {
        if (!DownloadService.TryValidateUrl(url, out Uri? uri, out string? validationError) || uri is null)
        {
            errorMessage = validationError ?? "Некорректный адрес URL (разрешён только HTTPS).";
            return false;
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(browserExecutablePath) && File.Exists(browserExecutablePath))
            {
                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = browserExecutablePath,
                    Arguments = $"\"{uri}\"",
                    WorkingDirectory = Path.GetDirectoryName(browserExecutablePath) ?? _paths.BaseDirectory,
                    UseShellExecute = true
                });
                _logger.Info("Browser", $"Открыта ссылка {uri} в {Path.GetFileName(browserExecutablePath)}.");
            }
            else
            {
                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = uri.ToString(),
                    UseShellExecute = true
                });
                _logger.Info("Browser", $"Открыта ссылка {uri} в браузере по умолчанию.");
            }

            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error("Browser", $"Не удалось открыть ссылку: {uri}", ex);
            errorMessage = ex.Message;
            return false;
        }
    }
}

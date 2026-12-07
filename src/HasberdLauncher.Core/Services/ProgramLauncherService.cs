using System.ComponentModel;
using System.Diagnostics;
using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Safe process starter obeying all portable constraints:
/// - Explicit user action only.
/// - WorkingDirectory is always the executable's own folder.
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

    public ProgramLauncherService(IPathService paths, ILoggerService logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public LaunchResult Launch(AppEntry entry, bool forceRunAsAdmin = false)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (string.IsNullOrWhiteSpace(entry.Path))
        {
            const string msg = "Для программы не указан путь к исполняемому файлу.";
            _logger.Warn("Launcher", $"{entry.Name}: {msg}");
            return new LaunchResult(LaunchStatus.InvalidPath, msg);
        }

        string? resolvedPath = _paths.TryResolvePath(entry.Path);
        if (resolvedPath is null)
        {
            string msg = $"Некорректный путь к файлу: {entry.Path}";
            _logger.Error("Launcher", $"{entry.Name}: {msg}");
            return new LaunchResult(LaunchStatus.InvalidPath, msg);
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
            string msg = $"Файл не найден: {entry.Path}";
            _logger.Warn("Launcher", $"{entry.Name}: файл отсутствует ({resolvedPath}).");
            return new LaunchResult(LaunchStatus.FileNotFound, msg, resolvedPath);
        }

        string workingDir = Path.GetDirectoryName(resolvedPath) ?? _paths.BaseDirectory;
        bool elevate = forceRunAsAdmin || entry.RunAsAdmin;
        string arguments = entry.Arguments?.Trim() ?? string.Empty;

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = resolvedPath,
                WorkingDirectory = workingDir,
                Arguments = arguments,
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
            _logger.Info("Launcher", $"Запущена программа \"{entry.Name}\"{modeLabel}: {entry.Path}{argsLabel}");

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
            string msg = $"Файл или путь не найден: {entry.Path}";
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
}

using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Reads removable/fixed drive metrics using DriveInfo without hardcoding drive letters.
/// Also checks Ventoy environment markers, Visual C++ Runtimes readiness, and Scripts counts.
/// </summary>
public sealed class DriveMonitorService : IDriveMonitorService
{
    private const double LowSpaceThresholdPercent = 15.0;
    private const double CriticalSpaceThresholdPercent = 5.0;

    private readonly IPathService _paths;
    private readonly ILoggerService _logger;

    public DriveMonitorService(IPathService paths, ILoggerService logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public DriveStatusInfo GetStatus(bool includeDetails = false)
    {
        string driveRoot = Path.GetPathRoot(_paths.ActiveStorageRoot) ?? _paths.DriveRoot;

        try
        {
            if (string.IsNullOrWhiteSpace(driveRoot) || !Directory.Exists(_paths.ActiveStorageRoot))
            {
                return BuildUnavailableStatus(driveRoot, "Каталог лаунчера недоступен. Проверьте подключение USB-накопителя.");
            }

            var drive = new DriveInfo(driveRoot);
            if (!drive.IsReady)
            {
                return BuildUnavailableStatus(driveRoot, "Накопитель не готов или был извлечён.");
            }

            long total = Math.Max(0, drive.TotalSize);
            long free = Math.Max(0, drive.AvailableFreeSpace);
            long used = Math.Max(0, total - free);

            double usedPercent = total > 0 ? Math.Clamp(used * 100.0 / total, 0.0, 100.0) : 0.0;
            double freePercent = total > 0 ? Math.Clamp(free * 100.0 / total, 0.0, 100.0) : 0.0;

            bool isCritical = total > 0 && freePercent <= CriticalSpaceThresholdPercent;
            bool isLow = total > 0 && !isCritical && freePercent <= LowSpaceThresholdPercent;
            bool isRemovableByOs = drive.DriveType == DriveType.Removable;
            bool hasPortableMarkers = HasPortableMarkers(driveRoot);
            // Removable by OS type (not a physical USB-bus guarantee). Fixed+markers = portable layout, not confirmed USB bus.

            string volumeLabel = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Без метки" : drive.VolumeLabel.Trim();
            string fileSystem = string.IsNullOrWhiteSpace(drive.DriveFormat) ? "—" : drive.DriveFormat.Trim();

            string driveTypeLabel = drive.DriveType switch
            {
                DriveType.Removable => "Съёмный накопитель (Removable)",
                DriveType.Fixed when hasPortableMarkers => "Диск (Fixed) с портативной структурой",
                DriveType.Fixed => "Локальный диск (Fixed)",
                DriveType.Network => "Сетевой диск",
                DriveType.CDRom => "Оптический привод",
                DriveType.Ram => "RAM-диск",
                _ => "Накопитель"
            };

            string shortRoot = driveRoot.TrimEnd('\\', '/');

            string statusText = drive.DriveType switch
            {
                DriveType.Removable => $"Съёмный накопитель {shortRoot} ({fileSystem})",
                DriveType.Fixed when hasPortableMarkers => $"Портативный накопитель {shortRoot} ({fileSystem}, тип: Fixed)",
                DriveType.Fixed => $"Локальный диск {shortRoot} ({fileSystem})",
                _ => $"Накопитель {shortRoot} ({fileSystem})"
            };

            IReadOnlyList<IsoImageInfo> isos = DiscoverIsoImages();
            IReadOnlyList<UsbFolderStatus> folders = includeDetails ? CheckExpectedFolders() : [];

            bool hasVentoyDir = Directory.Exists(Path.Combine(_paths.UsbContainerDirectory, "ventoy")) ||
                                Directory.Exists(Path.Combine(driveRoot, "ventoy"));
            bool hasVentoyLabel = volumeLabel.Contains("ventoy", StringComparison.OrdinalIgnoreCase);
            bool isVentoy = hasVentoyDir || hasVentoyLabel || isos.Count > 0;

            string ventoyStatus = (hasVentoyDir || hasVentoyLabel)
                ? (isos.Count > 0 ? $"Ventoy активен ({isos.Count} ISO)" : "Ventoy раздел")
                : isos.Count > 0
                    ? $"Обнаружено ISO: {isos.Count}"
                    : "Совместимый раздел";

            bool runtimesReady = File.Exists(Path.Combine(_paths.VcRuntimesDirectory, VcRuntimesService.ScriptFileName));
            int scriptFilesCount = CountRealFiles(_paths.ScriptsDirectory);

            return new DriveStatusInfo(
                IsAvailable: true,
                IsRemovableByOs: isRemovableByOs,
                DriveRoot: driveRoot,
                VolumeLabel: volumeLabel,
                FileSystem: fileSystem,
                DriveTypeLabel: driveTypeLabel,
                TotalBytes: total,
                FreeBytes: free,
                UsedBytes: used,
                UsedPercent: usedPercent,
                FreePercent: freePercent,
                IsLowSpace: isLow,
                IsCriticalSpace: isCritical,
                StatusText: statusText,
                ErrorMessage: null,
                IsoImages: isos,
                ExpectedFolders: folders,
                IsVentoyDetected: isVentoy,
                VentoyStatusText: ventoyStatus,
                RuntimesReady: runtimesReady,
                ScriptFilesCount: scriptFilesCount,
                HasPortableMarkers: hasPortableMarkers);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or DriveNotFoundException)
        {
            return BuildUnavailableStatus(driveRoot, ex.Message);
        }
    }

    public int EnsureUsbFolderStructure(out string? errorMessage)
    {
        int created = 0;

        try
        {
            _paths.EnsureLauncherDataDirectories();

            foreach (string relative in _paths.GetExpectedUsbRelativeFolders())
            {
                string fullPath = Path.Combine(
                    _paths.UsbContainerDirectory,
                    relative.Replace('/', Path.DirectorySeparatorChar));

                if (!Directory.Exists(fullPath))
                {
                    Directory.CreateDirectory(fullPath);
                    created++;
                }
            }

            if (created > 0)
            {
                _logger.Info("USB", $"Создано недостающих каталогов структуры USB {AppVersionInfo.DisplayVersion}: {created}.");
            }

            errorMessage = null;
            return created;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.Error("USB", "Не удалось создать структуру каталогов USB.", ex);
            errorMessage = ex.Message;
            return created;
        }
    }

    private IReadOnlyList<IsoImageInfo> DiscoverIsoImages()
    {
        var results = new List<IsoImageInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string[] searchRoots = string.Equals(_paths.UsbContainerDirectory, _paths.DriveRoot.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)
            ? [_paths.UsbContainerDirectory]
            : [_paths.UsbContainerDirectory, _paths.DriveRoot];

        foreach (string root in searchRoots)
        {
            try
            {
                if (!Directory.Exists(root))
                {
                    continue;
                }

                foreach (string file in Directory.EnumerateFiles(root, "*.iso", SearchOption.TopDirectoryOnly))
                {
                    if (!seen.Add(file))
                    {
                        continue;
                    }

                    var info = new FileInfo(file);
                    results.Add(new IsoImageInfo(
                        info.Name,
                        info.FullName,
                        info.Length,
                        ByteSizeFormatter.Format(info.Length)));
                }
            }
            catch
            {
                // Ignore inaccessible root directory.
            }
        }

        return results.OrderBy(i => i.FileName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private IReadOnlyList<UsbFolderStatus> CheckExpectedFolders()
    {
        var list = new List<UsbFolderStatus>();
        foreach (string relative in _paths.GetExpectedUsbRelativeFolders())
        {
            string fullPath = Path.Combine(
                _paths.UsbContainerDirectory,
                relative.Replace('/', Path.DirectorySeparatorChar));

            list.Add(new UsbFolderStatus(relative, fullPath, Directory.Exists(fullPath)));
        }

        return list;
    }

    private static int CountRealFiles(string directory)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                return 0;
            }

            return Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Count(f => !Path.GetFileName(f).Equals(".gitkeep", StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return 0;
        }
    }

    private bool HasPortableMarkers(string driveRoot)
    {
        try
        {
            string root = driveRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string portableLauncherDir = Path.Combine(root, "PortableLauncher");
            string programsDir = Path.Combine(root, _paths.CurrentFolderOverrides.Programs);

            // Strong signals: launcher package or an existing Programs structure on this drive.
            if (File.Exists(Path.Combine(portableLauncherDir, "apps.json"))) return true;
            if (File.Exists(Path.Combine(portableLauncherDir, "Luma-ToolKit.exe"))) return true;
            if (Directory.Exists(programsDir)) return true;

            // Also treat the drive as the active portable target when the launcher is running from it.
            string launcherRoot = NormalizeRoot(_paths.DriveRoot);
            string candidateRoot = NormalizeRoot(driveRoot);
            StringComparison cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (string.Equals(launcherRoot, candidateRoot, cmp) && Directory.Exists(_paths.BaseDirectory))
            {
                // Launcher is located here; if it looks like a portable layout, accept.
                if (Directory.Exists(_paths.ProgramsDirectory) || Directory.Exists(_paths.DataDirectory) || File.Exists(Path.Combine(_paths.BaseDirectory, "apps.json")))
                {
                    return true;
                }
            }
        }
        catch
        {
            // Best-effort heuristic only.
        }

        return false;
    }

    private static string NormalizeRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        string full = Path.GetFullPath(path.Trim());
        string? root = Path.GetPathRoot(full);
        if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
        {
            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static DriveStatusInfo BuildUnavailableStatus(string driveRoot, string errorMessage) => new(
        IsAvailable: false,
        IsRemovableByOs: false,
        DriveRoot: driveRoot,
        VolumeLabel: "Недоступен",
        FileSystem: "—",
        DriveTypeLabel: "Накопитель недоступен",
        TotalBytes: 0,
        FreeBytes: 0,
        UsedBytes: 0,
        UsedPercent: 0,
        FreePercent: 0,
        IsLowSpace: false,
        IsCriticalSpace: true,
        StatusText: "Накопитель недоступен",
        ErrorMessage: errorMessage,
        IsoImages: [],
        ExpectedFolders: [],
        IsVentoyDetected: false,
        VentoyStatusText: "Накопитель недоступен",
        RuntimesReady: false,
        ScriptFilesCount: 0);
}

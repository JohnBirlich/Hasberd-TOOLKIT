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
        string driveRoot = _paths.DriveRoot;

        try
        {
            if (string.IsNullOrWhiteSpace(driveRoot) || !Directory.Exists(_paths.BaseDirectory))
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
            bool isRemovable = drive.DriveType == DriveType.Removable;

            string volumeLabel = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Без метки" : drive.VolumeLabel.Trim();
            string fileSystem = string.IsNullOrWhiteSpace(drive.DriveFormat) ? "—" : drive.DriveFormat.Trim();

            string driveTypeLabel = drive.DriveType switch
            {
                DriveType.Removable => "USB-флешка",
                DriveType.Fixed => "Локальный диск (не поддерживается)",
                DriveType.Network => "Сетевой диск (не поддерживается)",
                DriveType.CDRom => "Оптический привод (не поддерживается)",
                DriveType.Ram => "RAM-диск (не поддерживается)",
                _ => "Накопитель (не поддерживается)"
            };

            string shortRoot = driveRoot.TrimEnd('\\', '/');
            if (!isRemovable)
            {
                return BuildUnavailableStatus(driveRoot, $"Обнаружен {drive.DriveType switch { DriveType.Fixed => "локальный диск/SSD/HDD", DriveType.Network => "сетевой диск", _ => "неподдерживаемый накопитель" }} ({shortRoot}). Luma-ToolKit работает только с USB-флешками.");
            }

            string statusText = $"USB-флешка {shortRoot} ({fileSystem})";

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
                IsRemovable: isRemovable,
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
                ScriptFilesCount: scriptFilesCount);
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

    private static DriveStatusInfo BuildUnavailableStatus(string driveRoot, string errorMessage) => new(
        IsAvailable: false,
        IsRemovable: true,
        DriveRoot: driveRoot,
        VolumeLabel: "Недоступен",
        FileSystem: "—",
        DriveTypeLabel: "Накопитель отключён",
        TotalBytes: 0,
        FreeBytes: 0,
        UsedBytes: 0,
        UsedPercent: 0,
        FreePercent: 0,
        IsLowSpace: false,
        IsCriticalSpace: true,
        StatusText: "USB недоступен",
        ErrorMessage: errorMessage,
        IsoImages: [],
        ExpectedFolders: [],
        IsVentoyDetected: false,
        VentoyStatusText: "Накопитель отключён",
        RuntimesReady: false,
        ScriptFilesCount: 0);
}

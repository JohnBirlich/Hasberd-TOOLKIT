namespace LumaToolKit.Core.Models;

/// <summary>
/// Information about an ISO image discovered on the Ventoy USB root.
/// </summary>
public sealed record IsoImageInfo(
    string FileName,
    string FullPath,
    long SizeBytes,
    string FormattedSize);

/// <summary>
/// Represents expected folder presence status on the USB stick.
/// </summary>
public sealed record UsbFolderStatus(
    string RelativePath,
    string FullPath,
    bool Exists);

/// <summary>
/// Snapshot of the host storage drive where Luma-ToolKit.exe resides.
/// </summary>
public sealed record DriveStatusInfo(
    bool IsAvailable,
    bool IsRemovableByOs,
    string DriveRoot,
    string VolumeLabel,
    string FileSystem,
    string DriveTypeLabel,
    long TotalBytes,
    long FreeBytes,
    long UsedBytes,
    double UsedPercent,
    double FreePercent,
    bool IsLowSpace,
    bool IsCriticalSpace,
    string StatusText,
    string? ErrorMessage,
    IReadOnlyList<IsoImageInfo> IsoImages,
    IReadOnlyList<UsbFolderStatus> ExpectedFolders,
    bool IsVentoyDetected = false,
    string VentoyStatusText = "Не обнаружен",
    bool RuntimesReady = false,
    int ScriptFilesCount = 0,
    bool HasPortableMarkers = false);

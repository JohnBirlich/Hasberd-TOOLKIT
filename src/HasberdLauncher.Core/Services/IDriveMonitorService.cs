using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Inspects the storage drive hosting HASBERD.exe, reports free space,
/// discovers Ventoy ISO images, and optionally creates missing USB folders.
/// </summary>
public interface IDriveMonitorService
{
    DriveStatusInfo GetStatus(bool includeDetails = false);

    /// <summary>
    /// Creates any missing expected folders under Programs/ and Drivers/ without overwriting existing data.
    /// Returns the number of newly created directories.
    /// </summary>
    int EnsureUsbFolderStructure(out string? errorMessage);
}

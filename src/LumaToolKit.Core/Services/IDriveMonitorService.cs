using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Inspects the storage drive hosting Luma-ToolKit.exe, reports free space,
/// discovers Ventoy ISO images, and optionally creates missing USB folders.
/// </summary>
public interface IDriveMonitorService
{
    DriveStatusInfo GetStatus(bool includeDetails = false);

    /// <summary>
    /// Creates the canonical expected folders under Programs/ plus companion Runtimes/Scripts folders.
    /// Drivers is never created. Existing data is not overwritten; returns the number of new directories.
    /// </summary>
    int EnsureUsbFolderStructure(out string? errorMessage);
}

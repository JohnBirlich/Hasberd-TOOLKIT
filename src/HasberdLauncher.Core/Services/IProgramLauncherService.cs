using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Launches portable applications directly from their folder on the USB drive
/// without copying, moving, or modifying program files.
/// </summary>
public interface IProgramLauncherService
{
    LaunchResult Launch(AppEntry entry, bool forceRunAsAdmin = false);
    bool OpenFolderInExplorer(string folderPath, string? selectFilePath, out string? errorMessage);
    bool OpenTextFile(string filePath, out string? errorMessage);
}

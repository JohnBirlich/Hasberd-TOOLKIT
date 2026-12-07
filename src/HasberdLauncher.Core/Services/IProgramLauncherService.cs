using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Launches portable, installer, package, and system Windows applications directly from their own folder
/// without copying, moving, or modifying program files.
/// </summary>
public interface IProgramLauncherService
{
    LaunchResult Launch(AppEntry entry, bool forceRunAsAdmin = false, string? overrideExecutablePath = null);
    bool OpenFolderInExplorer(string folderPath, string? selectFilePath, out string? errorMessage);
    bool OpenTextFile(string filePath, out string? errorMessage);
    bool OpenUrl(string url, string? browserExecutablePath, out string? errorMessage);
}

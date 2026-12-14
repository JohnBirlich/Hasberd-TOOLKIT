using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Starts the selected executable without modifying or moving its source files. The caller may provide
/// a copied Desktop executable path and its working directory for Portable app launches.
/// </summary>
public interface IProgramLauncherService
{
    LaunchResult Launch(
        AppEntry entry,
        bool forceRunAsAdmin = false,
        string? overrideExecutablePath = null,
        string? workingDirectoryOverride = null);
    bool OpenFolderInExplorer(string folderPath, string? selectFilePath, out string? errorMessage);
    bool OpenTextFile(string filePath, out string? errorMessage);
    bool OpenUrl(string url, string? browserExecutablePath, out string? errorMessage);
}

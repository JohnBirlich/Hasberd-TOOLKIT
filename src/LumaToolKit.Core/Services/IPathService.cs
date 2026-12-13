using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Resolves all launcher, configuration, backup, cache, log, program, runtime, driver,
/// and script paths relative to the physical directory of Luma-ToolKit.exe without hardcoding drive letters.
/// </summary>
public interface IPathService
{
    /// <summary>Directory containing Luma-ToolKit.exe (e.g. E:\PortableLauncher).</summary>
    string BaseDirectory { get; }

    /// <summary>Parent container representing the USB/Ventoy root (e.g. E:\).</summary>
    string UsbContainerDirectory { get; }

    /// <summary>
    /// Active library root used for Programs/, Runtimes/, and Scripts/.
    /// Equals UsbContainerDirectory unless the user switches to a detected drive such as C:\.
    /// </summary>
    string ActiveStorageRoot { get; }

    /// <summary>True when ActiveStorageRoot points to a different root than UsbContainerDirectory.</summary>
    bool IsUsingExternalStorageRoot { get; }

    /// <summary>Current normalized folder path overrides.</summary>
    FolderPathOverrides CurrentFolderOverrides { get; }

    /// <summary>OS filesystem root (e.g. E:\) suitable for DriveInfo.</summary>
    string DriveRoot { get; }

    /// <summary>Path to apps.json next to Luma-ToolKit.exe.</summary>
    string AppsConfigPath { get; }

    /// <summary>Path to profiles.json next to Luma-ToolKit.exe.</summary>
    string ProfilesConfigPath { get; }

    /// <summary>Path to sources.json next to Luma-ToolKit.exe.</summary>
    string SourcesConfigPath { get; }

    /// <summary>Path to Data directory next to Luma-ToolKit.exe.</summary>
    string DataDirectory { get; }

    /// <summary>Path to Data/Settings.json.</summary>
    string SettingsPath { get; }

    /// <summary>Path to Data/Logs directory.</summary>
    string LogsDirectory { get; }

    /// <summary>Path to Data/Backups directory for safe automatic config backups.</summary>
    string BackupsDirectory { get; }

    /// <summary>Path to Data/Cache directory for temporary downloads and metadata.</summary>
    string CacheDirectory { get; }

    /// <summary>Path to Data/Logs/install-history.json.</summary>
    string InstallHistoryPath { get; }

    /// <summary>Path to sibling ../Programs directory (supports override from Settings.json).</summary>
    string ProgramsDirectory { get; }

    /// <summary>Path to sibling ../Runtimes directory (supports override from Settings.json).</summary>
    string RuntimesDirectory { get; }

    /// <summary>Path to sibling ../Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025 directory.</summary>
    string VcRuntimesDirectory { get; }


    /// <summary>Path to sibling ../Drivers directory (supports override from Settings.json).</summary>
    string DriversDirectory { get; }

    /// <summary>Path to sibling ../Scripts directory (supports override from Settings.json).</summary>
    string ScriptsDirectory { get; }

    /// <summary>Path to README.txt next to Luma-ToolKit.exe.</summary>
    string ReadmePath { get; }

    /// <summary>Applies configurable relative folder overrides loaded from Settings.json.</summary>
    void ApplyFolderOverrides(FolderPathOverrides? overrides);

    /// <summary>
    /// Optionally redirects Programs/, Runtimes/, and Scripts/ resolution to a detected
    /// drive root (e.g. C:\ when C:\Programs exists) for the current session without writing drive letters into apps.json.
    /// Pass null/empty to restore UsbContainerDirectory.
    /// </summary>
    void SetExternalStorageRoot(string? rootDirectory);

    /// <summary>Resolves a relative or absolute configured path to a canonical OS path.</summary>
    string? TryResolvePath(string? configuredPath);

    /// <summary>Expands %ProgramFiles%, %LocalAppData%, etc. for read-only Windows installation probes.</summary>
    string? TryResolveEnvironmentPath(string? templatePath);

    /// <summary>Converts an absolute path to a portable forward-slash relative path when on the same drive.</summary>
    (string Path, bool IsPortable) ToPortablePath(string fullOrRelativePath);

    /// <summary>Checks whether a resolved path shares the same filesystem root as Luma-ToolKit.exe.</summary>
    bool IsOnSameDrive(string? path);

    /// <summary>Ensures Data, Data/Logs, Data/Backups, and Data/Cache directories exist beside Luma-ToolKit.exe.</summary>
    void EnsureLauncherDataDirectories();

    /// <summary>Gets the canonical expected USB subdirectories under Programs/ (including all 52 program folders), Runtimes/, and Scripts/.</summary>
    IReadOnlyList<string> GetExpectedUsbRelativeFolders(IEnumerable<AppEntry>? customApps = null);
}

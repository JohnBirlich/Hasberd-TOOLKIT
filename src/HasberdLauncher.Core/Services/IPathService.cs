namespace HasberdLauncher.Core.Services;

/// <summary>
/// Resolves all launcher, configuration, log, program, and driver paths
/// relative to the physical directory of HASBERD.exe without hardcoding drive letters.
/// </summary>
public interface IPathService
{
    /// <summary>Directory containing HASBERD.exe (e.g. E:\PortableLauncher).</summary>
    string BaseDirectory { get; }

    /// <summary>Parent container representing the USB/Ventoy root (e.g. E:\).</summary>
    string UsbContainerDirectory { get; }

    /// <summary>OS filesystem root (e.g. E:\) suitable for DriveInfo.</summary>
    string DriveRoot { get; }

    /// <summary>Path to apps.json next to HASBERD.exe.</summary>
    string AppsConfigPath { get; }

    /// <summary>Path to Data directory next to HASBERD.exe.</summary>
    string DataDirectory { get; }

    /// <summary>Path to Data/Settings.json.</summary>
    string SettingsPath { get; }

    /// <summary>Path to Data/Logs directory.</summary>
    string LogsDirectory { get; }

    /// <summary>Path to sibling ../Programs directory.</summary>
    string ProgramsDirectory { get; }

    /// <summary>Path to sibling ../Drivers directory.</summary>
    string DriversDirectory { get; }

    /// <summary>Path to README.txt next to HASBERD.exe.</summary>
    string ReadmePath { get; }

    /// <summary>Resolves a relative or absolute configured path to a canonical OS path.</summary>
    string? TryResolvePath(string? configuredPath);

    /// <summary>Converts an absolute path to a portable forward-slash relative path when on the same drive.</summary>
    (string Path, bool IsPortable) ToPortablePath(string fullOrRelativePath);

    /// <summary>Checks whether a resolved path shares the same filesystem root as HASBERD.exe.</summary>
    bool IsOnSameDrive(string? path);

    /// <summary>Ensures Data and Data/Logs directories exist beside HASBERD.exe.</summary>
    void EnsureLauncherDataDirectories();

    /// <summary>Gets the canonical expected USB subdirectories under Programs/ and Drivers/.</summary>
    IReadOnlyList<string> GetExpectedUsbRelativeFolders();
}

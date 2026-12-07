using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Drive-letter-independent path service rooted at the directory containing HASBERD.exe.
/// Safe for single-file self-contained .NET 10 builds on exFAT USB drives.
/// </summary>
public sealed class PortablePathService : IPathService
{
    public static readonly IReadOnlyList<string> DriverSubfolders =
    [
        "WiFi",
        "Bluetooth",
        "Chipset",
        "Other"
    ];

    public PortablePathService(string? baseDirectoryOverride = null)
    {
        string rawBase = !string.IsNullOrWhiteSpace(baseDirectoryOverride)
            ? baseDirectoryOverride
            : DetectExecutableDirectory();

        BaseDirectory = TrimTrailingSeparators(Path.GetFullPath(rawBase));
        DriveRoot = Path.GetPathRoot(BaseDirectory) ?? BaseDirectory;

        DirectoryInfo? parent = Directory.GetParent(BaseDirectory);
        UsbContainerDirectory = parent is not null
            ? TrimTrailingSeparators(parent.FullName)
            : BaseDirectory;

        AppsConfigPath = Path.Combine(BaseDirectory, "apps.json");
        DataDirectory = Path.Combine(BaseDirectory, "Data");
        SettingsPath = Path.Combine(DataDirectory, "Settings.json");
        LogsDirectory = Path.Combine(DataDirectory, "Logs");
        ProgramsDirectory = Path.Combine(UsbContainerDirectory, "Programs");
        DriversDirectory = Path.Combine(UsbContainerDirectory, "Drivers");
        ReadmePath = Path.Combine(BaseDirectory, "README.txt");
    }

    public string BaseDirectory { get; }
    public string UsbContainerDirectory { get; }
    public string DriveRoot { get; }
    public string AppsConfigPath { get; }
    public string DataDirectory { get; }
    public string SettingsPath { get; }
    public string LogsDirectory { get; }
    public string ProgramsDirectory { get; }
    public string DriversDirectory { get; }
    public string ReadmePath { get; }

    public string? TryResolvePath(string? configuredPath)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            return null;
        }

        string trimmed = configuredPath.Trim().Trim('"');
        if (trimmed.Length == 0 || trimmed.Contains('\0'))
        {
            return null;
        }

        // Convert both separator variants so apps.json works regardless of '/' or '\'.
        string normalized = trimmed
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);

        if (normalized.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            return null;
        }

        try
        {
            return Path.IsPathRooted(normalized)
                ? Path.GetFullPath(normalized)
                : Path.GetFullPath(Path.Combine(BaseDirectory, normalized));
        }
        catch
        {
            return null;
        }
    }

    public (string Path, bool IsPortable) ToPortablePath(string fullOrRelativePath)
    {
        if (string.IsNullOrWhiteSpace(fullOrRelativePath))
        {
            return (string.Empty, false);
        }

        string? resolved = TryResolvePath(fullOrRelativePath);
        if (resolved is null)
        {
            return (fullOrRelativePath.Trim().Replace('\\', '/'), false);
        }

        if (!IsOnSameDrive(resolved))
        {
            return (resolved.Replace('\\', '/'), false);
        }

        string relative = System.IO.Path.GetRelativePath(BaseDirectory, resolved).Replace('\\', '/');
        return (relative, true);
    }

    public bool IsOnSameDrive(string? path)
    {
        string? resolved = TryResolvePath(path);
        if (resolved is null)
        {
            return false;
        }

        string? targetRoot = Path.GetPathRoot(resolved);
        if (string.IsNullOrEmpty(targetRoot))
        {
            return false;
        }

        return string.Equals(
            TrimTrailingSeparators(targetRoot),
            TrimTrailingSeparators(DriveRoot),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    public void EnsureLauncherDataDirectories()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }

    public IReadOnlyList<string> GetExpectedUsbRelativeFolders()
    {
        var folders = new List<string>
        {
            "Programs"
        };

        foreach (var cat in CategoryCatalog.AssignableCategories)
        {
            folders.Add($"Programs/{cat.FolderName}");
        }

        folders.Add("Drivers");
        foreach (string sub in DriverSubfolders)
        {
            folders.Add($"Drivers/{sub}");
        }

        return folders;
    }

    private static string DetectExecutableDirectory()
    {
        // Environment.ProcessPath always resolves to the real HASBERD.exe path on USB
        // even in .NET 10 single-file self-contained publish mode.
        string? processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath))
        {
            string? dir = Path.GetDirectoryName(processPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                return dir;
            }
        }

        return AppContext.BaseDirectory;
    }

    private static string TrimTrailingSeparators(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return path;
        }

        string? root = Path.GetPathRoot(path);
        if (string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}

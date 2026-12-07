using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Drive-letter-independent path service rooted at the directory containing HASBERD.exe.
/// Safe for single-file self-contained .NET 10 builds on exFAT USB drives.
/// Supports configurable folder overrides via Data/Settings.json.
/// </summary>
public sealed class PortablePathService : IPathService
{
    public static readonly IReadOnlyList<string> DriverSubfolders =
    [
        "WiFi",
        "Bluetooth",
        "Chipset",
        "Audio",
        "GPU",
        "Other"
    ];

    public static readonly IReadOnlyList<string> SharedProgramSubfolders =
    [
        "Browsers",
        "Utilities",
        "Network",
        "Other"
    ];

    public static readonly IReadOnlyList<string> BasicProgramSubfolders =
    [
        "Utilities",
        "Archives"
    ];

    public static readonly IReadOnlyList<string> AdvancedProgramSubfolders =
    [
        "Utilities",
        "Network",
        "Development",
        "Diagnostics",
        "Other"
    ];

    private FolderPathOverrides _overrides = new();

    public PortablePathService(string? baseDirectoryOverride = null, FolderPathOverrides? folderOverrides = null)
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
        ProfilesConfigPath = Path.Combine(BaseDirectory, "profiles.json");
        SourcesConfigPath = Path.Combine(BaseDirectory, "sources.json");
        DataDirectory = Path.Combine(BaseDirectory, "Data");
        SettingsPath = Path.Combine(DataDirectory, "Settings.json");
        LogsDirectory = Path.Combine(DataDirectory, "Logs");
        BackupsDirectory = Path.Combine(DataDirectory, "Backups");
        CacheDirectory = Path.Combine(DataDirectory, "Cache");
        InstallHistoryPath = Path.Combine(LogsDirectory, "install-history.json");
        ReadmePath = Path.Combine(BaseDirectory, "README.txt");

        ApplyFolderOverrides(folderOverrides);
    }

    public string BaseDirectory { get; }
    public string UsbContainerDirectory { get; }
    public string DriveRoot { get; }
    public string AppsConfigPath { get; }
    public string ProfilesConfigPath { get; }
    public string SourcesConfigPath { get; }
    public string DataDirectory { get; }
    public string SettingsPath { get; }
    public string LogsDirectory { get; }
    public string BackupsDirectory { get; }
    public string CacheDirectory { get; }
    public string InstallHistoryPath { get; }
    public string ProgramsDirectory { get; private set; } = string.Empty;
    public string RuntimesDirectory { get; private set; } = string.Empty;
    public string VcRuntimesDirectory { get; private set; } = string.Empty;
    public string DriversDirectory { get; private set; } = string.Empty;
    public string ScriptsDirectory { get; private set; } = string.Empty;
    public string ReadmePath { get; }

    public void ApplyFolderOverrides(FolderPathOverrides? overrides)
    {
        _overrides = (overrides ?? new FolderPathOverrides()).Clone();
        _overrides.Normalize();

        ProgramsDirectory = CombineUsbRelative(_overrides.Programs);
        RuntimesDirectory = CombineUsbRelative(_overrides.Runtimes);
        VcRuntimesDirectory = Path.Combine(
            RuntimesDirectory,
            _overrides.VcRuntimesSubfolder.Replace('/', Path.DirectorySeparatorChar));
        DriversDirectory = CombineUsbRelative(_overrides.Drivers);
        ScriptsDirectory = CombineUsbRelative(_overrides.Scripts);
    }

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

        // Support %VAR% templates when resolving System program targets.
        if (trimmed.Contains('%'))
        {
            string expanded = Environment.ExpandEnvironmentVariables(trimmed);
            if (!expanded.Contains('%'))
            {
                trimmed = expanded;
            }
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

    public string? TryResolveEnvironmentPath(string? templatePath)
    {
        if (string.IsNullOrWhiteSpace(templatePath))
        {
            return null;
        }

        try
        {
            string expanded = Environment.ExpandEnvironmentVariables(templatePath.Trim().Trim('"'));
            if (expanded.Contains('%') || expanded.Contains('\0'))
            {
                return null;
            }

            string normalized = expanded
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);

            if (!Path.IsPathRooted(normalized))
            {
                return null;
            }

            return Path.GetFullPath(normalized);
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

        string relative = Path.GetRelativePath(BaseDirectory, resolved).Replace('\\', '/');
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
        Directory.CreateDirectory(BackupsDirectory);
        Directory.CreateDirectory(CacheDirectory);
    }

    public IReadOnlyList<string> GetExpectedUsbRelativeFolders()
    {
        string p = _overrides.Programs;
        string r = _overrides.Runtimes;
        string d = _overrides.Drivers;
        string s = _overrides.Scripts;

        var folders = new List<string>
        {
            p,
            $"{p}/Shared"
        };

        foreach (string sub in SharedProgramSubfolders)
        {
            folders.Add($"{p}/Shared/{sub}");
        }

        folders.Add($"{p}/Basic");
        foreach (string sub in BasicProgramSubfolders)
        {
            folders.Add($"{p}/Basic/{sub}");
        }

        folders.Add($"{p}/Advanced");
        foreach (string sub in AdvancedProgramSubfolders)
        {
            folders.Add($"{p}/Advanced/{sub}");
        }

        folders.Add(r);
        folders.Add($"{r}/{_overrides.VcRuntimesSubfolder}");

        folders.Add(d);
        foreach (string sub in DriverSubfolders)
        {
            folders.Add($"{d}/{sub}");
        }

        folders.Add(s);
        return folders;
    }

    private string CombineUsbRelative(string relative)
    {
        string normalized = relative.Replace('/', Path.DirectorySeparatorChar);
        return TrimTrailingSeparators(Path.GetFullPath(Path.Combine(UsbContainerDirectory, normalized)));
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

using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Drive-letter-independent path service rooted at the directory containing HASBERD.exe.
/// Safe for single-file self-contained .NET 10 builds on exFAT USB drives.
/// Supports configurable folder overrides via Data/Settings.json and optional session-scoped
/// switching to a detected external Programs/ root (e.g. C:\Programs) while keeping apps.json 100% relative.
/// </summary>
public sealed class PortablePathService : IPathService
{
    public static readonly IReadOnlyList<string> DriverSubfolders = UsbHierarchyCatalog.DriverSubfolders;
    public static readonly IReadOnlyList<string> SharedProgramSubfolders = UsbHierarchyCatalog.SharedCategorySubfolders;
    public static readonly IReadOnlyList<string> BasicProgramSubfolders = UsbHierarchyCatalog.BasicCategorySubfolders;
    public static readonly IReadOnlyList<string> AdvancedProgramSubfolders = UsbHierarchyCatalog.AdvancedCategorySubfolders;

    private FolderPathOverrides _overrides = new();
    private string? _externalStorageRoot;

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
    public string ActiveStorageRoot => string.IsNullOrWhiteSpace(_externalStorageRoot)
        ? UsbContainerDirectory
        : _externalStorageRoot;
    public bool IsUsingExternalStorageRoot =>
        !string.IsNullOrWhiteSpace(_externalStorageRoot) &&
        !string.Equals(
            TrimTrailingSeparators(_externalStorageRoot),
            TrimTrailingSeparators(UsbContainerDirectory),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    public FolderPathOverrides CurrentFolderOverrides => _overrides.Clone();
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
        RefreshStorageDirectories();
    }

    public void SetExternalStorageRoot(string? rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory))
        {
            _externalStorageRoot = null;
        }
        else
        {
            string full = TrimTrailingSeparators(Path.GetFullPath(rootDirectory.Trim()));
            StringComparison cmp = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            _externalStorageRoot = string.Equals(full, TrimTrailingSeparators(UsbContainerDirectory), cmp)
                ? null
                : full;
        }

        RefreshStorageDirectories();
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

        string slashForm = trimmed.Replace('\\', '/');

        // When using an external storage root (e.g. C:\ where C:\Programs lives),
        // map canonical sibling relative paths (../Programs/..., ../Runtimes/..., ../Drivers/..., ../Scripts/...)
        // onto ActiveStorageRoot so apps.json stays 100% relative and drive-letter-free.
        if (IsUsingExternalStorageRoot && slashForm.StartsWith("../", StringComparison.Ordinal))
        {
            string tail = slashForm[3..];
            if (IsLibraryRelativeTail(tail))
            {
                try
                {
                    string osTail = tail.Replace('/', Path.DirectorySeparatorChar);
                    if (osTail.IndexOfAny(Path.GetInvalidPathChars()) < 0)
                    {
                        return Path.GetFullPath(Path.Combine(ActiveStorageRoot, osTail));
                    }
                }
                catch
                {
                    return null;
                }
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

        // If pointing inside the active external storage root (e.g. C:\Programs\...),
        // store strictly as canonical "../Programs/..." so apps.json never hardcodes a drive letter.
        if (IsUsingExternalStorageRoot)
        {
            string extRoot = Path.GetFullPath(ActiveStorageRoot);
            string extPrefix = extRoot.EndsWith(Path.DirectorySeparatorChar)
                ? extRoot
                : extRoot + Path.DirectorySeparatorChar;
            StringComparison cmp = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            if (resolved.StartsWith(extPrefix, cmp))
            {
                string tail = Path.GetRelativePath(extRoot, resolved).Replace('\\', '/');
                if (!tail.StartsWith("..", StringComparison.Ordinal) && IsLibraryRelativeTail(tail))
                {
                    return ($"../{tail}", true);
                }
            }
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

        StringComparison cmp = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (string.Equals(TrimTrailingSeparators(targetRoot), TrimTrailingSeparators(DriveRoot), cmp))
        {
            return true;
        }

        if (IsUsingExternalStorageRoot)
        {
            string? activeDriveRoot = Path.GetPathRoot(ActiveStorageRoot);
            if (!string.IsNullOrEmpty(activeDriveRoot) &&
                string.Equals(TrimTrailingSeparators(targetRoot), TrimTrailingSeparators(activeDriveRoot), cmp))
            {
                return true;
            }
        }

        return false;
    }

    public void EnsureLauncherDataDirectories()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(BackupsDirectory);
        Directory.CreateDirectory(CacheDirectory);
    }

    public IReadOnlyList<string> GetExpectedUsbRelativeFolders(IEnumerable<AppEntry>? customApps = null) =>
        UsbHierarchyCatalog.GetExpectedRelativeFolders(_overrides, customApps);

    private void RefreshStorageDirectories()
    {
        ProgramsDirectory = CombineStorageRelative(_overrides.Programs);
        RuntimesDirectory = CombineStorageRelative(_overrides.Runtimes);
        VcRuntimesDirectory = Path.Combine(
            RuntimesDirectory,
            _overrides.VcRuntimesSubfolder.Replace('/', Path.DirectorySeparatorChar));
        DriversDirectory = CombineStorageRelative(_overrides.Drivers);
        ScriptsDirectory = CombineStorageRelative(_overrides.Scripts);
    }

    private bool IsLibraryRelativeTail(string tail)
    {
        return MatchesPrefix(tail, _overrides.Programs) ||
               MatchesPrefix(tail, _overrides.Runtimes) ||
               MatchesPrefix(tail, _overrides.Drivers) ||
               MatchesPrefix(tail, _overrides.Scripts);
    }

    private static bool MatchesPrefix(string tail, string segment) =>
        string.Equals(tail, segment, StringComparison.OrdinalIgnoreCase) ||
        tail.StartsWith(segment + "/", StringComparison.OrdinalIgnoreCase);

    private string CombineStorageRelative(string relative)
    {
        string normalized = relative.Replace('/', Path.DirectorySeparatorChar);
        return TrimTrailingSeparators(Path.GetFullPath(Path.Combine(ActiveStorageRoot, normalized)));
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

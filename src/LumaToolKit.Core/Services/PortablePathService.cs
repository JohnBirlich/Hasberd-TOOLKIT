using System.Linq;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Drive-letter-independent path service rooted at the directory containing Luma-ToolKit.exe.
/// Safe for single-file self-contained .NET 10 builds on exFAT USB drives.
/// Supports configurable folder overrides via Data/Settings.json and optional session-scoped
/// switching to a detected external Programs/ root (e.g. C:\Programs) while keeping apps.json 100% relative.
/// </summary>
public sealed class PortablePathService : IPathService
{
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
                    if (osTail.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                    {
                        return null;
                    }

                    string resolved = Path.GetFullPath(Path.Combine(ActiveStorageRoot, osTail));
                    return PreferExistingLegacyOrFlatVariant(resolved, tail, ActiveStorageRoot) ?? resolved;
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
            string resolved = Path.IsPathRooted(normalized)
                ? Path.GetFullPath(normalized)
                : Path.GetFullPath(Path.Combine(BaseDirectory, normalized));

            // Compat: if a canonical flat Programs path doesn't exist but the same file/folder
            // exists in a legacy profile folder (Shared/Basic/Advanced), resolve to the existing one.
            // Also supports the reverse (legacy config + flat physical layout). No files are moved/copied.
            if (!Path.IsPathRooted(normalized))
            {
                string storageRoot = slashForm.StartsWith("../", StringComparison.Ordinal)
                    ? UsbContainerDirectory
                    : BaseDirectory;
                string? compat = PreferExistingLegacyOrFlatVariant(resolved, slashForm, storageRoot);
                if (compat is not null)
                {
                    return compat;
                }
            }

            return resolved;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Backward-compat resolver for the Programs layout migration.
    /// If <paramref name="resolved"/> exists, returns it. Otherwise tries equivalent legacy/flat
    /// Programs paths under <paramref name="storageRoot"/> and returns the first existing one.
    /// Returns null when no compat candidate exists (caller should use <paramref name="resolved"/>).
    /// </summary>
    private static string? PreferExistingLegacyOrFlatVariant(string resolved, string relativeSlashForm, string storageRoot)
    {
        if (File.Exists(resolved) || Directory.Exists(resolved))
        {
            return resolved;
        }

        // Only handle relative Programs paths (../Programs/... or Programs/...).
        string prefix;
        string tail;
        if (relativeSlashForm.StartsWith("../", StringComparison.Ordinal))
        {
            prefix = "../";
            tail = relativeSlashForm[3..];
        }
        else
        {
            prefix = string.Empty;
            tail = relativeSlashForm.TrimStart('/');
        }

        if (!tail.StartsWith("Programs/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string[] segments = tail.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 3) // Programs/<something>/<something>
        {
            return null;
        }

        // segments[0] == Programs
        string second = segments[1];
        bool secondIsProfile = CategoryCatalog.IsProfileSegment(second);

        IEnumerable<string> candidateTails;
        if (secondIsProfile)
        {
            // Legacy profile-segment path -> try flat equivalent (remove profile segment).
            string flatTail = string.Join('/', segments.Where((_, i) => i != 1));
            candidateTails = [flatTail];
        }
        else
        {
            // Flat path -> try legacy profile-segment locations.
            string rest = string.Join('/', segments.Skip(1));
            candidateTails =
            [
                $"Programs/{ProfileKeys.Shared}/{rest}",
                $"Programs/{ProfileKeys.Basic}/{rest}",
                $"Programs/{ProfileKeys.Advanced}/{rest}"
            ];
        }

        string? parentMatch = null;

        foreach (string candidateTail in candidateTails)
        {
            try
            {
                string osTail = candidateTail.Replace('/', Path.DirectorySeparatorChar);
                if (osTail.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                {
                    continue;
                }

                // storageRoot is the root that contains "Programs/..." (e.g. USB root or external storage root).
                string candidate = Path.GetFullPath(Path.Combine(storageRoot, osTail));
                if (File.Exists(candidate) || Directory.Exists(candidate))
                {
                    return candidate;
                }

                // Weaker compat: exact file name may differ (legacy alias), but if the legacy
                // program/type folder exists, return the mapped path so availability probing can
                // find the actual file inside that folder. Keep first parent match as fallback.
                if (parentMatch is null)
                {
                    string? parent = Path.GetDirectoryName(candidate);
                    if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent))
                    {
                        parentMatch = candidate;
                    }
                    else
                    {
                        // Also accept when the program folder exists (one level up from Installer/Portable/Package).
                        string? programFolder = UnwrapStorageSubfolderStatic(parent);
                        if (!string.IsNullOrWhiteSpace(programFolder) && Directory.Exists(programFolder))
                        {
                            parentMatch = candidate;
                        }
                    }
                }
            }
            catch
            {
                // ignore invalid candidate
            }
        }

        // Compat for category renames/moves in the flat layout:
        // if the same filename (or a known legacy alias) exists under Programs/*/*/<Installer|Portable|Package>/, use it.
        // This runs before parentMatch because parentMatch may point to a non-existent canonical filename
        // inside an existing legacy folder while the actual file has a legacy alias name.
        try
        {
            string fileName = Path.GetFileName(resolved);
            string? leaf = Path.GetFileName(Path.GetDirectoryName(resolved));
            if (!string.IsNullOrWhiteSpace(fileName) &&
                !string.IsNullOrWhiteSpace(leaf) &&
                (leaf.Equals("Installer", StringComparison.OrdinalIgnoreCase) ||
                 leaf.Equals("Portable", StringComparison.OrdinalIgnoreCase) ||
                 leaf.Equals("Package", StringComparison.OrdinalIgnoreCase)))
            {
                string programsRoot = Path.Combine(storageRoot, segments[0]);
                if (Directory.Exists(programsRoot))
                {
                    var nameCandidates = new List<string> { fileName };
                    // Known legacy filename aliases (do not rename existing files).
                    if (fileName.Equals("tor-browser-windows-x86_64.exe", StringComparison.OrdinalIgnoreCase))
                        nameCandidates.Add("torbrowser-install-win64.exe");
                    if (fileName.Equals("torbrowser-install-win64.exe", StringComparison.OrdinalIgnoreCase))
                        nameCandidates.Add("tor-browser-windows-x86_64.exe");
                    if (fileName.Equals("StarDeskSetup.exe", StringComparison.OrdinalIgnoreCase))
                        nameCandidates.Add("StarDesk.exe");
                    if (fileName.Equals("StarDesk.exe", StringComparison.OrdinalIgnoreCase))
                        nameCandidates.Add("StarDeskSetup.exe");
                    if (fileName.Equals("setup.exe", StringComparison.OrdinalIgnoreCase))
                        nameCandidates.Add("OfficeProPlus.exe");
                    if (fileName.Equals("OfficeProPlus.exe", StringComparison.OrdinalIgnoreCase))
                        nameCandidates.Add("setup.exe");

                    var allMatches = new List<string>();
                    foreach (string name in nameCandidates.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        allMatches.AddRange(Directory.EnumerateFiles(programsRoot, name, SearchOption.AllDirectories).Select(Path.GetFullPath));
                    }

                    // Prefer the actual resolved path's category/app context when possible (same leaf type).
                    string? sameLeaf = allMatches.FirstOrDefault(f =>
                        string.Equals(Path.GetFileName(Path.GetDirectoryName(f)), leaf, StringComparison.OrdinalIgnoreCase));
                    if (!string.IsNullOrWhiteSpace(sameLeaf)) return sameLeaf;

                    string? anyLeaf = allMatches.FirstOrDefault(f =>
                    {
                        string? parentName = Path.GetFileName(Path.GetDirectoryName(f));
                        return parentName is not null &&
                               (parentName.Equals("Installer", StringComparison.OrdinalIgnoreCase) ||
                                parentName.Equals("Portable", StringComparison.OrdinalIgnoreCase) ||
                                parentName.Equals("Package", StringComparison.OrdinalIgnoreCase));
                    });
                    if (!string.IsNullOrWhiteSpace(anyLeaf)) return anyLeaf;
                }
            }
        }
        catch
        {
            // best-effort compat only
        }

        if (parentMatch is not null)
        {
            return parentMatch;
        }

        return null;
    }

    private static string? UnwrapStorageSubfolderStatic(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        string leaf = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (leaf.Equals("Installer", StringComparison.OrdinalIgnoreCase) ||
            leaf.Equals("Portable", StringComparison.OrdinalIgnoreCase) ||
            leaf.Equals("Package", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetDirectoryName(folder);
        }

        return null;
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
        // Environment.ProcessPath always resolves to the real Luma-ToolKit.exe path on USB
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

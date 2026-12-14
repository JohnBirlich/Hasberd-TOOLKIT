using System.Security.Cryptography;
using System.Text;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Builds transient catalog entries from the canonical Programs/{Category}/{Application}
/// directory tree. The filesystem is the source of newly discovered applications; apps.json
/// remains the source of user-authored metadata for entries that are already registered.
/// </summary>
public static class ProgramsFolderCatalog
{
    private static readonly HashSet<string> StorageFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Installer", "Portable", "Package"
    };

    private static readonly HashSet<string> ExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".msi", ".msix", ".bat", ".cmd"
    };

    public static IReadOnlyList<AppEntry> DiscoverUnregisteredFolders(
        string programsDirectory,
        IEnumerable<AppEntry> registeredEntries,
        Func<string?, string?> resolvePath,
        Func<string, string> toPortablePath)
    {
        ArgumentNullException.ThrowIfNull(registeredEntries);
        ArgumentNullException.ThrowIfNull(resolvePath);
        ArgumentNullException.ThrowIfNull(toPortablePath);
        if (string.IsNullOrWhiteSpace(programsDirectory) || !Directory.Exists(programsDirectory)) return [];

        string root = Path.GetFullPath(programsDirectory);
        var registeredFolders = new HashSet<string>(PathComparer);
        foreach (AppEntry entry in registeredEntries)
        {
            if (entry is null) continue;
            string? resolved = resolvePath(entry.Path);
            if (string.IsNullOrWhiteSpace(resolved)) resolved = resolvePath(entry.MainExecutable);
            if (string.IsNullOrWhiteSpace(resolved)) continue;
            string candidate = Path.GetFullPath(resolved);
            if (File.Exists(candidate) ||
                (!Directory.Exists(candidate) && ExecutableExtensions.Contains(Path.GetExtension(candidate))))
            {
                candidate = Path.GetDirectoryName(candidate) ?? candidate;
            }
            if (StorageFolders.Contains(Path.GetFileName(candidate) ?? string.Empty))
            {
                candidate = Path.GetDirectoryName(candidate) ?? candidate;
            }
            registeredFolders.Add(Normalize(candidate));
        }

        var discovered = new List<AppEntry>();
        IEnumerable<string> categories;
        try { categories = Directory.EnumerateDirectories(root).ToArray(); }
        catch { return []; }

        foreach (string categoryDirectory in categories)
        {
            string categoryFolder = Path.GetFileName(categoryDirectory) ?? string.Empty;
            if (!UsbHierarchyCatalog.DefaultCategorySubfolders.Contains(categoryFolder, StringComparer.OrdinalIgnoreCase))
                continue;

            string categoryKey = CategoryCatalog.NormalizeAssignableKey(categoryFolder);
            IEnumerable<string> appDirectories;
            try { appDirectories = Directory.EnumerateDirectories(categoryDirectory).ToArray(); }
            catch { continue; }

            foreach (string appDirectory in appDirectories)
            {
                string fullAppDirectory = Path.GetFullPath(appDirectory);
                if (registeredFolders.Contains(Normalize(fullAppDirectory))) continue;

                HashSet<string> children;
                try
                {
                    children = Directory.EnumerateDirectories(fullAppDirectory)
                        .Select(path => Path.GetFileName(path) ?? string.Empty)
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                }
                catch { children = new HashSet<string>(StringComparer.OrdinalIgnoreCase); }

                string programType = children.Contains("Portable") ? nameof(ProgramType.Portable)
                    : children.Contains("Installer") ? nameof(ProgramType.Installer)
                    : children.Contains("Package") ? nameof(ProgramType.Package)
                    : nameof(ProgramType.Portable);

                string name = Path.GetFileName(fullAppDirectory) ?? string.Empty;
                string id = CreateStableId(categoryKey, name, fullAppDirectory);
                discovered.Add(new AppEntry
                {
                    Id = id,
                    Name = name,
                    Category = categoryKey,
                    Profiles = [ProfileKeys.Basic, ProfileKeys.Advanced],
                    ProgramType = programType,
                    Path = toPortablePath(fullAppDirectory),
                    MainExecutable = string.Empty,
                    SourceId = id,
                    IsBrowser = string.Equals(categoryKey, "Browsers", StringComparison.OrdinalIgnoreCase)
                });
            }
        }

        return discovered
            .OrderBy(entry => entry.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    private static StringComparer PathComparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static string CreateStableId(string category, string name, string fullPath)
    {
        string slug = string.Join("-", (category + "-" + name)
            .ToLowerInvariant()
            .Split(new[] { ' ', '-', '_', '.', '(', ')', '[', ']' }, StringSplitOptions.RemoveEmptyEntries));
        slug = new string(slug.Where(character => char.IsLetterOrDigit(character) || character == '-').ToArray());
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Normalize(fullPath))))[..8].ToLowerInvariant();
        return $"folder-{slug}-{hash}";
    }
}

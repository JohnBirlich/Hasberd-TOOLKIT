using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Utilities;

/// <summary>
/// Single source of truth for all HASBERD TOOLKIT program categories
/// and path-based inference for v2 (Programs/{Shared,Basic,Advanced}/{Category}/...) and legacy v1 trees.
/// </summary>
public static class CategoryCatalog
{
    public static readonly IReadOnlyList<CategoryDefinition> AllSidebarCategories =
    [
        new(AppCategory.All,         "All",         "Все программы",      string.Empty,   "#8B5CF6", "#267C3AED", "IconCategoryAll",         false),
        new(AppCategory.Browsers,    "Browsers",    "Браузеры",           "Browsers",     "#38BDF8", "#2438BDF8", "IconCategoryBrowsers",    true),
        new(AppCategory.Utilities,   "Utilities",   "Системные утилиты",  "Utilities",    "#A78BFA", "#24A78BFA", "IconCategoryUtilities",   true),
        new(AppCategory.Diagnostics, "Diagnostics", "Диагностика",        "Diagnostics",  "#22D3EE", "#2422D3EE", "IconCategoryDiagnostics", true),
        new(AppCategory.Multimedia,  "Multimedia",  "Мультимедиа",        "Multimedia",   "#F472B6", "#24F472B6", "IconCategoryMultimedia",  true),
        new(AppCategory.Development, "Development", "Разработка",         "Development",  "#60A5FA", "#2460A5FA", "IconCategoryDevelopment", true),
        new(AppCategory.Network,     "Network",     "Сеть",               "Network",      "#2DD4BF", "#242DD4BF", "IconCategoryNetwork",     true),
        new(AppCategory.Archives,    "Archives",    "Архиваторы",         "Archives",     "#C084FC", "#24C084FC", "IconCategoryArchives",    true),
        new(AppCategory.Other,       "Other",       "Другое",             "Other",        "#94A3B8", "#2494A3B8", "IconCategoryOther",       true)
    ];

    public static readonly IReadOnlyList<CategoryDefinition> AssignableCategories =
        AllSidebarCategories.Where(c => c.IsAssignable).ToArray();

    private static readonly HashSet<string> ProfileFolderSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        ProfileKeys.Shared,
        ProfileKeys.Basic,
        ProfileKeys.Advanced
    };

    private static readonly Dictionary<string, CategoryDefinition> ByKey =
        AllSidebarCategories.ToDictionary(c => c.Key, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, CategoryDefinition> ByDisplayName =
        AllSidebarCategories.ToDictionary(c => c.DisplayName, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["browser"] = "Browsers",
        ["system"] = "Utilities",
        ["system utilities"] = "Utilities",
        ["utility"] = "Utilities",
        ["tools"] = "Utilities",
        ["runtimes"] = "Utilities",
        ["runtime"] = "Utilities",
        ["diagnostic"] = "Diagnostics",
        ["hardware"] = "Diagnostics",
        ["benchmarks"] = "Diagnostics",
        ["media"] = "Multimedia",
        ["audio"] = "Multimedia",
        ["video"] = "Multimedia",
        ["dev"] = "Development",
        ["coding"] = "Development",
        ["net"] = "Network",
        ["internet"] = "Network",
        ["archive"] = "Archives",
        ["archivers"] = "Archives",
        ["compression"] = "Archives",
        ["office"] = "Other",
        ["games"] = "Other",
        ["misc"] = "Other",
        ["утилиты"] = "Utilities"
    };

    /// <summary>
    /// Resolves any stored category key or alias to a canonical assignable category key (never "All", never a profile name).
    /// </summary>
    public static string NormalizeAssignableKey(string? rawCategory)
    {
        if (string.IsNullOrWhiteSpace(rawCategory))
        {
            return "Other";
        }

        string trimmed = rawCategory.Trim();

        if (ProfileFolderSegments.Contains(trimmed))
        {
            return "Other";
        }

        if (ByKey.TryGetValue(trimmed, out var def) && def.IsAssignable)
        {
            return def.Key;
        }

        if (ByDisplayName.TryGetValue(trimmed, out var byName) && byName.IsAssignable)
        {
            return byName.Key;
        }

        if (Aliases.TryGetValue(trimmed, out var aliasKey))
        {
            return aliasKey;
        }

        return "Other";
    }

    /// <summary>
    /// Resolves a sidebar filter key (including "All").
    /// </summary>
    public static string NormalizeFilterKey(string? rawCategory)
    {
        if (string.IsNullOrWhiteSpace(rawCategory) ||
            string.Equals(rawCategory.Trim(), "All", StringComparison.OrdinalIgnoreCase))
        {
            return "All";
        }

        return NormalizeAssignableKey(rawCategory);
    }

    /// <summary>
    /// Gets the definition for an assignable category key, falling back to "Other".
    /// </summary>
    public static CategoryDefinition GetDefinition(string? key)
    {
        if (!string.IsNullOrWhiteSpace(key) && ByKey.TryGetValue(key.Trim(), out var exact))
        {
            return exact;
        }

        string normalized = NormalizeAssignableKey(key);
        return ByKey[normalized];
    }

    /// <summary>
    /// Checks whether a folder name is a profile root (Shared / Basic / Advanced).
    /// </summary>
    public static bool IsProfileSegment(string? segment) =>
        !string.IsNullOrWhiteSpace(segment) && ProfileFolderSegments.Contains(segment.Trim());

    /// <summary>
    /// Infers the profile bucket (Shared, Basic, Advanced) from a path inside Programs/.
    /// Legacy v1 paths without a profile folder default to Shared so items stay visible in both profiles.
    /// </summary>
    public static string DetectProfileFromPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return ProfileKeys.Shared;
        }

        string[] segments = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (string.Equals(segments[i], "Programs", StringComparison.OrdinalIgnoreCase) &&
                i + 1 < segments.Length)
            {
                string next = segments[i + 1];
                if (string.Equals(next, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase))
                {
                    return ProfileKeys.Basic;
                }

                if (string.Equals(next, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase))
                {
                    return ProfileKeys.Advanced;
                }

                if (string.Equals(next, ProfileKeys.Shared, StringComparison.OrdinalIgnoreCase))
                {
                    return ProfileKeys.Shared;
                }

                return ProfileKeys.Shared;
            }
        }

        return ProfileKeys.Shared;
    }

    /// <summary>
    /// Converts a profile bucket key into an explicit list of assigned profile names.
    /// </summary>
    public static List<string> ProfileBucketToList(string bucket)
    {
        if (string.Equals(bucket, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase))
        {
            return [ProfileKeys.Basic];
        }

        if (string.Equals(bucket, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase))
        {
            return [ProfileKeys.Advanced];
        }

        return [ProfileKeys.Basic, ProfileKeys.Advanced];
    }

    /// <summary>
    /// Attempts to infer a category from a relative or full path inside the Programs folder.
    /// Supports both v2 (Programs/{Shared|Basic|Advanced}/{Category}/...) and legacy v1 (Programs/{Category}/...).
    /// Profile folder names (Shared, Basic, Advanced) are NEVER returned as categories.
    /// </summary>
    public static string DetectFromPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "Other";
        }

        string normalized = path.Replace('\\', '/');
        string[] segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);

        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (string.Equals(segments[i], "Programs", StringComparison.OrdinalIgnoreCase))
            {
                int catIndex = i + 1;
                if (catIndex < segments.Length && ProfileFolderSegments.Contains(segments[catIndex]))
                {
                    catIndex++;
                }

                if (catIndex < segments.Length)
                {
                    string candidate = segments[catIndex];
                    if (ByKey.TryGetValue(candidate, out var def) && def.IsAssignable)
                    {
                        return def.Key;
                    }

                    if (Aliases.TryGetValue(candidate, out var aliasKey))
                    {
                        return aliasKey;
                    }
                }
            }
        }

        // Fallback search across directory segments only (skip last segment if it's a file name).
        int maxDirSegment = segments.Length > 1 ? segments.Length - 1 : segments.Length;
        for (int i = 0; i < maxDirSegment; i++)
        {
            string segment = segments[i];
            if (ProfileFolderSegments.Contains(segment))
            {
                continue;
            }

            if (ByKey.TryGetValue(segment, out var def) && def.IsAssignable)
            {
                return def.Key;
            }
        }

        return "Other";
    }

    /// <summary>
    /// Infers a ProgramType from subfolder naming (Installer / Portable / Package) or file extension/name.
    /// </summary>
    public static ProgramType DetectProgramTypeFromPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return ProgramType.Portable;
        }

        string normalized = path.Replace('\\', '/');
        string[] segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);

        // Explicit v2 storage subfolder wins.
        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (string.Equals(segments[i], "Installer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(segments[i], "Installers", StringComparison.OrdinalIgnoreCase))
            {
                return ProgramType.Installer;
            }

            if (string.Equals(segments[i], "Package", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(segments[i], "Packages", StringComparison.OrdinalIgnoreCase))
            {
                return ProgramType.Package;
            }

            if (string.Equals(segments[i], "Portable", StringComparison.OrdinalIgnoreCase))
            {
                return ProgramType.Portable;
            }
        }

        // Check extension & file name hint.
        string fileName = segments.Length > 0 ? segments[^1] : string.Empty;
        string lower = fileName.ToLowerInvariant();
        if (lower.EndsWith(".msi", StringComparison.Ordinal) ||
            lower.EndsWith(".msix", StringComparison.Ordinal) ||
            lower.Contains("setup", StringComparison.Ordinal) ||
            lower.Contains("installer", StringComparison.Ordinal) ||
            lower.Contains("install_", StringComparison.Ordinal))
        {
            return ProgramType.Installer;
        }

        return ProgramType.Portable;
    }
}

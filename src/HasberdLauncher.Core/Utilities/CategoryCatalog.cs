using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Utilities;

/// <summary>
/// Single source of truth for all HASBERD TOOLKIT program categories.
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
        ["diagnostic"] = "Diagnostics",
        ["hardware"] = "Diagnostics",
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
        ["misc"] = "Other",
        ["утилиты"] = "Utilities"
    };

    /// <summary>
    /// Resolves any stored category key or alias to a canonical assignable category key (never "All").
    /// </summary>
    public static string NormalizeAssignableKey(string? rawCategory)
    {
        if (string.IsNullOrWhiteSpace(rawCategory))
        {
            return "Other";
        }

        string trimmed = rawCategory.Trim();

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
    /// Attempts to infer a category from a relative or full path inside the Programs folder.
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
            if (string.Equals(segments[i], "Programs", StringComparison.OrdinalIgnoreCase) &&
                i + 1 < segments.Length)
            {
                string candidate = segments[i + 1];
                if (ByKey.TryGetValue(candidate, out var def) && def.IsAssignable)
                {
                    return def.Key;
                }
            }
        }

        foreach (string segment in segments)
        {
            if (ByKey.TryGetValue(segment, out var def) && def.IsAssignable)
            {
                return def.Key;
            }
        }

        return "Other";
    }
}

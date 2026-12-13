using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Utilities;

/// <summary>
/// Single source of truth for all Luma-ToolKit program categories
/// and path-based inference for the flat layout (Programs/{Category}/...) with backward compat for
/// legacy profile-segment layouts (Programs/{Shared,Basic,Advanced}/{Category}/...) and v1 trees.
/// </summary>
public static class CategoryCatalog
{
    public static readonly IReadOnlyList<CategoryDefinition> AllSidebarCategories =
    [
        new(AppCategory.All,         "All",         "Все программы",      string.Empty,          "#8B5CF6", "#267C3AED", "IconCategoryAll",         false),

        new(AppCategory.Browsers,    "Browsers",    "Браузеры",           "Browsers",            "#38BDF8", "#2438BDF8", "IconCategoryBrowsers",    true),
        new(AppCategory.Network,     "Network",     "Сеть",               "Network",             "#2DD4BF", "#242DD4BF", "IconCategoryNetwork",     true),
        new(AppCategory.Communication,"Communication","Связь",             "Communication",       "#34D399", "#2434D399", "IconCategoryNetwork",     true),
        new(AppCategory.RemoteAccess,"RemoteAccess","Удалённый доступ",   "RemoteAccess",        "#22C55E", "#2422C55E", "IconCategoryNetwork",     true),
        new(AppCategory.FileTransfer,"FileTransfer","Передача файлов",    "FileTransfer",        "#14B8A6", "#2414B8A6", "IconCategoryNetwork",     true),
        new(AppCategory.P2P,         "P2P",         "P2P / Торренты",     "P2P",                 "#06B6D4", "#2406B6D4", "IconCategoryNetwork",     true),
        new(AppCategory.NetworkDiagnostics,"NetworkDiagnostics","Сетевая диагностика","NetworkDiagnostics","#67E8F9", "#2467E8F9", "IconCategoryDiagnostics", true),

        new(AppCategory.Utilities,   "Utilities",   "Системные утилиты",  "Utilities",           "#A78BFA", "#24A78BFA", "IconCategoryUtilities",   true),
        new(AppCategory.SystemTools, "SystemTools", "Системные инструменты","SystemTools",       "#8B5CF6", "#248B5CF6", "IconCategoryUtilities",   true),
        new(AppCategory.SoftwareManagement,"SoftwareManagement","Управление ПО","SoftwareManagement", "#C084FC", "#24C084FC", "IconCategoryUtilities",   true),
        new(AppCategory.BootTools,   "BootTools",   "Загрузка / USB",     "BootTools",           "#A3E635", "#24A3E635", "IconCategoryUtilities",   true),
        new(AppCategory.DriverManagement,"DriverManagement","Драйверы / DDU","DriverManagement",    "#F59E0B", "#24F59E0B", "IconCategoryUtilities",   true),
        new(AppCategory.HardwareControl,"HardwareControl","Оборудование","HardwareControl",      "#F97316", "#24F97316", "IconCategoryDiagnostics", true),

        new(AppCategory.Diagnostics, "Diagnostics", "Диагностика",        "Diagnostics",         "#22D3EE", "#2422D3EE", "IconCategoryDiagnostics", true),
        new(AppCategory.Benchmarks,  "Benchmarks",  "Бенчмарки",          "Benchmarks",          "#38BDF8", "#2438BDF8", "IconCategoryDiagnostics", true),
        new(AppCategory.Storage,     "Storage",     "Диски / накопители", "Storage",             "#60A5FA", "#2460A5FA", "IconCategoryDiagnostics", true),
        new(AppCategory.Recovery,    "Recovery",    "Восстановление",     "Recovery",            "#FB7185", "#24FB7185", "IconCategoryUtilities",   true),

        new(AppCategory.Security,    "Security",    "Безопасность",       "Security",            "#F87171", "#24F87171", "IconCategoryUtilities",   true),
        new(AppCategory.PasswordRecovery,"PasswordRecovery","Восстановление паролей","PasswordRecovery","#FB923C", "#24FB923C", "IconCategoryUtilities",   true),

        new(AppCategory.Development, "Development", "Разработка",         "Development",         "#60A5FA", "#2460A5FA", "IconCategoryDevelopment", true),
        new(AppCategory.AndroidTools,"AndroidTools","Android-инструменты","AndroidTools",        "#34D399", "#2434D399", "IconCategoryDevelopment", true),
        new(AppCategory.Virtualization,"Virtualization","Виртуализация",    "Virtualization",      "#818CF8", "#24818CF8", "IconCategoryDevelopment", true),
        new(AppCategory.ScientificSoftware,"ScientificSoftware","Научное ПО","ScientificSoftware", "#A78BFA", "#24A78BFA", "IconCategoryDevelopment", true),

        new(AppCategory.Multimedia,  "Multimedia",  "Мультимедиа",        "Multimedia",          "#F472B6", "#24F472B6", "IconCategoryMultimedia",  true),
        new(AppCategory.AudioProduction,"AudioProduction","Аудио-производство","AudioProduction",   "#E879F9", "#24E879F9", "IconCategoryMultimedia",  true),
        new(AppCategory.Codecs,      "Codecs",      "Кодеки",             "Codecs",              "#FB7185", "#24FB7185", "IconCategoryMultimedia",  true),

        new(AppCategory.Productivity,"Productivity","Офис / продуктивность","Productivity",       "#FBBF24", "#24FBBF24", "IconCategoryOther",       true),
        new(AppCategory.Documents,   "Documents",   "Документы / PDF",    "Documents",           "#FCD34D", "#24FCD34D", "IconCategoryOther",       true),
        new(AppCategory.Archives,    "Archives",    "Архиваторы",         "Archives",            "#C084FC", "#24C084FC", "IconCategoryArchives",    true),
        new(AppCategory.FileManagement,"FileManagement","Файлы / менеджеры","FileManagement",      "#94A3B8", "#2494A3B8", "IconCategoryUtilities",   true),
        new(AppCategory.DiskImages,  "DiskImages",  "Образы дисков",      "DiskImages",          "#A3A3A3", "#24A3A3A3", "IconCategoryUtilities",   true),

        new(AppCategory.Gaming,      "Gaming",      "Игры",               "Gaming",              "#4ADE80", "#244ADE80", "IconCategoryOther",       true),
        new(AppCategory.Emulators,   "Emulators",   "Эмуляторы",          "Emulators",           "#86EFAC", "#2486EFAC", "IconCategoryOther",       true),
        new(AppCategory.Personalization,"Personalization","Персонализация","Personalization",     "#F9A8D4", "#24F9A8D4", "IconCategoryOther",       true),
        new(AppCategory.Automation,  "Automation",  "Автоматизация",      "Automation",          "#FDBA74", "#24FDBA74", "IconCategoryUtilities",   true),
        new(AppCategory.ControllerTools,"ControllerTools","Контроллеры","ControllerTools",      "#93C5FD", "#2493C5FD", "IconCategoryUtilities",   true),
        new(AppCategory.DesignTools, "DesignTools", "Дизайн",             "DesignTools",         "#F0ABFC", "#24F0ABFC", "IconCategoryMultimedia",  true),
        new(AppCategory.AI,          "AI",          "ИИ",                 "AI",                  "#7DD3FC", "#247DD3FC", "IconCategoryDevelopment", true),

        new(AppCategory.Other,       "Other",       "Другое",             "Other",               "#94A3B8", "#2494A3B8", "IconCategoryOther",       true)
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
        AllSidebarCategories
            .GroupBy(c => c.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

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
        ["benchmarks"] = "Benchmarks",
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
        ["office"] = "Productivity",
        ["games"] = "Gaming",
        ["misc"] = "Other",
        ["утилиты"] = "Utilities",
        ["документы"] = "Documents",
        ["безопасность"] = "Security",
        ["восстановление"] = "Recovery",
        ["эмуляторы"] = "Emulators",
        ["виртуализация"] = "Virtualization",
        ["общение"] = "Communication",
        ["драйверы"] = "DriverManagement",
        ["диски"] = "Storage",
        ["storage"] = "Storage",
        ["boot"] = "BootTools",
        ["boottools"] = "BootTools",
        ["password"] = "PasswordRecovery",
        ["passwordrecovery"] = "PasswordRecovery",
        ["remote"] = "RemoteAccess",
        ["remoteaccess"] = "RemoteAccess",
        ["filetransfer"] = "FileTransfer",
        ["filemanagement"] = "FileManagement",
        ["networkdiagnostics"] = "NetworkDiagnostics",
        ["softwaremanagement"] = "SoftwareManagement",
        ["systemtools"] = "SystemTools",
        ["hardwarecontrol"] = "HardwareControl",
        ["controllertools"] = "ControllerTools",
        ["designtools"] = "DesignTools",
        ["scientificsoftware"] = "ScientificSoftware",
        ["audioproduction"] = "AudioProduction",
        ["diskimages"] = "DiskImages",
        ["personalization"] = "Personalization",
        ["androidtools"] = "AndroidTools",
        ["productivity"] = "Productivity"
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
        return ByKey.TryGetValue(normalized, out var def) ? def : ByKey["Other"];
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
    /// Supports flat layout (Programs/{Category}/...) and legacy profile-segment layouts
    /// (Programs/{Shared|Basic|Advanced}/{Category}/...). Profile folder names are never returned as categories.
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
            return ProgramType.Installer;
        }

        string normalized = path.Replace('\\', '/');
        string[] segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);

        for (int i = segments.Length - 1; i >= 0; i--)
        {
            string seg = segments[i];
            if (seg.Equals("Installer", StringComparison.OrdinalIgnoreCase))
            {
                return ProgramType.Installer;
            }

            if (seg.Equals("Portable", StringComparison.OrdinalIgnoreCase))
            {
                return ProgramType.Portable;
            }

            if (seg.Equals("Package", StringComparison.OrdinalIgnoreCase))
            {
                return ProgramType.Package;
            }
        }

        string extension = Path.GetExtension(normalized);
        if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".msi", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".bat", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase))
        {
            string fileName = Path.GetFileNameWithoutExtension(normalized);
            if (fileName.Contains("setup", StringComparison.OrdinalIgnoreCase) ||
                fileName.Contains("install", StringComparison.OrdinalIgnoreCase))
            {
                return ProgramType.Installer;
            }

            if (fileName.Contains("portable", StringComparison.OrdinalIgnoreCase))
            {
                return ProgramType.Portable;
            }

            return ProgramType.Portable;
        }

        return ProgramType.Installer;
    }
}

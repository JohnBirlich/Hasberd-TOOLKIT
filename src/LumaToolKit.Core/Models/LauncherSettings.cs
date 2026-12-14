using System.Text.Json;
using System.Text.Json.Serialization;

namespace LumaToolKit.Core.Models;

/// <summary>
/// Display layout mode for the program catalog.
/// </summary>
public enum CatalogViewMode
{
    Cards = 0,
    List = 1
}

/// <summary>
/// Optional relative folder path overrides (relative to USB container root)
/// so users can customize the USB folder layout via Data/Settings.json.
/// </summary>
public sealed class FolderPathOverrides
{
    [JsonPropertyName("programs")]
    public string Programs { get; set; } = "Programs";

    [JsonPropertyName("drivers")]
    public string Drivers { get; set; } = "Drivers";

    [JsonPropertyName("runtimes")]
    public string Runtimes { get; set; } = "Runtimes";

    [JsonPropertyName("vcRuntimesSubfolder")]
    public string VcRuntimesSubfolder { get; set; } = "Visual-C-Runtimes-All-in-One-Jul-2025";

    [JsonPropertyName("scripts")]
    public string Scripts { get; set; } = "Scripts";

    public void Normalize()
    {
        Programs = CleanRelative(Programs, "Programs");
        Drivers = CleanRelative(Drivers, "Drivers");
        Runtimes = CleanRelative(Runtimes, "Runtimes");
        VcRuntimesSubfolder = CleanRelative(VcRuntimesSubfolder, "Visual-C-Runtimes-All-in-One-Jul-2025");
        Scripts = CleanRelative(Scripts, "Scripts");
    }

    public FolderPathOverrides Clone() => new()
    {
        Programs = Programs,
        Drivers = Drivers,
        Runtimes = Runtimes,
        VcRuntimesSubfolder = VcRuntimesSubfolder,
        Scripts = Scripts
    };

    private static string CleanRelative(string? raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        string cleaned = raw.Trim().Replace('\\', '/').Trim('/');
        if (cleaned.Length == 0 || cleaned.Contains(':') || cleaned.Contains("..", StringComparison.Ordinal))
        {
            return fallback;
        }

        return cleaned;
    }
}

/// <summary>
/// Independently saved UI and selection state for each user profile (Basic / Advanced).
/// </summary>
public sealed class ProfileUiState
{
    [JsonPropertyName("selectedCategory")]
    public string SelectedCategory { get; set; } = "All";

    [JsonPropertyName("sortAscending")]
    public bool SortAscending { get; set; } = true;

    [JsonPropertyName("viewMode")]
    public string ViewMode { get; set; } = nameof(CatalogViewMode.Cards);

    [JsonPropertyName("selectedBrowserIds")]
    public List<string> SelectedBrowserIds { get; set; } = [];

    [JsonPropertyName("selectedInstallAppIds")]
    public List<string> SelectedInstallAppIds { get; set; } = [];

    [JsonPropertyName("includeVcRuntimesInInstall")]
    public bool IncludeVcRuntimesInInstall { get; set; } = true;

    [JsonPropertyName("preferredSearchBrowserId")]
    public string PreferredSearchBrowserId { get; set; } = "system-default";

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(SelectedCategory))
        {
            SelectedCategory = "All";
        }

        ViewMode = string.Equals(ViewMode, nameof(CatalogViewMode.List), StringComparison.OrdinalIgnoreCase)
            ? nameof(CatalogViewMode.List)
            : nameof(CatalogViewMode.Cards);

        SelectedBrowserIds = SelectedBrowserIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        SelectedInstallAppIds = SelectedInstallAppIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (string.IsNullOrWhiteSpace(PreferredSearchBrowserId))
        {
            PreferredSearchBrowserId = "system-default";
        }
    }

    public ProfileUiState Clone() => new()
    {
        SelectedCategory = SelectedCategory,
        SortAscending = SortAscending,
        ViewMode = ViewMode,
        SelectedBrowserIds = [.. SelectedBrowserIds],
        SelectedInstallAppIds = [.. SelectedInstallAppIds],
        IncludeVcRuntimesInInstall = IncludeVcRuntimesInInstall,
        PreferredSearchBrowserId = PreferredSearchBrowserId
    };
}

/// <summary>
/// Portable UI and launcher settings stored in Data/Settings.json beside Luma-ToolKit.exe.
/// Backward compatible with v1.0.0 settings. Windows Registry and AppData are never used.
/// </summary>
public sealed class LauncherSettings
{
    public const int CurrentSchemaVersion = 2;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    [JsonPropertyName("activeProfile")]
    public string ActiveProfile { get; set; } = ProfileKeys.All;

    [JsonPropertyName("selectedCategory")]
    public string SelectedCategory { get; set; } = "All";

    [JsonPropertyName("sortAscending")]
    public bool SortAscending { get; set; } = true;

    [JsonPropertyName("viewMode")]
    public string ViewMode { get; set; } = nameof(CatalogViewMode.Cards);

    [JsonPropertyName("showMissingApplications")]
    public bool ShowMissingApplications { get; set; } = true;

    [JsonPropertyName("preferSilentInstall")]
    public bool PreferSilentInstall { get; set; }

    [JsonPropertyName("allowAlternativeSources")]
    public bool AllowAlternativeSources { get; set; }

    /// <summary>
    /// Legacy setting retained for Settings.json compatibility. Automatic drive checks are now disabled.
    /// </summary>
    [JsonPropertyName("autoCheckDrivesForPrograms")]
    public bool AutoCheckDrivesForPrograms { get; set; }

    /// <summary>
    /// Legacy setting retained for Settings.json compatibility. Automatic Programs/ hierarchy creation is now disabled.
    /// </summary>
    [JsonPropertyName("autoCreateMissingSubfolders")]
    public bool AutoCreateMissingSubfolders { get; set; }

    /// <summary>
    /// Default toggle for Install Center / Queue: when a selected file is absent on USB,
    /// download it from its verified official source first (skipping to the next app if unreachable).
    /// Explicit user confirmation is always required before starting any queue or batch download.
    /// </summary>
    [JsonPropertyName("downloadMissingFromOfficialSources")]
    public bool DownloadMissingFromOfficialSources { get; set; } = true;

    [JsonPropertyName("minimizeToTrayOnMinimize")]
    public bool MinimizeToTrayOnMinimize { get; set; }

    [JsonPropertyName("minimizeToTrayOnClose")]
    public bool MinimizeToTrayOnClose { get; set; }

    [JsonPropertyName("minimizeToTrayOnLaunch")]
    public bool MinimizeToTrayOnLaunch { get; set; }

    [JsonPropertyName("showTrayNotifications")]
    public bool ShowTrayNotifications { get; set; } = true;

    [JsonPropertyName("confirmBeforeDelete")]
    public bool ConfirmBeforeDelete { get; set; } = true;

    /// <summary>
    /// UI theme name. Supported: LumaDark (default), Midnight, Ocean, Forest, Rose.
    /// </summary>
    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "LumaDark";

    /// <summary>Persisted root folder chosen for the active Programs storage; empty means launcher storage.</summary>
    [JsonPropertyName("selectedStorageRoot")]
    public string SelectedStorageRoot { get; set; } = string.Empty;

    /// <summary>UI language key: ru-RU or en-US.</summary>
    [JsonPropertyName("language")]
    public string Language { get; set; } = "ru-RU";

    [JsonPropertyName("usbRefreshIntervalSeconds")]
    public int UsbRefreshIntervalSeconds { get; set; } = 10;

    [JsonPropertyName("logRetentionDays")]
    public int LogRetentionDays { get; set; } = 14;

    [JsonPropertyName("windowWidth")]
    public double WindowWidth { get; set; } = 1320;

    [JsonPropertyName("windowHeight")]
    public double WindowHeight { get; set; } = 820;

    [JsonPropertyName("windowLeft")]
    public double? WindowLeft { get; set; }

    [JsonPropertyName("windowTop")]
    public double? WindowTop { get; set; }

    [JsonPropertyName("windowMaximized")]
    public bool WindowMaximized { get; set; }

    [JsonPropertyName("folderPaths")]
    public FolderPathOverrides FolderPaths { get; set; } = new();

    [JsonPropertyName("profileStates")]
    public Dictionary<string, ProfileUiState> ProfileStates { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or creates the isolated state record for the given profile key.
    /// </summary>
    public ProfileUiState GetOrCreateProfileState(string profileKey)
    {
        string normalized = ProfileKeys.Normalize(profileKey);
        if (!ProfileStates.TryGetValue(normalized, out var state) || state is null)
        {
            state = new ProfileUiState
            {
                SelectedCategory = SelectedCategory,
                SortAscending = SortAscending,
                ViewMode = ViewMode,
                IncludeVcRuntimesInInstall = string.Equals(normalized, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase)
            };
            ProfileStates[normalized] = state;
        }

        state.Normalize();
        return state;
    }

    /// <summary>Preserves unknown custom JSON properties across settings load/save cycles.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }

    /// <summary>
    /// Ensures all numeric, profile, and path override properties stay within safe operational bounds.
    /// </summary>
    public void Normalize()
    {
        SchemaVersion = CurrentSchemaVersion;
        // Keep legacy JSON keys for backward compatibility, but never run automatic USB scans/structure writes.
        AutoCheckDrivesForPrograms = false;
        AutoCreateMissingSubfolders = false;
        ActiveProfile = ProfileKeys.NormalizeFilter(ActiveProfile);

        if (string.IsNullOrWhiteSpace(SelectedCategory))
        {
            SelectedCategory = "All";
        }

        ViewMode = string.Equals(ViewMode, nameof(CatalogViewMode.List), StringComparison.OrdinalIgnoreCase)
            ? nameof(CatalogViewMode.List)
            : nameof(CatalogViewMode.Cards);

        UsbRefreshIntervalSeconds = Math.Clamp(UsbRefreshIntervalSeconds, 3, 120);
        LogRetentionDays = Math.Clamp(LogRetentionDays, 1, 90);
        WindowWidth = double.IsFinite(WindowWidth) ? Math.Clamp(WindowWidth, 940, 3840) : 1320;
        WindowHeight = double.IsFinite(WindowHeight) ? Math.Clamp(WindowHeight, 620, 2160) : 820;

        if (WindowLeft.HasValue && !double.IsFinite(WindowLeft.Value))
        {
            WindowLeft = null;
        }

        if (WindowTop.HasValue && !double.IsFinite(WindowTop.Value))
        {
            WindowTop = null;
        }

        Theme = NormalizeTheme(Theme);
        Language = string.Equals(Language, "en-US", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(Language, "en", StringComparison.OrdinalIgnoreCase)
            ? "en-US"
            : "ru-RU";
        SelectedStorageRoot = string.IsNullOrWhiteSpace(SelectedStorageRoot)
            ? string.Empty
            : SelectedStorageRoot.Trim().Trim('"');

        FolderPaths ??= new FolderPathOverrides();
        FolderPaths.Normalize();

        var normalizedMap = new Dictionary<string, ProfileUiState>(StringComparer.OrdinalIgnoreCase);
        if (ProfileStates is not null)
        {
            foreach (var kvp in ProfileStates)
            {
                if (kvp.Value is null) continue;
                string key = ProfileKeys.Normalize(kvp.Key);
                kvp.Value.Normalize();
                normalizedMap[key] = kvp.Value;
            }
        }

        if (!normalizedMap.ContainsKey(ProfileKeys.Basic))
        {
            normalizedMap[ProfileKeys.Basic] = new ProfileUiState
            {
                SelectedCategory = SelectedCategory,
                SortAscending = SortAscending,
                ViewMode = ViewMode,
                IncludeVcRuntimesInInstall = true
            };
        }

        if (!normalizedMap.ContainsKey(ProfileKeys.Advanced))
        {
            normalizedMap[ProfileKeys.Advanced] = new ProfileUiState
            {
                SelectedCategory = SelectedCategory,
                SortAscending = SortAscending,
                ViewMode = ViewMode,
                IncludeVcRuntimesInInstall = false
            };
        }

        ProfileStates = normalizedMap;
    }

    /// <summary>
    /// Creates a deep copy of settings for transactional editing inside Settings dialog.
    /// </summary>
    public static string NormalizeTheme(string? theme)
    {
        return theme?.Trim() switch
        {
            "Midnight" => "Midnight",
            "Ocean" => "Ocean",
            "Forest" => "Forest",
            "Rose" => "Rose",
            "MacOS" or "macOS" or "Macos" => "MacOS",
            "MacOSDark" or "macOSDark" => "MacOSDark",
            "MacOSAuto" or "macOSAuto" => "MacOSAuto",
            "Cherry" or "cherry" => "Cherry",
            _ => "LumaDark"
        };
    }

    public LauncherSettings Clone()
    {
        var copy = new LauncherSettings
        {
            SchemaVersion = SchemaVersion,
            ActiveProfile = ActiveProfile,
            SelectedCategory = SelectedCategory,
            SortAscending = SortAscending,
            ViewMode = ViewMode,
            ShowMissingApplications = ShowMissingApplications,
            PreferSilentInstall = PreferSilentInstall,
            AllowAlternativeSources = AllowAlternativeSources,
            AutoCheckDrivesForPrograms = AutoCheckDrivesForPrograms,
            AutoCreateMissingSubfolders = AutoCreateMissingSubfolders,
            DownloadMissingFromOfficialSources = DownloadMissingFromOfficialSources,
            MinimizeToTrayOnMinimize = MinimizeToTrayOnMinimize,
            MinimizeToTrayOnClose = MinimizeToTrayOnClose,
            MinimizeToTrayOnLaunch = MinimizeToTrayOnLaunch,
            ShowTrayNotifications = ShowTrayNotifications,
            ConfirmBeforeDelete = ConfirmBeforeDelete,
            Theme = Theme,
            SelectedStorageRoot = SelectedStorageRoot,
            Language = Language,
            UsbRefreshIntervalSeconds = UsbRefreshIntervalSeconds,
            LogRetentionDays = LogRetentionDays,
            WindowWidth = WindowWidth,
            WindowHeight = WindowHeight,
            WindowLeft = WindowLeft,
            WindowTop = WindowTop,
            WindowMaximized = WindowMaximized,
            FolderPaths = (FolderPaths ?? new FolderPathOverrides()).Clone(),
            ProfileStates = new Dictionary<string, ProfileUiState>(StringComparer.OrdinalIgnoreCase),
            ExtensionData = ExtensionData is not null ? new Dictionary<string, JsonElement>(ExtensionData) : null
        };

        if (ProfileStates is not null)
        {
            foreach (var kvp in ProfileStates)
            {
                if (kvp.Value is not null)
                {
                    copy.ProfileStates[kvp.Key] = kvp.Value.Clone();
                }
            }
        }

        return copy;
    }
}

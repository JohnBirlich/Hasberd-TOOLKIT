using System.Text.Json.Serialization;

namespace HasberdLauncher.Core.Models;

/// <summary>
/// Display layout mode for the program catalog.
/// </summary>
public enum CatalogViewMode
{
    Cards = 0,
    List = 1
}

/// <summary>
/// Portable UI and launcher settings stored in Data/Settings.json beside HASBERD.exe.
/// Windows Registry and AppData are intentionally never used.
/// </summary>
public sealed class LauncherSettings
{
    [JsonPropertyName("selectedCategory")]
    public string SelectedCategory { get; set; } = "All";

    [JsonPropertyName("sortAscending")]
    public bool SortAscending { get; set; } = true;

    [JsonPropertyName("viewMode")]
    public string ViewMode { get; set; } = nameof(CatalogViewMode.Cards);

    [JsonPropertyName("showMissingApplications")]
    public bool ShowMissingApplications { get; set; } = true;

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

    [JsonPropertyName("usbRefreshIntervalSeconds")]
    public int UsbRefreshIntervalSeconds { get; set; } = 10;

    [JsonPropertyName("logRetentionDays")]
    public int LogRetentionDays { get; set; } = 14;

    [JsonPropertyName("windowWidth")]
    public double WindowWidth { get; set; } = 1240;

    [JsonPropertyName("windowHeight")]
    public double WindowHeight { get; set; } = 780;

    [JsonPropertyName("windowLeft")]
    public double? WindowLeft { get; set; }

    [JsonPropertyName("windowTop")]
    public double? WindowTop { get; set; }

    [JsonPropertyName("windowMaximized")]
    public bool WindowMaximized { get; set; }

    /// <summary>
    /// Ensures all numeric and enum-like properties stay within safe operational bounds.
    /// </summary>
    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(SelectedCategory))
        {
            SelectedCategory = "All";
        }

        if (!string.Equals(ViewMode, nameof(CatalogViewMode.Cards), StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(ViewMode, nameof(CatalogViewMode.List), StringComparison.OrdinalIgnoreCase))
        {
            ViewMode = nameof(CatalogViewMode.Cards);
        }
        else
        {
            ViewMode = string.Equals(ViewMode, nameof(CatalogViewMode.List), StringComparison.OrdinalIgnoreCase)
                ? nameof(CatalogViewMode.List)
                : nameof(CatalogViewMode.Cards);
        }

        UsbRefreshIntervalSeconds = Math.Clamp(UsbRefreshIntervalSeconds, 3, 120);
        LogRetentionDays = Math.Clamp(LogRetentionDays, 1, 90);
        WindowWidth = double.IsFinite(WindowWidth) ? Math.Clamp(WindowWidth, 940, 3840) : 1240;
        WindowHeight = double.IsFinite(WindowHeight) ? Math.Clamp(WindowHeight, 620, 2160) : 780;

        if (WindowLeft.HasValue && !double.IsFinite(WindowLeft.Value))
        {
            WindowLeft = null;
        }

        if (WindowTop.HasValue && !double.IsFinite(WindowTop.Value))
        {
            WindowTop = null;
        }
    }

    /// <summary>
    /// Creates a copy of settings for transactional editing inside Settings dialog.
    /// </summary>
    public LauncherSettings Clone() => new()
    {
        SelectedCategory = SelectedCategory,
        SortAscending = SortAscending,
        ViewMode = ViewMode,
        ShowMissingApplications = ShowMissingApplications,
        MinimizeToTrayOnMinimize = MinimizeToTrayOnMinimize,
        MinimizeToTrayOnClose = MinimizeToTrayOnClose,
        MinimizeToTrayOnLaunch = MinimizeToTrayOnLaunch,
        ShowTrayNotifications = ShowTrayNotifications,
        ConfirmBeforeDelete = ConfirmBeforeDelete,
        UsbRefreshIntervalSeconds = UsbRefreshIntervalSeconds,
        LogRetentionDays = LogRetentionDays,
        WindowWidth = WindowWidth,
        WindowHeight = WindowHeight,
        WindowLeft = WindowLeft,
        WindowTop = WindowTop,
        WindowMaximized = WindowMaximized
    };
}

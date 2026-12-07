namespace HasberdLauncher.Core.Models;

/// <summary>
/// Represents a web search engine (explicitly separated from browser entries).
/// </summary>
public sealed record SearchEngineEntry(
    string Id,
    string Name,
    string Url,
    string Description,
    string AccentHex,
    string BadgeBgHex);

/// <summary>
/// Canonical built-in search engines rendered inside the Browsers section.
/// </summary>
public static class SearchEngineCatalog
{
    public static readonly IReadOnlyList<SearchEngineEntry> DefaultEngines =
    [
        new(
            "google",
            "Google",
            "https://www.google.com/",
            "Поисковая система Google (открывается в выбранном браузере)",
            "#60A5FA",
            "#243B82F6"),
        new(
            "bing",
            "Bing",
            "https://www.bing.com/",
            "Поисковая система Microsoft Bing (открывается в выбранном браузере)",
            "#22D3EE",
            "#2406B6D4")
    ];
}

/// <summary>
/// Target browser option for opening search engines.
/// </summary>
public sealed record BrowserLaunchTarget(
    string Id,
    string DisplayName,
    string? ExecutablePath,
    bool IsSystemDefault);

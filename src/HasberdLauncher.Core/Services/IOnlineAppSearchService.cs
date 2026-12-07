using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Live online lookup service querying ONLY trusted official APIs:
/// - GitHub Releases API (api.github.com/repos/{owner}/{repo}/releases/latest)
/// - Microsoft official winget-pkgs manifest repository (api.github.com/repos/microsoft/winget-pkgs/...)
/// - GitHub public repositories search for discovering user-requested Windows apps
/// - Verified direct vendor download URLs from sources.json
/// Never scrapes untrusted mirrors, never bypasses protections, and never auto-downloads or auto-executes files.
/// </summary>
public interface IOnlineAppSearchService : IDisposable
{
    /// <summary>
    /// Resolves live verified download candidates for a catalog entry using its directDownloadUrl,
    /// githubRepo (GitHub Releases API), and/or wingetId (Microsoft winget-pkgs manifest).
    /// </summary>
    Task<OnlineResolveResult> ResolveAppOnlineAsync(
        AppEntry app,
        SourceEntry? source,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Searches for applications matching <paramref name="query"/> across local sources.json,
    /// direct Microsoft winget-pkgs identifier (when formatted as Publisher.Package),
    /// and live GitHub repository search.
    /// </summary>
    Task<IReadOnlyList<OnlineSearchResultItem>> SearchOnlineAsync(
        string query,
        IReadOnlyList<SourceEntry> localSources,
        IReadOnlyList<AppEntry> localApps,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves latest Windows release assets (.exe / .msi / .zip) for a GitHub "owner/repo".
    /// </summary>
    Task<IReadOnlyList<OnlineDownloadCandidate>> ResolveGitHubReleaseAsync(
        string ownerRepo,
        bool preferPortable,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves the latest official Microsoft winget-pkgs installer URL and SHA-256 hash for a PackageIdentifier.
    /// </summary>
    Task<IReadOnlyList<OnlineDownloadCandidate>> ResolveWingetPackageAsync(
        string wingetId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Builds a safe URL-encoded browser search URL for manually finding an application's official download page.
    /// </summary>
    string BuildWebSearchUrl(string query, string engineKey = "google");
}

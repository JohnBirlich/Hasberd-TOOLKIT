using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.Core.Models;

/// <summary>
/// A verified downloadable file discovered online (via official direct URL, GitHub Releases API,
/// or Microsoft winget-pkgs manifest). Never downloaded or executed without explicit user confirmation.
/// </summary>
public sealed record OnlineDownloadCandidate(
    string DisplayName,
    string OriginLabel,
    string Version,
    string Architecture,
    string FileName,
    string DownloadUrl,
    string Host,
    string? Sha256,
    long? SizeBytes,
    bool IsPortable,
    bool IsArchive,
    string InstallerType,
    string ReleasePageUrl,
    string Notes)
{
    public string FormattedSize => SizeBytes.HasValue && SizeBytes.Value > 0
        ? ByteSizeFormatter.Format(SizeBytes.Value)
        : "размер уточнится по HEAD";

    public string FormatBadge => IsPortable
        ? (IsArchive ? "Portable (ZIP)" : "Portable")
        : (IsArchive ? "Archive (ZIP)" : "Installer");
}

/// <summary>
/// Result of resolving official online downloads for a specific application in apps.json / sources.json.
/// </summary>
public sealed record OnlineResolveResult(
    bool Success,
    string AppId,
    string AppName,
    bool? HasPortableVersion,
    string DistributionNote,
    string OfficialWebsite,
    IReadOnlyList<OnlineDownloadCandidate> Candidates,
    IReadOnlyList<string> DiagnosticMessages,
    string Summary);

/// <summary>
/// Single unified search result item shown in the Online Search panel on SourcesPage.
/// Can come from local sources.json, Microsoft winget-pkgs, or GitHub Releases search.
/// </summary>
public sealed record OnlineSearchResultItem(
    string Title,
    string Publisher,
    string Description,
    string SourceKind,
    string Version,
    string License,
    string WebsiteUrl,
    string? DirectDownloadUrl,
    string? GitHubRepo,
    string? WingetId,
    string? Sha256,
    string? SuggestedFileName,
    long? SizeBytes,
    bool? HasPortableVersion,
    string DistributionNote,
    string? ExistingAppId,
    string SuggestedCategory,
    ProgramType SuggestedProgramType)
{
    public bool IsInCatalog => !string.IsNullOrWhiteSpace(ExistingAppId);
    public bool HasDirectUrl => !string.IsNullOrWhiteSpace(DirectDownloadUrl);
    public bool CanResolveRelease => !string.IsNullOrWhiteSpace(GitHubRepo) || !string.IsNullOrWhiteSpace(WingetId) || HasDirectUrl;
    public string FormattedSize => SizeBytes.HasValue && SizeBytes.Value > 0
        ? ByteSizeFormatter.Format(SizeBytes.Value)
        : string.Empty;

    public string FormatBadgeText => HasPortableVersion switch
    {
        true => "Есть Portable",
        false => "Только Installer (нет Portable)",
        null => SuggestedProgramType == ProgramType.Package ? "Package" : "Формат уточнить"
    };

    public string FormatBadgeHex => HasPortableVersion switch
    {
        true => "#22D3EE",
        false => "#FBBF24",
        null => "#94A3B8"
    };

    public string FormatBadgeBgHex => HasPortableVersion switch
    {
        true => "#2206B6D4",
        false => "#26F59E0B",
        null => "#2264748B"
    };

    public string SourceKindHex => SourceKind switch
    {
        "winget-pkgs" => "#34D399",
        "GitHub" => "#A78BFA",
        "Каталог" => "#60A5FA",
        _ => "#94A3B8"
    };
}

/// <summary>
/// Outcome of safely extracting a downloaded ZIP archive with ZipSlip path-traversal protection.
/// </summary>
public sealed record ZipExtractResult(
    bool Success,
    string DestinationFolder,
    int ExtractedFileCount,
    IReadOnlyList<string> DiscoveredExecutables,
    string? ErrorMessage);

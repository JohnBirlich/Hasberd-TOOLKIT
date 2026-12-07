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
/// Strategy when extracting a ZIP entry whose destination file already exists.
/// </summary>
public enum ZipConflictPolicy
{
    Overwrite = 0,
    Skip = 1,
    Rename = 2
}

/// <summary>
/// Outcome of safely extracting a downloaded ZIP archive with ZipSlip path-traversal protection.
/// </summary>
public sealed record ZipExtractResult(
    bool Success,
    string DestinationFolder,
    int ExtractedFileCount,
    IReadOnlyList<string> DiscoveredExecutables,
    string? ErrorMessage,
    int SkippedConflictCount = 0);

/// <summary>
/// Per-item execution state during resilient batch downloading of missing apps from official sources.
/// </summary>
public enum BatchDownloadItemStatus
{
    Pending = 0,
    Resolving = 1,
    Downloading = 2,
    Verifying = 3,
    Extracting = 4,
    Downloaded = 5,
    AlreadyPresent = 6,
    SkippedUserFile = 7,
    ManualWebsiteRequired = 8,
    Failed = 9,
    Cancelled = 10,
    BlockedSecurity = 11
}

/// <summary>
/// Configuration controlling missing-file online fallback downloads.
/// </summary>
public sealed record BatchDownloadOptions(
    bool AutoExtractPortableZips = true,
    bool OverwriteExisting = false,
    int PerServerTimeoutSeconds = 25,
    bool VerifyHashAndSignature = true);

/// <summary>
/// Outcome for one application processed during single or batch online fallback download.
/// </summary>
public sealed record BatchDownloadItemResult(
    string AppId,
    string AppName,
    BatchDownloadItemStatus Status,
    string Message,
    string? SourceUsed,
    string? SavedFilePath,
    string? ResolvedExecutablePath,
    string? Sha256,
    string? OfficialWebsite,
    long BytesDownloaded,
    int ExtractedFilesCount,
    FileVerificationResult? Verification = null,
    string? ExpectedSha256 = null)
{
    public bool IsSuccess => Status is BatchDownloadItemStatus.Downloaded or BatchDownloadItemStatus.AlreadyPresent;
    public bool HasOfficialWebsite => !string.IsNullOrWhiteSpace(OfficialWebsite);

    public string StatusBadgeText => Status switch
    {
        BatchDownloadItemStatus.Downloaded when Verification?.SignatureStatus == SignatureStatus.Unsigned =>
            ExtractedFilesCount > 0 ? $"Загружено + ZIP (без подписи)" : "Загружено (без подписи)",
        BatchDownloadItemStatus.Downloaded => ExtractedFilesCount > 0 ? $"Загружено + ZIP ({ExtractedFilesCount})" : "Загружено",
        BatchDownloadItemStatus.AlreadyPresent => "Уже на диске",
        BatchDownloadItemStatus.SkippedUserFile => "Пользовательский файл",
        BatchDownloadItemStatus.ManualWebsiteRequired => "Вручную с сайта",
        BatchDownloadItemStatus.BlockedSecurity => "Заблокировано (подпись/хеш)",
        BatchDownloadItemStatus.Failed => "Пропущено (ошибка сервера)",
        BatchDownloadItemStatus.Cancelled => "Отменено",
        BatchDownloadItemStatus.Downloading => "Загрузка...",
        BatchDownloadItemStatus.Resolving => "Поиск URL...",
        BatchDownloadItemStatus.Verifying => "Проверка...",
        BatchDownloadItemStatus.Extracting => "Распаковка...",
        _ => "Ожидает"
    };

    public string StatusAccentHex => Status switch
    {
        BatchDownloadItemStatus.Downloaded when Verification?.SignatureStatus == SignatureStatus.Unsigned => "#FBBF24",
        BatchDownloadItemStatus.Downloaded => "#34D399",
        BatchDownloadItemStatus.AlreadyPresent => "#22D3EE",
        BatchDownloadItemStatus.SkippedUserFile => "#94A3B8",
        BatchDownloadItemStatus.ManualWebsiteRequired => "#FBBF24",
        BatchDownloadItemStatus.BlockedSecurity => "#FB7185",
        BatchDownloadItemStatus.Failed => "#F87171",
        BatchDownloadItemStatus.Cancelled => "#F59E0B",
        _ => "#A78BFA"
    };

    public string StatusBgHex => Status switch
    {
        BatchDownloadItemStatus.Downloaded when Verification?.SignatureStatus == SignatureStatus.Unsigned => "#26F59E0B",
        BatchDownloadItemStatus.Downloaded => "#2410B981",
        BatchDownloadItemStatus.AlreadyPresent => "#2206B6D4",
        BatchDownloadItemStatus.SkippedUserFile => "#2264748B",
        BatchDownloadItemStatus.ManualWebsiteRequired => "#26F59E0B",
        BatchDownloadItemStatus.BlockedSecurity => "#30EF4444",
        BatchDownloadItemStatus.Failed => "#26EF4444",
        BatchDownloadItemStatus.Cancelled => "#26F59E0B",
        _ => "#247C3AED"
    };
}

/// <summary>
/// Real-time progress snapshot emitted during sequential batch downloads.
/// </summary>
public sealed record BatchDownloadProgress(
    int CurrentIndex,
    int TotalCount,
    string AppId,
    string AppName,
    string StageText,
    double? FilePercent,
    BatchDownloadItemResult? CompletedItem);

/// <summary>
/// Aggregate summary after running a missing-apps batch download.
/// </summary>
public sealed record BatchDownloadSummary(
    IReadOnlyList<BatchDownloadItemResult> Items,
    int DownloadedCount,
    int AlreadyPresentCount,
    int SkippedUserFileCount,
    int ManualWebsiteCount,
    int FailedCount,
    int CancelledCount,
    bool WasCancelled,
    string SummaryText,
    int BlockedSecurityCount = 0);

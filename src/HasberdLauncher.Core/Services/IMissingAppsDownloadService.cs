using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Resilient online fallback downloader for applications whose files are absent on the USB/storage drive.
/// - Tries official sources in order: GitHub Releases API -> Microsoft winget-pkgs -> directDownloadUrl -> fallbackDownloadUrls.
/// - Rejects HTML error/captcha pages and SHA-256 hash mismatches (deleting corrupted files automatically).
/// - Skips user-supplied files (isUserFile = true, e.g. OfficeProPlus, StarDesk, install_all.bat).
/// - On server timeout, DNS/TLS error, or HTTP error, logs the failure and AUTOMATICALLY continues to the next app.
/// - Never executes downloaded executables automatically.
/// </summary>
public interface IMissingAppsDownloadService
{
    Task<BatchDownloadItemResult> DownloadSingleMissingAsync(
        AppEntry app,
        SourceEntry? source,
        BatchDownloadOptions? options = null,
        IProgress<DownloadProgressInfo>? fileProgress = null,
        CancellationToken cancellationToken = default);

    Task<BatchDownloadSummary> DownloadBatchAsync(
        IReadOnlyList<AppEntry> apps,
        IReadOnlyDictionary<string, SourceEntry> sourcesById,
        BatchDownloadOptions? options = null,
        IProgress<BatchDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

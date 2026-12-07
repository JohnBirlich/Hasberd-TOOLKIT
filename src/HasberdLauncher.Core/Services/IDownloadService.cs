using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Explicit, user-confirmed HTTPS-only downloader that previews source metadata (host, filename, size)
/// before downloading to USB via Data/Cache. Rejects HTTP, HTTPS-to-HTTP downgrades, cyclic redirects,
/// HTML error/captcha pages, and insufficient disk space. Never runs automatically and never executes files.
/// </summary>
public interface IDownloadService
{
    Task<RemoteFileProbeResult> ProbeAsync(string url, CancellationToken cancellationToken = default);

    Task<DownloadResult> DownloadFileAsync(
        string url,
        string destinationFilePath,
        IProgress<DownloadProgressInfo>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Safely extracts a downloaded ZIP archive into destinationFolder with ZipSlip path-traversal protection.
    /// Does not delete the source archive unless explicitly specified and never executes extracted files.
    /// </summary>
    ZipExtractResult ExtractZipSafely(
        string zipFilePath,
        string destinationFolder,
        bool deleteArchiveAfterExtract = false,
        ZipConflictPolicy conflictPolicy = ZipConflictPolicy.Overwrite);
}

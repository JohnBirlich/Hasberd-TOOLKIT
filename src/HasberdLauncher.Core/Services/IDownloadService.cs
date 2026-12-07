using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Explicit, user-confirmed HTTP downloader that previews source metadata (host, filename, size)
/// before downloading to USB via Data/Cache. Never runs automatically and never executes downloaded files.
/// </summary>
public interface IDownloadService
{
    Task<RemoteFileProbeResult> ProbeAsync(string url, CancellationToken cancellationToken = default);

    Task<DownloadResult> DownloadFileAsync(
        string url,
        string destinationFilePath,
        IProgress<DownloadProgressInfo>? progress = null,
        CancellationToken cancellationToken = default);
}

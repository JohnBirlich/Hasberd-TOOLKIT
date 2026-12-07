using System.Net.Http.Headers;
using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Streams user-approved downloads through Data/Cache before placing them into the requested USB folder.
/// Does not bypass download protections, does not scrape mirrors, and never auto-executes files.
/// </summary>
public sealed class DownloadService : IDownloadService, IDisposable
{
    private readonly IPathService _paths;
    private readonly ILoggerService _logger;
    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public DownloadService(IPathService paths, ILoggerService logger, HttpClient? httpClient = null)
    {
        _paths = paths;
        _logger = logger;
        _ownsClient = httpClient is null;
        _http = httpClient ?? CreateDefaultClient();
    }

    public async Task<RemoteFileProbeResult> ProbeAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!TryValidateUrl(url, out Uri? uri, out string? error))
        {
            return new RemoteFileProbeResult(false, url ?? string.Empty, string.Empty, string.Empty, null, null, error);
        }

        try
        {
            using var headRequest = new HttpRequestMessage(HttpMethod.Head, uri);
            using HttpResponseMessage response = await _http.SendAsync(
                headRequest,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                // Some official servers reject HEAD with 405/403 — retry headers-only GET with Range 0-0.
                using var getRequest = new HttpRequestMessage(HttpMethod.Get, uri);
                getRequest.Headers.Range = new RangeHeaderValue(0, 0);
                using HttpResponseMessage getResponse = await _http.SendAsync(
                    getRequest,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken).ConfigureAwait(false);

                if (!getResponse.IsSuccessStatusCode)
                {
                    return new RemoteFileProbeResult(
                        false,
                        uri!.ToString(),
                        uri.Host,
                        ExtractFileName(uri, null),
                        null,
                        null,
                        $"Сервер вернул HTTP {(int)getResponse.StatusCode} ({getResponse.ReasonPhrase}). Откройте официальный сайт в браузере.");
                }

                long? rangeTotal = getResponse.Content.Headers.ContentRange?.Length
                    ?? getResponse.Content.Headers.ContentLength;
                Uri finalGetUri = getResponse.RequestMessage?.RequestUri ?? uri!;

                return new RemoteFileProbeResult(
                    true,
                    finalGetUri.ToString(),
                    finalGetUri.Host,
                    ExtractFileName(finalGetUri, getResponse.Content.Headers.ContentDisposition),
                    rangeTotal,
                    getResponse.Content.Headers.ContentType?.MediaType,
                    null);
            }

            Uri finalUri = response.RequestMessage?.RequestUri ?? uri!;
            return new RemoteFileProbeResult(
                true,
                finalUri.ToString(),
                finalUri.Host,
                ExtractFileName(finalUri, response.Content.Headers.ContentDisposition),
                response.Content.Headers.ContentLength,
                response.Content.Headers.ContentType?.MediaType,
                null);
        }
        catch (OperationCanceledException)
        {
            return new RemoteFileProbeResult(false, uri!.ToString(), uri.Host, string.Empty, null, null, "Проверка источника отменена.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new RemoteFileProbeResult(false, uri!.ToString(), uri.Host, string.Empty, null, null, $"Сетевая ошибка: {ex.Message}");
        }
    }

    public async Task<DownloadResult> DownloadFileAsync(
        string url,
        string destinationFilePath,
        IProgress<DownloadProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateUrl(url, out Uri? uri, out string? error))
        {
            return new DownloadResult(false, false, null, 0, error);
        }

        string tempFile = string.Empty;
        try
        {
            Directory.CreateDirectory(_paths.CacheDirectory);
            string? destDir = Path.GetDirectoryName(destinationFilePath);
            if (!string.IsNullOrWhiteSpace(destDir))
            {
                Directory.CreateDirectory(destDir);
            }

            tempFile = Path.Combine(_paths.CacheDirectory, $"dl-{Guid.NewGuid():N}.part");
            _logger.Info("Download", $"Начата загрузка (подтверждено пользователем): {uri} -> {destinationFilePath}");

            using HttpResponseMessage response = await _http.GetAsync(
                uri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                string msg = $"Сервер вернул HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).";
                _logger.Warn("Download", $"{uri}: {msg}");
                return new DownloadResult(false, false, null, 0, msg);
            }

            long? totalBytes = response.Content.Headers.ContentLength;
            long received = 0;

            await using (Stream remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var localStream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 128, useAsync: true))
            {
                byte[] buffer = new byte[1024 * 64];
                int read;
                while ((read = await remoteStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await localStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    received += read;

                    double? percent = totalBytes.HasValue && totalBytes.Value > 0
                        ? Math.Clamp(received * 100.0 / totalBytes.Value, 0.0, 100.0)
                        : null;
                    progress?.Report(new DownloadProgressInfo(received, totalBytes, percent));
                }

                await localStream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            // Safely back up an existing destination file before replacing.
            if (File.Exists(destinationFilePath))
            {
                string backupName = $"{Path.GetFileName(destinationFilePath)}.bak-{DateTime.Now:yyyyMMdd-HHmmss}";
                string backupPath = Path.Combine(_paths.BackupsDirectory, backupName);
                try
                {
                    Directory.CreateDirectory(_paths.BackupsDirectory);
                    File.Copy(destinationFilePath, backupPath, overwrite: true);
                }
                catch
                {
                    // Ignore backup errors on tight storage; move will still be explicit.
                }
            }

            File.Move(tempFile, destinationFilePath, overwrite: true);
            tempFile = string.Empty;

            _logger.Info("Download", $"Загрузка завершена ({received} байт): {destinationFilePath}");
            return new DownloadResult(true, false, destinationFilePath, received, null);
        }
        catch (OperationCanceledException)
        {
            _logger.Warn("Download", $"Загрузка отменена пользователем: {uri}");
            return new DownloadResult(false, true, null, 0, "Загрузка отменена пользователем.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException)
        {
            _logger.Error("Download", $"Ошибка загрузки {uri}: {ex.Message}", ex);
            return new DownloadResult(false, false, null, 0, ex.Message);
        }
        finally
        {
            if (!string.IsNullOrEmpty(tempFile) && File.Exists(tempFile))
            {
                try { File.Delete(tempFile); } catch { /* ignore cleanup errors */ }
            }
        }
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _http.Dispose();
        }
    }

    private static HttpClient CreateDefaultClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5
        };

        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMinutes(15)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("HASBERD-TOOLKIT/2.0 (Windows NT 10.0; Win64; x64)");
        return client;
    }

    private static bool TryValidateUrl(string? url, out Uri? uri, out string? error)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            uri = null;
            error = "Прямая ссылка для загрузки не задана. Откройте официальный сайт разработчика вручную.";
            return false;
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri) ||
            (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
             !uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)))
        {
            error = "Поддерживаются только корректные ссылки HTTPS/HTTP.";
            return false;
        }

        error = null;
        return true;
    }

    private static string ExtractFileName(Uri uri, ContentDispositionHeaderValue? disposition)
    {
        string? raw = disposition?.FileNameStar ?? disposition?.FileName;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            raw = raw.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(raw))
            {
                return SanitizeFileName(raw);
            }
        }

        string seg = Path.GetFileName(Uri.UnescapeDataString(uri.AbsolutePath));
        return string.IsNullOrWhiteSpace(seg) ? "installer.exe" : SanitizeFileName(seg);
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(name.Where(c => !invalid.Contains(c)).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "installer.exe" : cleaned;
    }
}

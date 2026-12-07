using System.IO.Compression;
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

            string mediaType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            string destExt = Path.GetExtension(destinationFilePath);
            bool expectsBinary = destExt.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                                 destExt.Equals(".msi", StringComparison.OrdinalIgnoreCase) ||
                                 destExt.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                                 destExt.Equals(".7z", StringComparison.OrdinalIgnoreCase) ||
                                 destExt.Equals(".cab", StringComparison.OrdinalIgnoreCase);
            if (expectsBinary &&
                (mediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase) ||
                 mediaType.Equals("application/xhtml+xml", StringComparison.OrdinalIgnoreCase)))
            {
                string msg = $"Сервер вернул HTML-страницу ({mediaType}) вместо файла {destExt} — требуется ручная загрузка с официального сайта.";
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
                bool inspectedHeader = false;
                while ((read = await remoteStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    if (!inspectedHeader && expectsBinary)
                    {
                        inspectedHeader = true;
                        if (LooksLikeHtmlPayload(buffer.AsSpan(0, read)))
                        {
                            string msg = $"Ответ сервера начинается с HTML вместо бинарного файла {destExt} (защита/страница загрузки).";
                            _logger.Warn("Download", $"{uri}: {msg}");
                            return new DownloadResult(false, false, null, 0, msg);
                        }
                    }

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

            try
            {
                File.Move(tempFile, destinationFilePath, overwrite: true);
            }
            catch (IOException)
            {
                // Cross-volume fallback (e.g. G:\PortableLauncher\Data\Cache -> C:\Programs\...)
                File.Copy(tempFile, destinationFilePath, overwrite: true);
                try { File.Delete(tempFile); } catch { /* cleaned up in finally */ }
            }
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

    public ZipExtractResult ExtractZipSafely(
        string zipFilePath,
        string destinationFolder,
        bool deleteArchiveAfterExtract = false)
    {
        if (string.IsNullOrWhiteSpace(zipFilePath) || !File.Exists(zipFilePath))
        {
            return new ZipExtractResult(false, destinationFolder, 0, [], "ZIP-архив не найден.");
        }

        try
        {
            string fullDest = Path.GetFullPath(destinationFolder);
            Directory.CreateDirectory(fullDest);
            string destPrefix = fullDest.EndsWith(Path.DirectorySeparatorChar)
                ? fullDest
                : fullDest + Path.DirectorySeparatorChar;
            StringComparison cmp = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            var extractedExes = new List<string>();
            int count = 0;

            using (ZipArchive archive = ZipFile.OpenRead(zipFilePath))
            {
                // Detect whether all entries share a single top-level wrapper folder (common in portable zips)
                string? commonRoot = DetectSingleWrapperFolder(archive);

                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.FullName))
                    {
                        continue;
                    }

                    string relName = entry.FullName.Replace('\\', '/');
                    if (commonRoot is not null && relName.StartsWith(commonRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        relName = relName[commonRoot.Length..];
                    }

                    if (string.IsNullOrWhiteSpace(relName))
                    {
                        continue;
                    }

                    // Strict ZipSlip path-traversal guard
                    string targetPath = Path.GetFullPath(Path.Combine(fullDest, relName.Replace('/', Path.DirectorySeparatorChar)));
                    if (!targetPath.StartsWith(destPrefix, cmp) &&
                        !string.Equals(targetPath, fullDest, cmp))
                    {
                        throw new IOException($"Обнаружен небезопасный путь в архиве (ZipSlip): {entry.FullName}");
                    }

                    if (relName.EndsWith('/'))
                    {
                        Directory.CreateDirectory(targetPath);
                        continue;
                    }

                    string? parentDir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrWhiteSpace(parentDir))
                    {
                        Directory.CreateDirectory(parentDir);
                    }

                    entry.ExtractToFile(targetPath, overwrite: true);
                    count++;

                    if (targetPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                        targetPath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                    {
                        extractedExes.Add(targetPath);
                    }
                }
            }

            if (deleteArchiveAfterExtract)
            {
                try { File.Delete(zipFilePath); } catch { /* ignore */ }
            }

            _logger.Info("Download", $"Распакован ZIP ({count} файлов) -> {fullDest}");
            return new ZipExtractResult(true, fullDest, count, extractedExes, null);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _logger.Error("Download", $"Ошибка распаковки ZIP {zipFilePath}: {ex.Message}", ex);
            return new ZipExtractResult(false, destinationFolder, 0, [], ex.Message);
        }
    }

    private static string? DetectSingleWrapperFolder(ZipArchive archive)
    {
        string? top = null;
        foreach (ZipArchiveEntry e in archive.Entries)
        {
            if (string.IsNullOrWhiteSpace(e.FullName)) continue;
            string norm = e.FullName.Replace('\\', '/').TrimStart('/');
            int slash = norm.IndexOf('/');
            if (slash <= 0)
            {
                return null; // File lives directly in archive root
            }

            string candidate = norm[..(slash + 1)];
            if (candidate is "../" or "./")
            {
                return null; // Never strip path-traversal or dot segments
            }
            if (top is null)
            {
                top = candidate;
            }
            else if (!string.Equals(top, candidate, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return top;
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
        client.DefaultRequestHeaders.UserAgent.ParseAdd("HASBERD-TOOLKIT/2.2 (Windows NT 10.0; Win64; x64)");
        return client;
    }

    private static bool LooksLikeHtmlPayload(ReadOnlySpan<byte> head)
    {
        int i = 0;
        // Skip optional UTF-8 BOM
        if (head.Length >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF)
        {
            i = 3;
        }
        while (i < head.Length && (head[i] == (byte)' ' || head[i] == (byte)'\t' || head[i] == (byte)'\r' || head[i] == (byte)'\n'))
        {
            i++;
        }
        if (i >= head.Length || head[i] != (byte)'<')
        {
            return false;
        }

        int len = Math.Min(32, head.Length - i);
        string prefix = System.Text.Encoding.ASCII.GetString(head.Slice(i, len)).ToLowerInvariant();
        return prefix.StartsWith("<!doctype html", StringComparison.Ordinal) ||
               prefix.StartsWith("<html", StringComparison.Ordinal) ||
               prefix.StartsWith("<head", StringComparison.Ordinal) ||
               prefix.StartsWith("<!--", StringComparison.Ordinal);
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

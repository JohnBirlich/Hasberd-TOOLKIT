using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Streams user-approved HTTPS-only downloads through Data/Cache before placing them into the requested USB folder.
/// Security guarantees:
/// - Rejects non-HTTPS URLs (including plain HTTP, FTP, file://, javascript:, embedded credentials).
/// - Validates EVERY redirect hop manually (blocks HTTPS -> HTTP downgrade, invalid schemes, cycles, excess hops).
/// - Re-validates final RequestUri even when a custom HttpClient with auto-redirect is injected.
/// - Rejects HTML error/captcha pages saved as binary targets (.exe, .msi, .zip, .7z, .cab).
/// - Checks available free disk space when Content-Length is provided (without ever deleting existing user files).
/// - Never runs automatically and never executes downloaded files.
/// </summary>
public sealed class DownloadService : IDownloadService, IDisposable
{
    public const int MaxRedirects = 8;
    public const long FreeSpaceSafetyBufferBytes = 16L * 1024 * 1024; // 16 MB safety margin

    private readonly IPathService _paths;
    private readonly ILoggerService _logger;
    private readonly HttpClient _http;
    private readonly bool _ownsClient;
    private readonly Func<string, long?> _freeSpaceProvider;

    public DownloadService(
        IPathService paths,
        ILoggerService logger,
        HttpClient? httpClient = null,
        Func<string, long?>? freeSpaceProvider = null)
    {
        _paths = paths;
        _logger = logger;
        _ownsClient = httpClient is null;
        _http = httpClient ?? CreateDefaultClient();
        _freeSpaceProvider = freeSpaceProvider ?? TryGetAvailableFreeSpaceBytes;
    }

    public async Task<RemoteFileProbeResult> ProbeAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!TryValidateUrl(url, out Uri? uri, out string? error) || uri is null)
        {
            return new RemoteFileProbeResult(false, url ?? string.Empty, string.Empty, string.Empty, null, null, error);
        }

        try
        {
            var headAttempt = await SendWithHttpsRedirectsAsync(
                uri,
                target => new HttpRequestMessage(HttpMethod.Head, target),
                cancellationToken).ConfigureAwait(false);

            if (headAttempt.Error is not null || headAttempt.Response is null)
            {
                return new RemoteFileProbeResult(
                    false,
                    headAttempt.FinalUri.ToString(),
                    headAttempt.FinalUri.Host,
                    string.Empty,
                    null,
                    null,
                    headAttempt.Error ?? "Не удалось проверить источник.");
            }

            using HttpResponseMessage response = headAttempt.Response;
            if (!response.IsSuccessStatusCode)
            {
                // Some official servers reject HEAD with 405/403 — retry headers-only GET with Range 0-0.
                var getAttempt = await SendWithHttpsRedirectsAsync(
                    uri,
                    target =>
                    {
                        var req = new HttpRequestMessage(HttpMethod.Get, target);
                        req.Headers.Range = new RangeHeaderValue(0, 0);
                        return req;
                    },
                    cancellationToken).ConfigureAwait(false);

                if (getAttempt.Error is not null || getAttempt.Response is null)
                {
                    return new RemoteFileProbeResult(
                        false,
                        getAttempt.FinalUri.ToString(),
                        getAttempt.FinalUri.Host,
                        string.Empty,
                        null,
                        null,
                        getAttempt.Error ?? "Не удалось проверить источник.");
                }

                using HttpResponseMessage getResponse = getAttempt.Response;
                if (!getResponse.IsSuccessStatusCode)
                {
                    return new RemoteFileProbeResult(
                        false,
                        getAttempt.FinalUri.ToString(),
                        getAttempt.FinalUri.Host,
                        ExtractFileName(getAttempt.FinalUri, null),
                        null,
                        null,
                        $"Сервер вернул HTTP {(int)getResponse.StatusCode} ({getResponse.ReasonPhrase}). Откройте официальный сайт в браузере.");
                }

                long? rangeTotal = getResponse.Content.Headers.ContentRange?.Length
                    ?? getResponse.Content.Headers.ContentLength;

                return new RemoteFileProbeResult(
                    true,
                    getAttempt.FinalUri.ToString(),
                    getAttempt.FinalUri.Host,
                    ExtractFileName(getAttempt.FinalUri, getResponse.Content.Headers.ContentDisposition),
                    rangeTotal,
                    getResponse.Content.Headers.ContentType?.MediaType,
                    null);
            }

            return new RemoteFileProbeResult(
                true,
                headAttempt.FinalUri.ToString(),
                headAttempt.FinalUri.Host,
                ExtractFileName(headAttempt.FinalUri, response.Content.Headers.ContentDisposition),
                response.Content.Headers.ContentLength,
                response.Content.Headers.ContentType?.MediaType,
                null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new RemoteFileProbeResult(false, uri.ToString(), uri.Host, string.Empty, null, null, "Проверка источника отменена.");
        }
        catch (TaskCanceledException)
        {
            return new RemoteFileProbeResult(false, uri.ToString(), uri.Host, string.Empty, null, null, "Превышено время ожидания ответа сервера (таймаут).");
        }
        catch (HttpRequestException ex)
        {
            return new RemoteFileProbeResult(false, uri.ToString(), uri.Host, string.Empty, null, null, $"Сетевая ошибка: {ex.Message}");
        }
    }

    public async Task<DownloadResult> DownloadFileAsync(
        string url,
        string destinationFilePath,
        IProgress<DownloadProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateUrl(url, out Uri? uri, out string? error) || uri is null)
        {
            _logger.Warn("Download", $"Отклонён небезопасный URL ({url}): {error}");
            return new DownloadResult(false, false, null, 0, error);
        }

        if (string.IsNullOrWhiteSpace(destinationFilePath))
        {
            return new DownloadResult(false, false, null, 0, "Не указан путь сохранения файла.");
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
            _logger.Info("Download", $"Начата HTTPS-загрузка (подтверждено пользователем): {uri} -> {destinationFilePath}");

            var attempt = await SendWithHttpsRedirectsAsync(
                uri,
                target => new HttpRequestMessage(HttpMethod.Get, target),
                cancellationToken).ConfigureAwait(false);

            if (attempt.Error is not null || attempt.Response is null)
            {
                string errMsg = attempt.Error ?? "Не удалось выполнить HTTPS-запрос.";
                _logger.Warn("Download", $"{uri}: {errMsg}");
                return new DownloadResult(false, false, null, 0, errMsg);
            }

            using HttpResponseMessage response = attempt.Response;

            if (!response.IsSuccessStatusCode)
            {
                string msg = $"Сервер вернул HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).";
                _logger.Warn("Download", $"{attempt.FinalUri}: {msg}");
                return new DownloadResult(false, false, null, 0, msg);
            }

            // Final defence-in-depth URL check before saving any bytes
            if (!TryValidateUrl(attempt.FinalUri.AbsoluteUri, out _, out string? finalUrlErr))
            {
                string msg = $"Заблокирован небезопасный конечный URL ({attempt.FinalUri}): {finalUrlErr}";
                _logger.Warn("Download", msg);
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
                _logger.Warn("Download", $"{attempt.FinalUri}: {msg}");
                return new DownloadResult(false, false, null, 0, msg);
            }

            long? totalBytes = response.Content.Headers.ContentLength;
            if (totalBytes.HasValue && totalBytes.Value > 0)
            {
                string? spaceErr = CheckSufficientFreeSpace(totalBytes.Value, _paths.CacheDirectory, destDir ?? _paths.BaseDirectory);
                if (spaceErr is not null)
                {
                    _logger.Warn("Download", $"{attempt.FinalUri}: {spaceErr}");
                    return new DownloadResult(false, false, null, 0, spaceErr);
                }
            }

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
                            _logger.Warn("Download", $"{attempt.FinalUri}: {msg}");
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
                    // Ignore backup errors on tight storage; existing files are never auto-deleted to free space.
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

            _logger.Info("Download", $"HTTPS-загрузка завершена ({received} байт, хост {attempt.FinalUri.Host}): {destinationFilePath}");
            return new DownloadResult(true, false, destinationFilePath, received, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.Warn("Download", $"Загрузка отменена пользователем: {uri}");
            return new DownloadResult(false, true, null, 0, "Загрузка отменена пользователем.");
        }
        catch (TaskCanceledException)
        {
            _logger.Warn("Download", $"Таймаут загрузки: {uri}");
            return new DownloadResult(false, false, null, 0, "Превышено время ожидания ответа сервера (таймаут).");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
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
        bool deleteArchiveAfterExtract = false,
        ZipConflictPolicy conflictPolicy = ZipConflictPolicy.Overwrite)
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
            int skippedConflicts = 0;

            using (ZipArchive archive = ZipFile.OpenRead(zipFilePath))
            {
                // Detect whether all entries share a single top-level wrapper folder (common in portable zips)
                string? commonRoot = DetectSingleWrapperFolder(archive);

                const int maxEntries = 50_000;
                const long maxExpandedBytes = 32L * 1024 * 1024 * 1024;
                if (archive.Entries.Count > maxEntries)
                    throw new InvalidDataException("Слишком много файлов в ZIP-архиве.");
                long remainingExpandedBytes = maxExpandedBytes;
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (entry.Length < 0 || entry.Length > remainingExpandedBytes)
                        throw new InvalidDataException("Превышен допустимый размер распакованного ZIP (32 ГиБ).");
                    remainingExpandedBytes -= entry.Length;
                }

                // First pass: validate EVERY entry path before writing any file to disk
                var validated = new List<(ZipArchiveEntry Entry, string RelName, string TargetPath, bool IsDirectory)>();
                var seenFiles = new HashSet<string>(OperatingSystem.IsWindows()
                    ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.FullName))
                    {
                        continue;
                    }

                    string rawNorm = entry.FullName.Replace('\\', '/');
                    if (rawNorm.StartsWith('/') || HasWindowsDrivePrefix(rawNorm))
                    {
                        throw new IOException($"Обнаружен абсолютный путь в архиве (ZipSlip): {entry.FullName}");
                    }

                    string relName = rawNorm;
                    if (commonRoot is not null && relName.StartsWith(commonRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        relName = relName[commonRoot.Length..];
                    }

                    if (string.IsNullOrWhiteSpace(relName))
                    {
                        continue;
                    }

                    string[] segments = relName.Split('/', StringSplitOptions.RemoveEmptyEntries);
                    if (segments.Any(seg => seg is ".." || seg.Contains('\0') || HasWindowsDrivePrefix(seg)))
                    {
                        throw new IOException($"Обнаружен небезопасный путь в архиве (ZipSlip): {entry.FullName}");
                    }

                    string targetPath = Path.GetFullPath(Path.Combine(fullDest, relName.Replace('/', Path.DirectorySeparatorChar)));
                    if (!targetPath.StartsWith(destPrefix, cmp) &&
                        !string.Equals(targetPath, fullDest, cmp))
                    {
                        throw new IOException($"Обнаружен выход за пределы целевой папки (ZipSlip): {entry.FullName}");
                    }

                    bool isDirectory = relName.EndsWith('/');
                    if (!isDirectory && !seenFiles.Add(targetPath))
                        throw new InvalidDataException($"В ZIP повторяется путь к файлу: {entry.FullName}");

                    validated.Add((entry, relName, targetPath, isDirectory));
                }

                // Second pass: extract validated entries obeying conflict policy
                foreach (var (entry, _, rawTargetPath, isDirectory) in validated)
                {
                    if (isDirectory)
                    {
                        Directory.CreateDirectory(rawTargetPath);
                        continue;
                    }

                    string? parentDir = Path.GetDirectoryName(rawTargetPath);
                    if (!string.IsNullOrWhiteSpace(parentDir))
                    {
                        Directory.CreateDirectory(parentDir);
                    }

                    string targetPath = rawTargetPath;
                    if (File.Exists(targetPath))
                    {
                        switch (conflictPolicy)
                        {
                            case ZipConflictPolicy.Skip:
                                skippedConflicts++;
                                continue;
                            case ZipConflictPolicy.Rename:
                                targetPath = AllocateNonConflictingPath(targetPath);
                                break;
                            case ZipConflictPolicy.Overwrite:
                            default:
                                break;
                        }
                    }

                    ExtractCheckedEntry(entry, targetPath, overwrite: conflictPolicy == ZipConflictPolicy.Overwrite);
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

            _logger.Info("Download", $"Распакован ZIP ({count} файлов, пропущено конфликтов: {skippedConflicts}) -> {fullDest}");
            return new ZipExtractResult(true, fullDest, count, extractedExes, null, skippedConflicts);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
        {
            _logger.Error("Download", $"Ошибка распаковки ZIP {zipFilePath}: {ex.Message}", ex);
            return new ZipExtractResult(false, destinationFolder, 0, [], ex.Message);
        }
    }

    private static void ExtractCheckedEntry(ZipArchiveEntry entry, string target, bool overwrite)
    {
        string temporary = Path.Combine(Path.GetDirectoryName(target)!, $".luma-extract-{Guid.NewGuid():N}.part");
        try
        {
            long length = 0;
            uint checksum = uint.MaxValue;
            byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(64 * 1024);
            try
            {
                using Stream source = entry.Open();
                using var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    length += read;
                    if (length > entry.Length)
                        throw new InvalidDataException($"Объём распакованных данных не совпадает с заявленным: {entry.FullName}");

                    for (int i = 0; i < read; i++)
                        checksum = ZipCrcTable[(checksum ^ buffer[i]) & 0xFF] ^ (checksum >> 8);
                    output.Write(buffer, 0, read);
                }
            }
            finally
            {
                System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
            }

            // CRC detects archive corruption; trust still comes from the archive SHA-256
            // reference or the checks applied separately to executable payloads.
            if (length != entry.Length || ~checksum != entry.Crc32)
                throw new InvalidDataException($"Контрольная сумма или размер файла в ZIP не совпадает: {entry.FullName}");

            File.SetLastWriteTime(temporary, entry.LastWriteTime.LocalDateTime);
            File.Move(temporary, target, overwrite);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static readonly uint[] ZipCrcTable = Enumerable.Range(0, 256).Select(value =>
    {
        uint crc = (uint)value;
        for (int bit = 0; bit < 8; bit++)
            crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xEDB88320u);
        return crc;
    }).ToArray();

    /// <summary>
    /// Strict URL validation permitting ONLY absolute HTTPS URLs without embedded credentials.
    /// Rejects HTTP, FTP, file://, javascript:, relative paths, and empty hosts.
    /// </summary>
    public static bool TryValidateUrl(string? url, out Uri? uri, out string? error)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            uri = null;
            error = "Прямая ссылка для загрузки не задана. Откройте официальный сайт разработчика вручную.";
            return false;
        }

        string trimmed = url.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out uri))
        {
            uri = null;
            error = "Некорректный формат URL. Требуется абсолютная ссылка HTTPS.";
            return false;
        }

        if (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
        {
            uri = null;
            error = "Загрузка по незащищённому протоколу HTTP запрещена. Разрешён только HTTPS.";
            return false;
        }

        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            string badScheme = uri.Scheme;
            uri = null;
            error = $"Схема «{badScheme}» запрещена. Поддерживаются только ссылки HTTPS.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(uri.Host))
        {
            uri = null;
            error = "URL не содержит имени хоста.";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            uri = null;
            error = "URL с встроенными учётными данными (user:password@host) запрещены.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Safely reads available free space in bytes for the drive holding <paramref name="path"/>.
    /// Returns null if the volume cannot be queried (e.g. UNC path or unavailable drive).
    /// </summary>
    public static long? TryGetAvailableFreeSpaceBytes(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            string full = Path.GetFullPath(path);
            string? root = Path.GetPathRoot(full);
            if (string.IsNullOrWhiteSpace(root)) return null;

            var drive = new DriveInfo(root);
            return drive.IsReady ? drive.AvailableFreeSpace : null;
        }
        catch
        {
            return null;
        }
    }

    private string? CheckSufficientFreeSpace(long requiredBytes, string cacheDir, string destDir)
    {
        long needed = requiredBytes + FreeSpaceSafetyBufferBytes;

        long? cacheFree = _freeSpaceProvider(cacheDir);
        if (cacheFree.HasValue && cacheFree.Value < needed)
        {
            return $"Недостаточно свободного места на диске кэша ({ByteSizeFormatter.Format(cacheFree.Value)} свободно, требуется {ByteSizeFormatter.Format(needed)}). Существующие файлы не удаляются.";
        }

        string? cacheRoot = Path.GetPathRoot(Path.GetFullPath(cacheDir));
        string? destRoot = Path.GetPathRoot(Path.GetFullPath(destDir));
        if (!string.Equals(cacheRoot, destRoot, StringComparison.OrdinalIgnoreCase))
        {
            long? destFree = _freeSpaceProvider(destDir);
            if (destFree.HasValue && destFree.Value < needed)
            {
                return $"Недостаточно свободного места на целевом накопителе ({ByteSizeFormatter.Format(destFree.Value)} свободно, требуется {ByteSizeFormatter.Format(needed)}). Существующие файлы не удаляются.";
            }
        }

        return null;
    }

    private async Task<(HttpResponseMessage? Response, Uri FinalUri, string? Error)> SendWithHttpsRedirectsAsync(
        Uri initialUri,
        Func<Uri, HttpRequestMessage> requestFactory,
        CancellationToken cancellationToken)
    {
        Uri currentUri = initialUri;
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { currentUri.AbsoluteUri };
        bool forceGet = false;

        for (int hop = 0; hop <= MaxRedirects; hop++)
        {
            using HttpRequestMessage request = forceGet
                ? new HttpRequestMessage(HttpMethod.Get, currentUri)
                : requestFactory(currentUri);

            HttpResponseMessage response = await _http.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            // Re-validate final URI in case an injected HttpClient handler performed automatic redirects
            Uri effectiveUri = response.RequestMessage?.RequestUri ?? currentUri;
            if (!TryValidateUrl(effectiveUri.AbsoluteUri, out _, out string? effectiveErr))
            {
                response.Dispose();
                return (null, effectiveUri, $"Перенаправление на небезопасный адрес заблокировано ({effectiveUri}): {effectiveErr}");
            }

            if (IsRedirectStatusCode(response.StatusCode))
            {
                Uri? location = response.Headers.Location;
                HttpStatusCode status = response.StatusCode;
                response.Dispose();

                if (location is null)
                {
                    return (null, effectiveUri, $"Сервер вернул перенаправление HTTP {(int)status} без заголовка Location.");
                }

                Uri nextUri;
                if (location.IsAbsoluteUri)
                {
                    nextUri = location;
                }
                else if (!Uri.TryCreate(effectiveUri, location, out Uri? combined) || combined is null)
                {
                    return (null, effectiveUri, $"Некорректный адрес перенаправления: {location}");
                }
                else
                {
                    nextUri = combined;
                }

                if (!TryValidateUrl(nextUri.AbsoluteUri, out Uri? validatedNext, out string? nextErr) || validatedNext is null)
                {
                    return (null, nextUri, $"Заблокирован переход HTTPS → небезопасный адрес ({nextUri}): {nextErr}");
                }

                if (!visited.Add(validatedNext.AbsoluteUri))
                {
                    return (null, validatedNext, $"Обнаружено циклическое перенаправление ({validatedNext}).");
                }

                if (hop == MaxRedirects)
                {
                    return (null, validatedNext, $"Превышено максимальное число перенаправлений ({MaxRedirects}).");
                }

                if (status == HttpStatusCode.SeeOther)
                {
                    forceGet = true;
                }

                currentUri = validatedNext;
                continue;
            }

            return (response, effectiveUri, null);
        }

        return (null, currentUri, $"Превышено максимальное число перенаправлений ({MaxRedirects}).");
    }

    private static bool IsRedirectStatusCode(HttpStatusCode code) =>
        code is HttpStatusCode.MovedPermanently        // 301
            or HttpStatusCode.Found                    // 302
            or HttpStatusCode.SeeOther                 // 303
            or HttpStatusCode.TemporaryRedirect        // 307
            or HttpStatusCode.PermanentRedirect;       // 308

    private static bool HasWindowsDrivePrefix(string path) =>
        path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':';

    private static string AllocateNonConflictingPath(string originalPath)
    {
        string dir = Path.GetDirectoryName(originalPath) ?? string.Empty;
        string stem = Path.GetFileNameWithoutExtension(originalPath);
        string ext = Path.GetExtension(originalPath);
        for (int n = 1; n < 10_000; n++)
        {
            string candidate = Path.Combine(dir, $"{stem} ({n}){ext}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }
        return Path.Combine(dir, $"{stem}-{Guid.NewGuid():N}{ext}");
    }

    private static string? DetectSingleWrapperFolder(ZipArchive archive)
    {
        string? top = null;
        foreach (ZipArchiveEntry e in archive.Entries)
        {
            if (string.IsNullOrWhiteSpace(e.FullName)) continue;
            string norm = e.FullName.Replace('\\', '/');
            if (norm.StartsWith('/') || HasWindowsDrivePrefix(norm))
            {
                return null;
            }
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
        // AllowAutoRedirect MUST remain false so every redirect hop is explicitly validated as HTTPS.
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false
        };

        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMinutes(15)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(AppVersionInfo.UserAgent);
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

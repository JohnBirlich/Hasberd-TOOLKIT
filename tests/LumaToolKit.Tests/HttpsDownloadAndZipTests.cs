using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class HttpsDownloadAndZipTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly PortablePathService _paths;
    private readonly FileLoggerService _logger;

    public HttpsDownloadAndZipTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"hasberd-dl-{Guid.NewGuid():N}");
        string launcherDir = Path.Combine(_tempRoot, "PortableLauncher");
        Directory.CreateDirectory(launcherDir);
        _paths = new PortablePathService(launcherDir);
        _logger = new FileLoggerService(_paths);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, recursive: true);
        }
        catch { /* ignore temp cleanup */ }
    }

    [Theory]
    [InlineData("https://example.org/app.exe", true)]
    [InlineData("https://github.com/org/repo/releases/download/v1.0/tool.zip", true)]
    [InlineData("http://example.org/app.exe", false)]
    [InlineData("HTTP://EXAMPLE.ORG/app.exe", false)]
    [InlineData("ftp://example.org/app.exe", false)]
    [InlineData("file:///C:/Windows/System32/cmd.exe", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https://user:secret@example.org/app.exe", false)]
    [InlineData("not a url", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TryValidateUrl_AllowsOnlyCleanHttpsUrls(string? url, bool expectedValid)
    {
        bool actual = DownloadService.TryValidateUrl(url, out Uri? uri, out string? error);
        Assert.Equal(expectedValid, actual);
        if (expectedValid)
        {
            Assert.NotNull(uri);
            Assert.Null(error);
        }
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(error));
        }
    }

    [Fact]
    public void SourcesAndLauncher_RejectPlainHttpUrls()
    {
        Assert.Equal(string.Empty, SourcesService.SanitizeHttpUrl("http://example.org/setup.exe"));
        Assert.Equal("https://example.org/setup.exe", SourcesService.SanitizeHttpUrl("https://example.org/setup.exe"));

        var launcher = new ProgramLauncherService(_paths, _logger, new AppAvailabilityService(_paths));
        Assert.False(launcher.OpenUrl("http://example.org", null, out string? err));
        Assert.Contains("HTTP", err ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Download_BlocksPlainHttpWithoutSendingNetworkRequest()
    {
        int calls = 0;
        using var http = new HttpClient(new MockHttpHandler(_ => { calls++; return new HttpResponseMessage(HttpStatusCode.OK); }));
        using var svc = new DownloadService(_paths, _logger, http);

        string dest = Path.Combine(_tempRoot, "out.exe");
        var res = await svc.DownloadFileAsync("http://insecure.example/out.exe", dest);

        Assert.False(res.Success);
        Assert.Equal(0, calls);
        Assert.False(File.Exists(dest));
    }

    [Fact]
    public async Task Download_ReturnsFailureForInvalidDestinationPathInsteadOfThrowing()
    {
        using var http = new HttpClient(new MockHttpHandler(req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent("PAYLOAD"u8.ToArray()),
            RequestMessage = req
        }));
        using var svc = new DownloadService(_paths, _logger, http);

        DownloadResult result = await svc.DownloadFileAsync("https://download.example/tool.exe", "\0invalid.exe");

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public void ExtractZipSafely_ReturnsFailureForInvalidDestinationPathInsteadOfThrowing()
    {
        using var svc = new DownloadService(_paths, _logger);
        string archive = Path.Combine(_tempRoot, "valid.zip");
        using (ZipFile.Open(archive, ZipArchiveMode.Create)) { }

        ZipExtractResult result = svc.ExtractZipSafely(archive, "\0invalid");

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public async Task Download_AllowsHttpsToHttpsAndRelativeRedirects()
    {
        byte[] payload = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00];
        using var http = new HttpClient(new MockHttpHandler(req =>
        {
            string u = req.RequestUri!.AbsoluteUri;
            if (u == "https://start.example/dl")
            {
                var r = new HttpResponseMessage(HttpStatusCode.Found);
                r.Headers.Location = new Uri("https://cdn.example/step2");
                r.RequestMessage = req;
                return r;
            }
            if (u == "https://cdn.example/step2")
            {
                var r = new HttpResponseMessage(HttpStatusCode.TemporaryRedirect);
                r.Headers.Location = new Uri("/files/installer.exe", UriKind.Relative);
                r.RequestMessage = req;
                return r;
            }
            var ok = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(payload),
                RequestMessage = req
            };
            ok.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            return ok;
        }));
        using var svc = new DownloadService(_paths, _logger, http);

        string dest = Path.Combine(_tempRoot, "installer.exe");
        var res = await svc.DownloadFileAsync("https://start.example/dl", dest);

        Assert.True(res.Success, res.ErrorMessage);
        Assert.Equal(payload, File.ReadAllBytes(dest));
    }

    [Fact]
    public async Task Download_BlocksHttpsToHttpDowngradeRedirect()
    {
        using var http = new HttpClient(new MockHttpHandler(req =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.Found) { RequestMessage = req };
            r.Headers.Location = new Uri("http://downgrade.example/evil.exe");
            return r;
        }));
        using var svc = new DownloadService(_paths, _logger, http);

        string dest = Path.Combine(_tempRoot, "downgrade.exe");
        var res = await svc.DownloadFileAsync("https://safe.example/dl", dest);

        Assert.False(res.Success);
        Assert.Contains("HTTP", res.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(dest));
    }

    [Fact]
    public async Task Download_BlocksHttpsToFileSchemeRedirect()
    {
        using var http = new HttpClient(new MockHttpHandler(req =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.MovedPermanently) { RequestMessage = req };
            r.Headers.Location = new Uri("file:///C:/Windows/win.ini");
            return r;
        }));
        using var svc = new DownloadService(_paths, _logger, http);

        string dest = Path.Combine(_tempRoot, "file.exe");
        var res = await svc.DownloadFileAsync("https://safe.example/dl", dest);

        Assert.False(res.Success);
        Assert.False(File.Exists(dest));
    }

    [Fact]
    public async Task Download_BlocksRedirectLoop()
    {
        using var http = new HttpClient(new MockHttpHandler(req =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.Found) { RequestMessage = req };
            r.Headers.Location = req.RequestUri!.AbsoluteUri.EndsWith("/a")
                ? new Uri("https://loop.example/b")
                : new Uri("https://loop.example/a");
            return r;
        }));
        using var svc = new DownloadService(_paths, _logger, http);

        var res = await svc.DownloadFileAsync("https://loop.example/a", Path.Combine(_tempRoot, "loop.exe"));

        Assert.False(res.Success);
        Assert.Contains("циклич", res.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Download_BlocksExcessiveRedirects()
    {
        int hop = 0;
        using var http = new HttpClient(new MockHttpHandler(req =>
        {
            hop++;
            var r = new HttpResponseMessage(HttpStatusCode.Found) { RequestMessage = req };
            r.Headers.Location = new Uri($"https://chain.example/hop/{hop}");
            return r;
        }));
        using var svc = new DownloadService(_paths, _logger, http);

        var res = await svc.DownloadFileAsync("https://chain.example/start", Path.Combine(_tempRoot, "chain.exe"));

        Assert.False(res.Success);
        Assert.Contains(DownloadService.MaxRedirects.ToString(), res.ErrorMessage ?? string.Empty);
    }

    [Fact]
    public async Task Download_RejectsHtmlContentTypeAndHtmlBodyInsteadOfBinary()
    {
        using var httpHeader = new HttpClient(new MockHttpHandler(req =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok"), RequestMessage = req };
            r.Content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
            return r;
        }));
        using var svcHeader = new DownloadService(_paths, _logger, httpHeader);
        var res1 = await svcHeader.DownloadFileAsync("https://site.example/app.exe", Path.Combine(_tempRoot, "h1.exe"));
        Assert.False(res1.Success);
        Assert.Contains("HTML", res1.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        using var httpBody = new HttpClient(new MockHttpHandler(req =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent("  <!DOCTYPE html><html>captcha</html>"u8.ToArray()),
                RequestMessage = req
            };
            r.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            return r;
        }));
        using var svcBody = new DownloadService(_paths, _logger, httpBody);
        var res2 = await svcBody.DownloadFileAsync("https://site.example/app.exe", Path.Combine(_tempRoot, "h2.exe"));
        Assert.False(res2.Success);
        Assert.Contains("HTML", res2.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Download_HandlesServerUnreachableTimeoutAndUserCancellation()
    {
        // Unreachable
        using var httpErr = new HttpClient(new MockHttpHandler(_ => throw new HttpRequestException("Name or service not known")));
        using var svcErr = new DownloadService(_paths, _logger, httpErr);
        var rErr = await svcErr.DownloadFileAsync("https://down.example/app.exe", Path.Combine(_tempRoot, "e.exe"));
        Assert.False(rErr.Success);
        Assert.False(rErr.Cancelled);

        // Timeout (TaskCanceledException while user token is NOT cancelled)
        using var httpTimeout = new HttpClient(new MockHttpHandler(_ => throw new TaskCanceledException("Timed out")));
        using var svcTimeout = new DownloadService(_paths, _logger, httpTimeout);
        var rTimeout = await svcTimeout.DownloadFileAsync("https://slow.example/app.exe", Path.Combine(_tempRoot, "t.exe"));
        Assert.False(rTimeout.Success);
        Assert.False(rTimeout.Cancelled);
        Assert.Contains("таймаут", rTimeout.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        // Explicit user cancellation
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var httpCancel = new HttpClient(new MockHttpHandler(_ => throw new OperationCanceledException(cts.Token)));
        using var svcCancel = new DownloadService(_paths, _logger, httpCancel);
        var rCancel = await svcCancel.DownloadFileAsync("https://ok.example/app.exe", Path.Combine(_tempRoot, "c.exe"), cancellationToken: cts.Token);
        Assert.False(rCancel.Success);
        Assert.True(rCancel.Cancelled);
        Assert.Empty(Directory.Exists(_paths.CacheDirectory) ? Directory.GetFiles(_paths.CacheDirectory, "*.part") : []);
    }

    [Fact]
    public async Task Download_BlocksOnInsufficientFreeSpace_WithoutDeletingExistingFiles()
    {
        string existing = Path.Combine(_tempRoot, "existing.exe");
        byte[] original = "KEEP-MY-EXISTING-FILE"u8.ToArray();
        File.WriteAllBytes(existing, original);

        using var http = new HttpClient(new MockHttpHandler(req =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[1024 * 1024]), // 1 MB
                RequestMessage = req
            };
            r.Content.Headers.ContentLength = 500L * 1024 * 1024; // claims 500 MB
            return r;
        }));

        // Simulate Ventoy drive with only 50 MB remaining (ISOs occupy the rest)
        using var svc = new DownloadService(_paths, _logger, http, freeSpaceProvider: _ => 50L * 1024 * 1024);
        var res = await svc.DownloadFileAsync("https://cdn.example/big.exe", existing);

        Assert.False(res.Success);
        Assert.Contains("Недостаточно свободного места", res.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(original, File.ReadAllBytes(existing));
    }

    [Fact]
    public void ExtractZipSafely_HandlesCorruptAbsoluteDriveTraversalAndConflictPolicies()
    {
        using var svc = new DownloadService(_paths, _logger);

        // 1. Corrupt ZIP
        string corrupt = Path.Combine(_tempRoot, "corrupt.zip");
        File.WriteAllBytes(corrupt, "NOT-A-ZIP-ARCHIVE"u8.ToArray());
        var corruptRes = svc.ExtractZipSafely(corrupt, Path.Combine(_tempRoot, "out-corrupt"));
        Assert.False(corruptRes.Success);

        // 2. ZipSlip traversal
        string slip = Path.Combine(_tempRoot, "slip.zip");
        using (var z = ZipFile.Open(slip, ZipArchiveMode.Create))
        {
            var e = z.CreateEntry("../../escape.exe");
            using var s = e.Open();
            s.Write("EVIL"u8);
        }
        var slipDest = Path.Combine(_tempRoot, "nested", "out-slip");
        var slipRes = svc.ExtractZipSafely(slip, slipDest);
        Assert.False(slipRes.Success);
        Assert.False(File.Exists(Path.Combine(_tempRoot, "escape.exe")));

        // 3. Absolute path & Windows drive prefix
        string absZip = Path.Combine(_tempRoot, "abs.zip");
        using (var z = ZipFile.Open(absZip, ZipArchiveMode.Create))
        {
            var e = z.CreateEntry("C:/Windows/Temp/evil.exe");
            using var s = e.Open();
            s.Write("EVIL"u8);
        }
        Assert.False(svc.ExtractZipSafely(absZip, Path.Combine(_tempRoot, "out-abs")).Success);

        // 4. Valid ZIP + Conflict Policies (Skip, Rename, Overwrite)
        string validZip = Path.Combine(_tempRoot, "valid.zip");
        using (var z = ZipFile.Open(validZip, ZipArchiveMode.Create))
        {
            var e = z.CreateEntry("wrapper/app.exe");
            using var s = e.Open();
            s.Write("NEW-CONTENT"u8);
        }

        string dest = Path.Combine(_tempRoot, "out-conflict");
        Directory.CreateDirectory(dest);
        string appPath = Path.Combine(dest, "app.exe");
        File.WriteAllText(appPath, "OLD-CONTENT");

        // Skip
        var skipRes = svc.ExtractZipSafely(validZip, dest, conflictPolicy: ZipConflictPolicy.Skip);
        Assert.True(skipRes.Success);
        Assert.Equal(0, skipRes.ExtractedFileCount);
        Assert.Equal(1, skipRes.SkippedConflictCount);
        Assert.Equal("OLD-CONTENT", File.ReadAllText(appPath));

        // Rename
        var renRes = svc.ExtractZipSafely(validZip, dest, conflictPolicy: ZipConflictPolicy.Rename);
        Assert.True(renRes.Success);
        Assert.Equal(1, renRes.ExtractedFileCount);
        Assert.Equal("OLD-CONTENT", File.ReadAllText(appPath));
        Assert.Equal("NEW-CONTENT", File.ReadAllText(Path.Combine(dest, "app (1).exe")));

        // Overwrite
        var owRes = svc.ExtractZipSafely(validZip, dest, conflictPolicy: ZipConflictPolicy.Overwrite);
        Assert.True(owRes.Success);
        Assert.Equal("NEW-CONTENT", File.ReadAllText(appPath));
    }

    private sealed class MockHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }
}

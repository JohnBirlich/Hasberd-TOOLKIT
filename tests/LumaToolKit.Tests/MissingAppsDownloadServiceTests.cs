using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

/// <summary>
/// Unit tests for v2.2.0 resilient batch online fallback downloader, HTML response rejection,
/// SHA-256 mismatch cleanup, user-file skipping, queue online fallback with skip-on-error,
/// and GitHub asset filtering (PDB exclusion + Windows 7 / 32-bit deprioritization).
/// </summary>
public sealed class MissingAppsDownloadServiceTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly PortablePathService _paths;
    private readonly NullLogger _logger = new();

    public MissingAppsDownloadServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"hasberd-v22-{Guid.NewGuid():N}");
        string launcherDir = Path.Combine(_tempRoot, "PortableLauncher");
        Directory.CreateDirectory(launcherDir);
        _paths = new PortablePathService(launcherDir);
        _paths.EnsureLauncherDataDirectories();
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, recursive: true); } catch { }
    }

    [Theory]
    [InlineData("Basic", "network", "Network")]
    [InlineData("Advanced", "Advanced", "SystemTools")]
    [InlineData("Shared", "../outside", "SystemTools")]
    public async Task SingleDownload_WhenConfiguredPathCannotBeUsed_DoesNotCreatePhysicalProfileFolders(
        string profile, string category, string expectedFolder)
    {
        var app = MakeApp("sample", "Sample", "Legacy/Installer/Sample.exe");
        app.Category = category;
        app.Profiles = [profile];
        var source = new SourceEntry
        {
            Id = "sample",
            OfficialWebsite = "https://example.test/",
            DirectDownloadUrl = "https://example.test/Sample.exe"
        };
        var online = new FakeOnlineSearchService((_, _) => new OnlineResolveResult(
            true, app.Id, app.Name, false, "", source.OfficialWebsite,
            [MakeCandidate("Sample.exe", "https://example.test/Sample.exe", "example.test", "Official URL")],
            [], "OK"));
        var download = new FakeDownloadService((_, path) =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, "MZ-TEST"u8.ToArray());
            return new DownloadResult(true, false, path, 7, null);
        });
        var service = new MissingAppsDownloadService(
            _paths, new AppAvailabilityService(_paths), online, download, new StubTrustedVerifier(), _logger);

        BatchDownloadItemResult result = await service.DownloadSingleMissingAsync(app, source);

        Assert.Equal(BatchDownloadItemStatus.Downloaded, result.Status);
        Assert.Equal(Path.Combine(_paths.ProgramsDirectory, expectedFolder, "Sample", "Installer", "Sample.exe"),
            result.SavedFilePath);
        foreach (string profileFolder in new[] { "Basic", "Advanced", "Shared" })
            Assert.False(Directory.Exists(Path.Combine(_paths.ProgramsDirectory, profileFolder)));
    }

    [Fact]
    public async Task SingleDownload_FallsBackToSecondaryUrlWhenPrimaryServerFails()
    {
        var app = MakeApp("steam", "Steam", "Programs/Shared/Other/Steam/Installer/SteamSetup.exe");
        var src = new SourceEntry
        {
            Id = "steam",
            Name = "Steam",
            OfficialWebsite = "https://store.steampowered.com/about/",
            DirectDownloadUrl = "https://primary.invalid/SteamSetup.exe",
            FallbackDownloadUrls = ["https://fallback.example/SteamSetup.exe"]
        };

        var fakeOnline = new FakeOnlineSearchService((_, _) => new OnlineResolveResult(
            true, app.Id, app.Name, false, "", src.OfficialWebsite,
            [
                MakeCandidate("SteamSetup.exe", "https://primary.invalid/SteamSetup.exe", "primary.invalid", "Официальный URL"),
                MakeCandidate("SteamSetup.exe", "https://fallback.example/SteamSetup.exe", "fallback.example", "Официальный URL (резерв)")
            ],
            [], "OK"));

        var tried = new List<string>();
        var fakeDl = new FakeDownloadService((url, dest) =>
        {
            tried.Add(url);
            if (url.Contains("primary.invalid"))
                return new DownloadResult(false, false, null, 0, "Connection refused (503).");
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest, "MZ-STEAM-SETUP"u8.ToArray());
            return new DownloadResult(true, false, dest, 14, null);
        });

        var svc = new MissingAppsDownloadService(
            _paths, new AppAvailabilityService(_paths), fakeOnline, fakeDl, new StubTrustedVerifier(), _logger);

        BatchDownloadItemResult res = await svc.DownloadSingleMissingAsync(app, src);

        Assert.Equal(BatchDownloadItemStatus.Downloaded, res.Status);
        Assert.Equal(2, tried.Count);
        Assert.NotNull(res.SavedFilePath);
        Assert.True(File.Exists(res.SavedFilePath!));
        Assert.Equal("SteamSetup.exe", Path.GetFileName(res.SavedFilePath!));
    }

    [Fact]
    public async Task BatchDownload_SkipsUnreachableServerAndContinuesToNextApp()
    {
        var broken = MakeApp("broken", "BrokenApp", "Programs/Advanced/Utilities/Broken/Installer/broken.exe");
        var healthy = MakeApp("healthy", "HealthyApp", "Programs/Advanced/Utilities/Healthy/Portable/healthy.exe", "Portable");
        var userApp = MakeApp("stardesk", "StarDesk", "Programs/Shared/Network/StarDesk/Installer/StarDeskSetup.exe");
        var manualApp = MakeApp("tinytask", "TinyTask", "Programs/Advanced/Utilities/TinyTask/Portable/tinytask.exe", "Portable");

        var sources = new Dictionary<string, SourceEntry>(StringComparer.OrdinalIgnoreCase)
        {
            ["broken"] = new() { Id = "broken", OfficialWebsite = "https://broken.example/", DirectDownloadUrl = "https://broken.example/broken.exe" },
            ["healthy"] = new() { Id = "healthy", OfficialWebsite = "https://healthy.example/", DirectDownloadUrl = "https://healthy.example/healthy.exe" },
            ["stardesk"] = new() { Id = "stardesk", OfficialWebsite = "https://stardesk.example/", IsUserFile = true },
            ["tinytask"] = new() { Id = "tinytask", OfficialWebsite = "https://tinytask.net/download.html" }
        };

        var fakeOnline = new FakeOnlineSearchService((a, s) =>
        {
            if (a.Id == "broken") throw new HttpRequestException("DNS lookup failed");
            return new OnlineResolveResult(false, a.Id, a.Name, null, "", s?.OfficialWebsite ?? string.Empty, [], [], "");
        });

        var downloadedUrls = new List<string>();
        var fakeDl = new FakeDownloadService((url, dest) =>
        {
            downloadedUrls.Add(url);
            if (url.Contains("broken.example"))
                return new DownloadResult(false, false, null, 0, "Host unreachable");
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest, "MZ-OK"u8.ToArray());
            return new DownloadResult(true, false, dest, 5, null);
        });

        var svc = new MissingAppsDownloadService(
            _paths, new AppAvailabilityService(_paths), fakeOnline, fakeDl, new StubTrustedVerifier(), _logger);

        BatchDownloadSummary summary = await svc.DownloadBatchAsync([broken, userApp, manualApp, healthy], sources);

        Assert.False(summary.WasCancelled);
        Assert.Equal(4, summary.Items.Count);
        Assert.Equal(1, summary.FailedCount);
        Assert.Equal(1, summary.SkippedUserFileCount);
        Assert.Equal(1, summary.ManualWebsiteCount);
        Assert.Equal(1, summary.DownloadedCount);
        Assert.Equal(BatchDownloadItemStatus.Failed, summary.Items[0].Status);
        Assert.Equal(BatchDownloadItemStatus.SkippedUserFile, summary.Items[1].Status);
        Assert.Equal(BatchDownloadItemStatus.ManualWebsiteRequired, summary.Items[2].Status);
        Assert.Equal(BatchDownloadItemStatus.Downloaded, summary.Items[3].Status);
        Assert.DoesNotContain(downloadedUrls, u => u.Contains("stardesk"));
        Assert.DoesNotContain(downloadedUrls, u => u.Contains("tinytask"));
    }

    [Fact]
    public async Task SingleDownload_DeletesFileWhenSha256MismatchesAndTriesFallback()
    {
        byte[] goodBytes = "MZ-GOOD-PAYLOAD"u8.ToArray();
        string expectedHash = Convert.ToHexString(SHA256.HashData(goodBytes));

        var app = MakeApp("tool", "Tool", "Programs/Advanced/Utilities/Tool/Portable/tool.exe", "Portable");
        var src = new SourceEntry
        {
            Id = "tool",
            OfficialWebsite = "https://tool.example/",
            DirectDownloadUrl = "https://bad.example/tool.exe",
            FallbackDownloadUrls = ["https://good.example/tool.exe"],
            Sha256 = expectedHash
        };

        var fakeOnline = new FakeOnlineSearchService((_, _) => new OnlineResolveResult(
            true, app.Id, app.Name, true, "", src.OfficialWebsite,
            [
                MakeCandidate("tool.exe", "https://bad.example/tool.exe", "bad.example", "Primary", sha: expectedHash),
                MakeCandidate("tool.exe", "https://good.example/tool.exe", "good.example", "Fallback", sha: expectedHash)
            ],
            [], "OK"));

        var fakeDl = new FakeDownloadService((url, dest) =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            byte[] payload = url.Contains("bad.example") ? "CORRUPTED"u8.ToArray() : goodBytes;
            File.WriteAllBytes(dest, payload);
            return new DownloadResult(true, false, dest, payload.Length, null);
        });

        var svc = new MissingAppsDownloadService(
            _paths, new AppAvailabilityService(_paths), fakeOnline, fakeDl, new StubTrustedVerifier(), _logger);

        BatchDownloadItemResult res = await svc.DownloadSingleMissingAsync(app, src);

        Assert.Equal(BatchDownloadItemStatus.Downloaded, res.Status);
        Assert.Equal(expectedHash, res.Sha256);
        Assert.Equal("Fallback", res.SourceUsed);
    }

    [Fact]
    public async Task SingleDownload_DeletesCorruptedFileWhenNoFallbackMatchesSha256()
    {
        var app = MakeApp("tool2", "Tool2", "Programs/Advanced/Utilities/Tool2/Portable/tool2.exe", "Portable");
        var src = new SourceEntry
        {
            Id = "tool2",
            OfficialWebsite = "https://tool2.example/",
            DirectDownloadUrl = "https://bad.example/tool2.exe",
            Sha256 = new string('A', 64)
        };

        string savedPath = string.Empty;
        var fakeOnline = new FakeOnlineSearchService((_, _) =>
            new OnlineResolveResult(false, app.Id, app.Name, true, "", src.OfficialWebsite, [], [], ""));
        var fakeDl = new FakeDownloadService((_, dest) =>
        {
            savedPath = dest;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest, "WRONG"u8.ToArray());
            return new DownloadResult(true, false, dest, 5, null);
        });

        var svc = new MissingAppsDownloadService(
            _paths, new AppAvailabilityService(_paths), fakeOnline, fakeDl, new FileVerificationService(), _logger);

        BatchDownloadItemResult res = await svc.DownloadSingleMissingAsync(app, src);

        Assert.Equal(BatchDownloadItemStatus.BlockedSecurity, res.Status);
        Assert.False(File.Exists(savedPath));
    }

    [Fact]
    public async Task SingleDownload_SkipsAlreadyPresentFileOnStorageRoot()
    {
        var app = MakeApp("rufus", "Rufus", "Programs/Advanced/Utilities/Rufus/Portable/rufus.exe", "Portable");
        string full = Path.Combine(_tempRoot, "Programs", "Advanced", "Utilities", "Rufus", "Portable", "rufus.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, "MZ"u8.ToArray());

        bool called = false;
        var fakeOnline = new FakeOnlineSearchService((_, _) => { called = true; throw new Exception("Should not call"); });
        var fakeDl = new FakeDownloadService((_, _) => { called = true; throw new Exception("Should not call"); });

        var svc = new MissingAppsDownloadService(
            _paths, new AppAvailabilityService(_paths), fakeOnline, fakeDl, new FileVerificationService(), _logger);

        BatchDownloadItemResult res = await svc.DownloadSingleMissingAsync(app, new SourceEntry { Id = "rufus", DirectDownloadUrl = "https://example.com/rufus.exe" });

        Assert.Equal(BatchDownloadItemStatus.AlreadyPresent, res.Status);
        Assert.False(called);
    }

    [Fact]
    public async Task SingleDownload_AutoExtractsPortableZipAndResolvesExecutable()
    {
        var app = MakeApp("h2testw", "H2testw", "Programs/Advanced/Diagnostics/H2testw/Portable/h2testw.exe", "Portable");
        var src = new SourceEntry
        {
            Id = "h2testw",
            OfficialWebsite = "https://www.heise.de/",
            DirectDownloadUrl = "https://www.heise.de/downloads/h2testw_1.4.zip"
        };

        using var realDl = new DownloadService(_paths, _logger, new HttpClient(new StubHttpHandler(_ =>
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                var e = zip.CreateEntry("h2testw_1.4/h2testw.exe");
                using var s = e.Open();
                s.Write("MZ-H2TESTW"u8);
            }
            var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ms.ToArray()) };
            resp.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            return resp;
        })));

        var fakeOnline = new FakeOnlineSearchService((_, _) =>
            new OnlineResolveResult(false, app.Id, app.Name, true, "", src.OfficialWebsite, [], [], ""));

        var svc = new MissingAppsDownloadService(
            _paths, new AppAvailabilityService(_paths), fakeOnline, realDl, new StubTrustedVerifier(), _logger);

        BatchDownloadItemResult res = await svc.DownloadSingleMissingAsync(app, src);

        Assert.Equal(BatchDownloadItemStatus.Downloaded, res.Status);
        Assert.Equal(1, res.ExtractedFilesCount);
        Assert.NotNull(res.ResolvedExecutablePath);
        Assert.Equal("h2testw.exe", Path.GetFileName(res.ResolvedExecutablePath!));
        Assert.True(File.Exists(res.ResolvedExecutablePath!));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InstallQueue_SeparatesArchiveAndExecutableDigests(bool extract)
    {
        byte[] fixture;
        using (var buffer = new MemoryStream())
        {
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            using (var target = zip.CreateEntry("setup.exe").Open())
                target.Write("FAKE-INSTALLER"u8);
            fixture = buffer.ToArray();
        }

        string archiveHash = Convert.ToHexString(SHA256.HashData(fixture));
        string executableHash = Convert.ToHexString(SHA256.HashData("FAKE-INSTALLER"u8));
        var app = MakeApp("zip-queue", "Zip Queue", "Programs/Other/ZipQueue/Installer/setup.exe");
        // Even when the same catalog metadata is visible to the queue, the archive
        // hash must not be used in the executable verification step.
        app.Sha256 = archiveHash;
        var source = new SourceEntry
        {
            Id = app.Id,
            OfficialWebsite = "https://example.com/",
            DirectDownloadUrl = "https://example.com/setup.zip",
            Sha256 = archiveHash
        };
        using var downloader = new DownloadService(_paths, _logger, new HttpClient(new StubHttpHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(fixture) })));
        using var online = new FakeOnlineSearchService((_, _) =>
            new OnlineResolveResult(false, app.Id, app.Name, false, "", source.OfficialWebsite, [], [], ""));
        var trust = new StubTrustedVerifier();
        var availability = new AppAvailabilityService(_paths);
        var batch = new MissingAppsDownloadService(_paths, availability, online, downloader, trust, _logger);
        var process = new FakeProcessRunner();
        var queue = new InstallationQueueService(_paths, availability, process, _logger, batch, _ => source, trust);
        var item = new InstallQueueItem { Entry = app, ProfileKey = ProfileKeys.Advanced };

        await queue.ExecuteQueueAsync([item], new InstallExecutionOptions(PreferSilentWhenSupported: false,
            SkipMissingInstallers: true, DownloadMissingFromOfficialSources: true, AutoExtractPortableZips: extract));

        Assert.Equal(extract ? InstallItemStatus.Succeeded : InstallItemStatus.SkippedMissing, item.Status);
        Assert.Equal(extract ? 1 : 0, process.LaunchedFiles.Count);
        if (extract)
        {
            Assert.Equal(executableHash, item.VerificationResult?.ExpectedSha256);
            Assert.Equal("setup.exe", Path.GetFileName(Assert.Single(process.LaunchedFiles)));
        }
    }

    [Theory]
    [InlineData("text/html", "<html><body>Cloudflare</body></html>")]
    [InlineData("application/octet-stream", "   <!DOCTYPE html><html><head></head></html>")]
    public async Task DownloadService_RejectsHtmlResponsesForBinaryTargets(string contentType, string body)
    {
        using var dl = new DownloadService(_paths, _logger, new HttpClient(new StubHttpHandler(_ =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, contentType)
            };
            return resp;
        })));

        string dest = Path.Combine(_tempRoot, "Programs", "Test", "app.exe");
        DownloadResult res = await dl.DownloadFileAsync("https://example.com/app.exe", dest);

        Assert.False(res.Success);
        Assert.Contains("HTML", res.ErrorMessage!, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(dest));
    }

    [Fact]
    public async Task InstallQueue_DownloadsMissingAppAndSkipsUnreachableServerToNextItem()
    {
        var app1 = MakeApp("a1", "App One", "Programs/Advanced/Utilities/A1/Installer/a1.exe");
        var app2 = MakeApp("a2", "App Two (Down)", "Programs/Advanced/Utilities/A2/Installer/a2.exe");
        var app3 = MakeApp("a3", "App Three", "Programs/Advanced/Utilities/A3/Installer/a3.exe");

        var sources = new Dictionary<string, SourceEntry>(StringComparer.OrdinalIgnoreCase)
        {
            ["a1"] = new() { Id = "a1", OfficialWebsite = "https://a1.example/", DirectDownloadUrl = "https://a1.example/a1.exe" },
            ["a2"] = new() { Id = "a2", OfficialWebsite = "https://a2.example/", DirectDownloadUrl = "https://a2.example/a2.exe" },
            ["a3"] = new() { Id = "a3", OfficialWebsite = "https://a3.example/", DirectDownloadUrl = "https://a3.example/a3.exe" }
        };

        var fakeOnline = new FakeOnlineSearchService((a, s) =>
            new OnlineResolveResult(false, a.Id, a.Name, false, "", s?.OfficialWebsite ?? string.Empty, [], [], ""));
        var fakeDl = new FakeDownloadService((url, dest) =>
        {
            if (url.Contains("a2.example"))
                return new DownloadResult(false, false, null, 0, "Connection timed out");
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest, "MZ-INST"u8.ToArray());
            return new DownloadResult(true, false, dest, 7, null);
        });

        var avail = new AppAvailabilityService(_paths);
        var trustedVerifier = new StubTrustedVerifier();
        var missingSvc = new MissingAppsDownloadService(_paths, avail, fakeOnline, fakeDl, trustedVerifier, _logger);
        var runner = new FakeProcessRunner();
        var queue = new InstallationQueueService(
            _paths, avail, runner, _logger, missingSvc, id => sources.GetValueOrDefault(id), trustedVerifier);

        var items = new[]
        {
            new InstallQueueItem { Entry = app1, ProfileKey = ProfileKeys.Advanced },
            new InstallQueueItem { Entry = app2, ProfileKey = ProfileKeys.Advanced },
            new InstallQueueItem { Entry = app3, ProfileKey = ProfileKeys.Advanced }
        };

        InstallQueueProgress final = await queue.ExecuteQueueAsync(
            items,
            new InstallExecutionOptions(PreferSilentWhenSupported: false, SkipMissingInstallers: true, DownloadMissingFromOfficialSources: true));

        Assert.Equal(2, final.SucceededCount);
        Assert.Equal(1, final.FailedCount);
        Assert.Equal(InstallItemStatus.Succeeded, items[0].Status);
        Assert.Equal(InstallItemStatus.Failed, items[1].Status);
        Assert.Equal(InstallItemStatus.Succeeded, items[2].Status);
        Assert.Equal(2, runner.LaunchedFiles.Count);
    }

    [Fact]
    public async Task GitHubReleaseResolver_ExcludesObsPdbsAndPrefersModernTgWsProxyBinary()
    {
        const string obsJson = """
        {
          "tag_name": "33.0.3",
          "html_url": "https://github.com/obsproject/obs-studio/releases/tag/33.0.3",
          "assets": [
            { "name": "OBS-Studio-33.0.3-Windows-x64-PDBs.zip", "browser_download_url": "https://github.com/obsproject/obs-studio/releases/download/33.0.3/OBS-Studio-33.0.3-Windows-x64-PDBs.zip", "size": 500000 },
            { "name": "OBS-Studio-33.0.3-Windows-x64-Installer.exe", "browser_download_url": "https://github.com/obsproject/obs-studio/releases/download/33.0.3/OBS-Studio-33.0.3-Windows-x64-Installer.exe", "size": 120000000 }
          ]
        }
        """;

        const string tgJson = """
        {
          "tag_name": "v1.12.0",
          "html_url": "https://github.com/Flowseal/tg-ws-proxy/releases/tag/v1.12.0",
          "assets": [
            { "name": "TgWsProxy_windows_7_32bit.exe", "browser_download_url": "https://github.com/Flowseal/tg-ws-proxy/releases/download/v1.12.0/TgWsProxy_windows_7_32bit.exe", "size": 1000 },
            { "name": "TgWsProxy_windows_7_64bit.exe", "browser_download_url": "https://github.com/Flowseal/tg-ws-proxy/releases/download/v1.12.0/TgWsProxy_windows_7_64bit.exe", "size": 1000 },
            { "name": "TgWsProxy_windows.exe", "browser_download_url": "https://github.com/Flowseal/tg-ws-proxy/releases/download/v1.12.0/TgWsProxy_windows.exe", "size": 1000 }
          ]
        }
        """;

        using var http = new HttpClient(new StubHttpHandler(req =>
        {
            string url = req.RequestUri?.AbsoluteUri ?? string.Empty;
            string payload = url.Contains("obsproject/obs-studio") ? obsJson : tgJson;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        }));

        using var online = new OnlineAppSearchService(_logger, http);

        var obs = await online.ResolveGitHubReleaseAsync("obsproject/obs-studio", preferPortable: false);
        Assert.Single(obs);
        Assert.Equal("OBS-Studio-33.0.3-Windows-x64-Installer.exe", obs[0].FileName);

        var tg = await online.ResolveGitHubReleaseAsync("Flowseal/tg-ws-proxy", preferPortable: true);
        Assert.Equal("TgWsProxy_windows.exe", tg[0].FileName);
    }

    private static AppEntry MakeApp(string id, string name, string relExe, string type = "Installer")
    {
        string normalized = relExe.StartsWith("../", StringComparison.Ordinal) ? relExe : "../" + relExe.TrimStart('/');
        string[] parts = normalized.Split('/');
        string appRoot = parts.Length >= 3 ? string.Join('/', parts[..^2]) : normalized;
        return new()
        {
            Id = id,
            Name = name,
            Category = "Utilities",
            Profiles = [ProfileKeys.Advanced],
            ProgramType = type,
            Path = appRoot,
            MainExecutable = normalized,
            WorkingDirectory = string.Empty,
            SourceId = id
        };
    }

    private static OnlineDownloadCandidate MakeCandidate(string file, string url, string host, string origin, string? sha = null) =>
        new(file, origin, "1.0", "x64", file, url, host, sha, 1024, false, false, "exe", string.Empty, string.Empty);

    private sealed class FakeOnlineSearchService(Func<AppEntry, SourceEntry?, OnlineResolveResult> resolver) : IOnlineAppSearchService
    {
        public Task<OnlineResolveResult> ResolveAppOnlineAsync(AppEntry app, SourceEntry? source, CancellationToken cancellationToken = default)
            => Task.FromResult(resolver(app, source));

        public Task<IReadOnlyList<OnlineSearchResultItem>> SearchOnlineAsync(string query, IReadOnlyList<SourceEntry> localSources, IReadOnlyList<AppEntry> localApps, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OnlineSearchResultItem>>([]);

        public Task<IReadOnlyList<OnlineDownloadCandidate>> ResolveGitHubReleaseAsync(string ownerRepo, bool preferPortable, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OnlineDownloadCandidate>>([]);

        public Task<IReadOnlyList<OnlineDownloadCandidate>> ResolveWingetPackageAsync(string wingetId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OnlineDownloadCandidate>>([]);

        public string BuildWebSearchUrl(string query, string engineKey = "google")
            => $"https://www.google.com/search?q={Uri.EscapeDataString(query)}";

        public void Dispose() { }
    }

    private sealed class FakeDownloadService(Func<string, string, DownloadResult> handler) : IDownloadService
    {
        public Task<RemoteFileProbeResult> ProbeAsync(string url, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<DownloadResult> DownloadFileAsync(string url, string destinationFilePath, IProgress<DownloadProgressInfo>? progress = null, CancellationToken cancellationToken = default)
            => Task.FromResult(handler(url, destinationFilePath));

        public ZipExtractResult ExtractZipSafely(
            string zipFilePath,
            string destinationFolder,
            bool deleteArchiveAfterExtract = false,
            ZipConflictPolicy conflictPolicy = ZipConflictPolicy.Overwrite)
            => new(false, destinationFolder, 0, [], "Not used");
    }

    private sealed class StubTrustedVerifier : IFileVerificationService
    {
        private readonly FileVerificationService _hasher = new();

        public Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
            => _hasher.ComputeSha256Async(filePath, cancellationToken);

        public async Task<FileVerificationResult> VerifyFileAsync(
            string filePath,
            string? expectedSha256 = null,
            string? expectedPublisher = null,
            CancellationToken cancellationToken = default)
        {
            string sha = await _hasher.ComputeSha256Async(filePath, cancellationToken);
            bool? match = string.IsNullOrWhiteSpace(expectedSha256)
                ? null
                : string.Equals(sha, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase);
            return new FileVerificationResult(
                filePath, true, new FileInfo(filePath).Length, sha, expectedSha256, match,
                SignatureStatus.ValidTrusted, "CN=Test Vendor", "CN=Test Root", true,
                "SHA-256 ок · Подпись: доверенная (Test Vendor)");
        }
    }

    private sealed class FakeProcessRunner : IProcessRunner
    {
        public List<string> LaunchedFiles { get; } = [];
        public Task<ProcessRunResult> RunAndWaitAsync(ProcessRunRequest request, Action<string>? onOutputLine = null, CancellationToken waitCancellationToken = default)
        {
            LaunchedFiles.Add(request.FileName);
            return Task.FromResult(new ProcessRunResult(true, false, 0, null));
        }
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private sealed class NullLogger : ILoggerService
    {
        public int SessionErrorCount => 0;
        public event EventHandler<LogEntry>? EntryLogged { add { } remove { } }
        public void Info(string source, string message) { }
        public void Warn(string source, string message) { }
        public void Error(string source, string message, Exception? exception = null) { }
        public IReadOnlyList<string> GetLogFiles() => [];
        public IReadOnlyList<LogEntry> ReadEntries(string? logFilePath = null) => [];
        public int CleanupOldLogs(int retentionDays) => 0;
        public bool ClearLogFile(string logFilePath) => true;
        public void ResetSessionErrorCount() { }
    }
}

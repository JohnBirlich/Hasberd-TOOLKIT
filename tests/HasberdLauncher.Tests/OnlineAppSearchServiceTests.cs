using System.IO.Compression;
using System.Net;
using System.Text;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using Xunit;

namespace HasberdLauncher.Tests;

public sealed class OnlineAppSearchServiceTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly PortablePathService _paths;
    private readonly FileLoggerService _logger;

    public OnlineAppSearchServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"hasberd_online_{Guid.NewGuid():N}");
        string launcherDir = Path.Combine(_tempRoot, "PortableLauncher");
        Directory.CreateDirectory(launcherDir);
        _paths = new PortablePathService(launcherDir);
        _paths.EnsureLauncherDataDirectories();
        _logger = new FileLoggerService(_paths);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); } catch { /* ignore */ }
    }

    [Fact]
    public void ParseWingetInstallerYaml_ExtractsOfficialUrlSha256AndPrefersX64()
    {
        const string yaml = """
            PackageIdentifier: Example.Tool
            PackageVersion: 4.5.1
            InstallerType: nullsoft
            Installers:
            - Architecture: x86
              InstallerUrl: https://cdn.example.org/tool-4.5.1-x86.exe
              InstallerSha256: AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA
            - Architecture: x64
              InstallerUrl: https://cdn.example.org/tool-4.5.1-x64.exe
              InstallerSha256: 7D3654531C32D941B8CAE81C4137FC542172BFA9635F169CB392F245A0A12BCB
            ManifestType: installer
            ManifestVersion: 1.6.0
            """;

        var list = OnlineAppSearchService.ParseWingetInstallerYaml(
            yaml,
            "Example.Tool",
            "4.5.1",
            "https://github.com/microsoft/winget-pkgs");

        Assert.Equal(2, list.Count);
        Assert.Equal("x64", list[0].Architecture);
        Assert.Equal("https://cdn.example.org/tool-4.5.1-x64.exe", list[0].DownloadUrl);
        Assert.Equal("7D3654531C32D941B8CAE81C4137FC542172BFA9635F169CB392F245A0A12BCB", list[0].Sha256);
    }

    [Fact]
    public void CompareVersionStrings_SortsNumericallyNotLexicographically()
    {
        Assert.True(OnlineAppSearchService.CompareVersionStrings("1.10.0", "1.9.5") > 0);
        Assert.True(OnlineAppSearchService.CompareVersionStrings("2.10.91.91", "2.10.91.9") > 0);
        Assert.True(OnlineAppSearchService.CompareVersionStrings("v4.7", "4.6.9") > 0);
        Assert.Equal(0, OnlineAppSearchService.CompareVersionStrings("4.6.0", "4.6.0"));
    }

    [Fact]
    public async Task ResolveAppOnlineAsync_ReturnsGitHubPortableZipWithSha256Digest()
    {
        const string releaseJson = """
            {
              "tag_name": "v3.5.1",
              "html_url": "https://github.com/henrypp/memreduct/releases/tag/v3.5.1",
              "assets": [
                {
                  "name": "memreduct-3.5.1-setup.exe",
                  "browser_download_url": "https://github.com/henrypp/memreduct/releases/download/v3.5.1/memreduct-3.5.1-setup.exe",
                  "size": 524288,
                  "digest": "sha256:1111111111111111111111111111111111111111111111111111111111111111"
                },
                {
                  "name": "memreduct-3.5.1-bin.zip",
                  "browser_download_url": "https://github.com/henrypp/memreduct/releases/download/v3.5.1/memreduct-3.5.1-bin.zip",
                  "size": 412000,
                  "digest": "sha256:2222222222222222222222222222222222222222222222222222222222222222"
                }
              ]
            }
            """;

        using var handler = new StubHttpHandler(req =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/repos/henrypp/memreduct/releases/latest", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(releaseJson, Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        using var service = new OnlineAppSearchService(_logger, http);

        var app = new AppEntry
        {
            Id = "mem-reduct",
            Name = "Mem Reduct",
            ProgramType = nameof(ProgramType.Portable)
        };
        var src = new SourceEntry
        {
            Id = "mem-reduct",
            Name = "Mem Reduct",
            OfficialWebsite = "https://github.com/henrypp/memreduct",
            GitHubRepo = "henrypp/memreduct",
            HasPortableVersion = true
        };

        OnlineResolveResult result = await service.ResolveAppOnlineAsync(app, src);
        Assert.True(result.Success);
        Assert.NotEmpty(result.Candidates);
        Assert.Equal("memreduct-3.5.1-bin.zip", result.Candidates[0].FileName);
        Assert.Equal("2222222222222222222222222222222222222222222222222222222222222222", result.Candidates[0].Sha256);
    }

    [Fact]
    public async Task ResolveAppOnlineAsync_Steam_MarksInstallerOnlyAndResolvesVerifiedDirectUrl()
    {
        using var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var http = new HttpClient(handler);
        using var service = new OnlineAppSearchService(_logger, http);

        var app = new AppEntry { Id = "steam", Name = "Steam", ProgramType = nameof(ProgramType.Installer) };
        var src = new SourceEntry
        {
            Id = "steam",
            Name = "Steam",
            OfficialWebsite = "https://store.steampowered.com/about/",
            DirectDownloadUrl = "https://cdn.akamai.steamstatic.com/client/installer/SteamSetup.exe",
            HasPortableVersion = false,
            DistributionNote = "Только официальный Installer"
        };

        OnlineResolveResult result = await service.ResolveAppOnlineAsync(app, src);
        Assert.True(result.Success);
        Assert.False(result.HasPortableVersion);
        Assert.Single(result.Candidates);
        Assert.Equal("SteamSetup.exe", result.Candidates[0].FileName);
        Assert.False(result.Candidates[0].IsPortable);
    }

    [Fact]
    public void ExtractZipSafely_UnwrapsSingleWrapperFolder_AndBlocksZipSlip()
    {
        using var downloader = new DownloadService(_paths, _logger);

        // 1. Valid portable ZIP with single wrapper directory
        string validZip = Path.Combine(_tempRoot, "tool.zip");
        using (var archive = ZipFile.Open(validZip, ZipArchiveMode.Create))
        {
            var e = archive.CreateEntry("ToolFolder/MyTool.exe");
            using var sw = new StreamWriter(e.Open());
            sw.Write("FAKE_EXE");
        }

        string destDir = Path.Combine(_tempRoot, "extracted");
        ZipExtractResult ok = downloader.ExtractZipSafely(validZip, destDir);
        Assert.True(ok.Success);
        Assert.Equal(1, ok.ExtractedFileCount);
        Assert.True(File.Exists(Path.Combine(destDir, "MyTool.exe")));
        Assert.Single(ok.DiscoveredExecutables);

        // 2. Malicious ZipSlip traversal entry MUST be rejected
        string evilZip = Path.Combine(_tempRoot, "evil.zip");
        using (var archive = ZipFile.Open(evilZip, ZipArchiveMode.Create))
        {
            var e = archive.CreateEntry("../../escaped.txt");
            using var sw = new StreamWriter(e.Open());
            sw.Write("PWN");
        }

        string evilDest = Path.Combine(_tempRoot, "evil_out");
        ZipExtractResult blocked = downloader.ExtractZipSafely(evilZip, evilDest);
        Assert.False(blocked.Success);
        Assert.False(File.Exists(Path.Combine(_tempRoot, "escaped.txt")));
    }

    [Fact]
    public void BuildWebSearchUrl_And_SanitizeGitHubRepo_HandleInputsSafely()
    {
        using var service = new OnlineAppSearchService(_logger);
        string google = service.BuildWebSearchUrl("7-Zip x64", "google");
        Assert.StartsWith("https://www.google.com/search?q=", google);
        Assert.Contains("7-Zip", google);

        Assert.Equal("pbatard/rufus", SourcesService.SanitizeGitHubRepo("https://github.com/pbatard/rufus/"));
        Assert.Equal("henrypp/memreduct", SourcesService.SanitizeGitHubRepo("henrypp/memreduct"));
        Assert.Equal(string.Empty, SourcesService.SanitizeGitHubRepo("invalid-single-segment"));
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}

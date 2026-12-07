using System.Text.Json;
using HasberdLauncher.Core.Models;
using Xunit;

namespace HasberdLauncher.Tests;

/// <summary>
/// Validates shipped default JSON configs in src/HasberdLauncher/Defaults/ and usb-template/PortableLauncher/:
/// - Exact 41-entry program list (6 Shared + 6 selectable browsers + Edge System + 3 Basic + 25 Advanced)
/// - Identical sync between Defaults/ and usb-template/
/// - Zero hardcoded absolute paths (no drive letters)
/// - Verified silent flags only; no invented directDownloadUrl
/// - Search engines separated from browser entries
/// </summary>
public sealed class DefaultsCatalogTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string[] ExpectedAppIds =
    [
        // Shared (6)
        "office-pro-plus", "stardesk", "steam", "qbittorrent", "mem-reduct", "telegram",
        // Shared Browsers (6 selectable + 1 System Edge)
        "browser-yandex", "browser-firefox", "browser-duckduckgo", "browser-tor", "browser-brave", "browser-chrome", "browser-edge",
        // Basic-only (3)
        "winrar", "happ", "vc-runtimes",
        // Advanced-only (25)
        "rufus", "tinytask", "vscode", "happ-setup", "adb-appcontrol", "ddu", "msi-afterburner",
        "process-hacker", "winscp", "nvidia-profile-inspector", "crystaldiskinfo", "revo-uninstaller-pro",
        "total-commander", "speccy", "validrive", "h2testw", "heaven-benchmark", "gpu-z", "cpu-z",
        "hwinfo", "recuva", "3dmark-11", "drweb-online", "obsidian", "filezilla"
    ];

    [Fact]
    public void DefaultAppsJson_HasExact41EntriesWithRelativePathsAndOnlyVerifiedSilentFlags()
    {
        string path = Path.Combine(RepoRoot, "src", "HasberdLauncher", "Defaults", "apps.json");
        string json = File.ReadAllText(path);
        var config = JsonSerializer.Deserialize<AppsConfig>(json);

        Assert.NotNull(config);
        Assert.Equal(2, config!.SchemaVersion);
        Assert.Equal(41, config.Applications.Count);
        Assert.Equal(ExpectedAppIds.OrderBy(x => x), config.Applications.Select(a => a.Id).OrderBy(x => x));

        // Search engines must never appear as browser entries
        Assert.DoesNotContain(config.Applications, a => a.Name.Equals("Google", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(config.Applications, a => a.Name.Equals("Bing", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, SearchEngineCatalog.DefaultEngines.Count);

        var verifiedSilentIds = new HashSet<string>(["browser-firefox", "vscode", "winrar", "qbittorrent"]);
        foreach (AppEntry app in config.Applications)
        {
            // No hardcoded drive letters
            Assert.DoesNotContain(":\\", app.Path);
            Assert.DoesNotContain(":\\", app.MainExecutable);
            Assert.DoesNotContain(":\\", app.WorkingDirectory);

            if (app.SupportsSilentInstall)
            {
                Assert.Contains(app.Id, verifiedSilentIds);
                Assert.False(string.IsNullOrWhiteSpace(app.SilentArguments));
            }
            else
            {
                Assert.True(string.IsNullOrEmpty(app.SilentArguments));
            }
        }
    }

    [Fact]
    public void DefaultConfigs_AreByteIdenticalWithUsbTemplate()
    {
        foreach (string file in new[] { "apps.json", "profiles.json", "sources.json", "README.txt" })
        {
            string a = Path.Combine(RepoRoot, "src", "HasberdLauncher", "Defaults", file);
            string b = Path.Combine(RepoRoot, "usb-template", "PortableLauncher", file);
            Assert.Equal(File.ReadAllText(a), File.ReadAllText(b));
        }
    }

    [Fact]
    public void DefaultSourcesJson_CoversEveryCatalogEntryWithHttpsAndNoFabricatedDirectUrls()
    {
        string path = Path.Combine(RepoRoot, "src", "HasberdLauncher", "Defaults", "sources.json");
        var sources = JsonSerializer.Deserialize<SourcesConfig>(File.ReadAllText(path));

        Assert.NotNull(sources);
        Assert.Equal(41, sources!.Sources.Count);
        Assert.Equal(ExpectedAppIds.OrderBy(x => x), sources.Sources.Select(s => s.Id).OrderBy(x => x));

        foreach (SourceEntry src in sources.Sources)
        {
            Assert.StartsWith("https://", src.OfficialWebsite, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(string.Empty, src.DirectDownloadUrl);
        }
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "HasberdToolkit.sln")))
            {
                return dir;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        throw new DirectoryNotFoundException("Could not locate HasberdToolkit.sln from test base directory.");
    }
}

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

    private static readonly Dictionary<string, string> VerifiedDirectDownloadUrls = new(StringComparer.OrdinalIgnoreCase)
    {
        ["steam"] = "https://cdn.akamai.steamstatic.com/client/installer/SteamSetup.exe",
        ["browser-firefox"] = "https://download.mozilla.org/?product=firefox-latest-ssl&os=win64&lang=ru",
        ["vscode"] = "https://update.code.visualstudio.com/latest/win32-x64-user/stable"
    };

    [Fact]
    public void DefaultSourcesJson_CoversEveryCatalogEntryWithHttpsAndOnlyVerifiedDirectUrls()
    {
        string path = Path.Combine(RepoRoot, "src", "HasberdLauncher", "Defaults", "sources.json");
        var sources = JsonSerializer.Deserialize<SourcesConfig>(File.ReadAllText(path));

        Assert.NotNull(sources);
        Assert.Equal(41, sources!.Sources.Count);
        Assert.Equal(ExpectedAppIds.OrderBy(x => x), sources.Sources.Select(s => s.Id).OrderBy(x => x));

        foreach (SourceEntry src in sources.Sources)
        {
            Assert.StartsWith("https://", src.OfficialWebsite, StringComparison.OrdinalIgnoreCase);

            if (VerifiedDirectDownloadUrls.TryGetValue(src.Id, out string? expectedUrl))
            {
                Assert.Equal(expectedUrl, src.DirectDownloadUrl);
            }
            else
            {
                Assert.Equal(string.Empty, src.DirectDownloadUrl);
            }

            if (!string.IsNullOrWhiteSpace(src.GitHubRepo))
            {
                string[] parts = src.GitHubRepo.Split('/');
                Assert.Equal(2, parts.Length);
                Assert.All(parts, p => Assert.False(string.IsNullOrWhiteSpace(p)));
            }

            if (!string.IsNullOrWhiteSpace(src.WingetId))
            {
                Assert.Contains('.', src.WingetId);
                Assert.DoesNotContain(' ', src.WingetId);
            }
        }

        // Steam explicitly has no official Portable edition
        SourceEntry steam = sources.Sources.Single(s => s.Id == "steam");
        Assert.Equal(false, steam.HasPortableVersion);
        Assert.Equal("Valve.Steam", steam.WingetId);
    }

    [Fact]
    public void UsbTemplate_ContainsAll39CanonicalProgramFoldersAndCustomAppsGuide()
    {
        Assert.Equal(39, HasberdLauncher.Core.Utilities.UsbHierarchyCatalog.BuiltInProgramFolders.Count);

        string templateRoot = Path.Combine(RepoRoot, "usb-template");
        Assert.True(File.Exists(Path.Combine(templateRoot, "Programs", "HOW_TO_ADD_APPS.txt")));

        foreach (var spec in HasberdLauncher.Core.Utilities.UsbHierarchyCatalog.BuiltInProgramFolders)
        {
            string dir = Path.Combine(
                templateRoot,
                "Programs",
                spec.RelativeToPrograms.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(Directory.Exists(dir), $"Missing usb-template folder: Programs/{spec.RelativeToPrograms}");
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

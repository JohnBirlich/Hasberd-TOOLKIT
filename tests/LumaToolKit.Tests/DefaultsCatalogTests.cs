using System.Text.Json;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

/// <summary>
/// Validates shipped default JSON configs in src/LumaToolKit/Defaults/ and usb-template/PortableLauncher/:
/// - Exact 54-entry program list (6 Shared + 6 selectable browsers + Edge System + 3 Basic + 38 Advanced)
/// - Identical byte sync between Defaults/ and usb-template/
/// - Zero hardcoded absolute paths (no drive letters)
/// - Verified silent flags only; HTTPS official URLs only
/// - User-supplied files explicitly flagged (stardesk, office-pro-plus, vc-runtimes)
/// - Process Hacker officially references System Informer (winsiderss/systeminformer)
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
        // Advanced (utilities / diagnostics / dev / etc.)
        "rufus", "ventoy", "tinytask", "vscode", "happ-setup", "adb-appcontrol", "ddu", "msi-afterburner",
        "process-hacker", "winscp", "nvidia-profile-inspector", "crystaldiskinfo", "revo-uninstaller-pro",
        "total-commander", "speccy", "validrive", "h2testw", "heaven-benchmark", "gpu-z", "cpu-z",
        "hwinfo", "recuva", "3dmark-11", "drweb-online", "obsidian", "filezilla",
        // Advanced-only v2.2 (13 new apps)
        "windhawk", "virtualbox", "victoria", "aida64-extreme", "occt",
        "accent-ppr", "accent-zpr", "passcovery-suite", "mumu-player",
        "tg-ws-proxy", "obs-studio", "handbrake", "cinebench"
    ];

    private static readonly string[] ExpectedUserFileIds =
    [
        "stardesk", "office-pro-plus", "vc-runtimes"
    ];

    [Fact]
    public void DefaultAppsJson_HasExact54EntriesWithRelativePathsAndOnlyVerifiedSilentFlags()
    {
        string path = Path.Combine(RepoRoot, "src", "LumaToolKit", "Defaults", "apps.json");
        string json = File.ReadAllText(path);
        var config = JsonSerializer.Deserialize<AppsConfig>(json);

        Assert.NotNull(config);
        Assert.Equal(2, config!.SchemaVersion);
        Assert.Equal(55, config.Applications.Count);
        Assert.Equal(ExpectedAppIds.OrderBy(x => x), config.Applications.Select(a => a.Id).OrderBy(x => x));

        AppEntry torBrowser = Assert.Single(config.Applications, app => app.Id == "browser-tor");
        Assert.DoesNotContain("/Portable/", torBrowser.MainExecutable, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(config.Applications.SelectMany(app => app.GetEffectiveVariants()), variant =>
            (variant.Path + variant.MainExecutable).Contains("Programs/Utilities/", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Programs/Network/Telegram", File.ReadAllText(path), StringComparison.OrdinalIgnoreCase);

        // Search engines must never appear as browser entries
        Assert.DoesNotContain(config.Applications, a => a.Name.Equals("Google", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(config.Applications, a => a.Name.Equals("Bing", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, SearchEngineCatalog.DefaultEngines.Count);

        var verifiedSilentIds = new HashSet<string>(
        [
            "browser-firefox", "vscode", "winrar", "qbittorrent",
            "windhawk", "virtualbox", "aida64-extreme", "obs-studio", "handbrake"
        ]);
        foreach (AppEntry app in config.Applications)
        {
            // No hardcoded drive letters; canonical ../Programs/ relative paths
            Assert.DoesNotContain(":\\", app.Path);
            Assert.DoesNotContain(":\\", app.MainExecutable);
            Assert.DoesNotContain(":\\", app.WorkingDirectory);
            if (app.ParsedProgramType != ProgramType.System && !app.IsRuntime)
            {
                Assert.StartsWith("../Programs/", app.Path, StringComparison.Ordinal);
                Assert.StartsWith("../Programs/", app.MainExecutable, StringComparison.Ordinal);
            }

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
            string a = Path.Combine(RepoRoot, "src", "LumaToolKit", "Defaults", file);
            string b = Path.Combine(RepoRoot, "usb-template", "PortableLauncher", file);
            Assert.Equal(File.ReadAllText(a), File.ReadAllText(b));
        }
    }

    [Fact]
    public void DefaultSourcesJson_CoversAll54EntriesWithHttpsOfficialUrlsAndUserFileFlags()
    {
        string path = Path.Combine(RepoRoot, "src", "LumaToolKit", "Defaults", "sources.json");
        var sources = JsonSerializer.Deserialize<SourcesConfig>(File.ReadAllText(path));

        Assert.NotNull(sources);
        Assert.Equal(55, sources!.Sources.Count);
        Assert.Equal(ExpectedAppIds.OrderBy(x => x), sources.Sources.Select(s => s.Id).OrderBy(x => x));

        var actualUserFiles = sources.Sources.Where(s => s.IsUserFile).Select(s => s.Id).OrderBy(x => x).ToArray();
        Assert.Equal(ExpectedUserFileIds.OrderBy(x => x), actualUserFiles);

        foreach (SourceEntry src in sources.Sources)
        {
            Assert.StartsWith("https://", src.OfficialWebsite, StringComparison.OrdinalIgnoreCase);

            if (src.IsUserFile)
            {
                Assert.Equal(string.Empty, src.DirectDownloadUrl);
                Assert.Empty(src.FallbackDownloadUrls);
            }
            else if (!string.IsNullOrWhiteSpace(src.DirectDownloadUrl))
            {
                Assert.StartsWith("https://", src.DirectDownloadUrl, StringComparison.OrdinalIgnoreCase);
            }

            foreach (string fb in src.FallbackDownloadUrls)
            {
                Assert.StartsWith("https://", fb, StringComparison.OrdinalIgnoreCase);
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

        // Steam explicitly has no official Portable edition and has CDN fallback
        SourceEntry steam = sources.Sources.Single(s => s.Id == "steam");
        Assert.False(steam.HasPortableVersion);
        Assert.Equal("Valve.Steam", steam.WingetId);
        Assert.NotEmpty(steam.FallbackDownloadUrls);

        // Process Hacker officially renamed to System Informer
        SourceEntry ph = sources.Sources.Single(s => s.Id == "process-hacker");
        Assert.Equal("winsiderss/systeminformer", ph.GitHubRepo);
        Assert.Contains("systeminformer.com", ph.OfficialWebsite, StringComparison.OrdinalIgnoreCase);

        // TgWsProxy uses Flowseal/tg-ws-proxy GitHub repo
        SourceEntry tg = sources.Sources.Single(s => s.Id == "tg-ws-proxy");
        Assert.Equal("Flowseal/tg-ws-proxy", tg.GitHubRepo);
    }

    [Fact]
    public void UsbTemplate_ContainsAllCanonicalProgramFoldersAndCustomAppsGuide()
    {
        Assert.True(UsbHierarchyCatalog.BuiltInProgramFolders.Count >= 53);

        string templateRoot = Path.Combine(RepoRoot, "usb-template");
        Assert.True(File.Exists(Path.Combine(templateRoot, "Programs", "HOW_TO_ADD_APPS.txt")));

        foreach (var spec in UsbHierarchyCatalog.BuiltInProgramFolders)
        {
            string dir = Path.Combine(
                templateRoot,
                "Programs",
                spec.RelativeToPrograms.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(Directory.Exists(dir), $"Missing usb-template folder: Programs/{spec.RelativeToPrograms}");
        }
    }

    [Fact]
    public void AppVersionInfo_MatchesDirectoryBuildPropsSingleSourceOfTruth()
    {
        string propsPath = Path.Combine(RepoRoot, "Directory.Build.props");
        Assert.True(File.Exists(propsPath));
        string xml = File.ReadAllText(propsPath);
        var match = System.Text.RegularExpressions.Regex.Match(xml, @"<ToolkitVersion>\s*([^<\s]+)\s*</ToolkitVersion>");
        Assert.True(match.Success, "Directory.Build.props must declare <ToolkitVersion>.");
        string expected = match.Groups[1].Value;

        Assert.Equal(expected, AppVersionInfo.Version);
        Assert.Equal($"v{expected}", AppVersionInfo.DisplayVersion);
        Assert.Contains(expected, AppVersionInfo.UserAgent);
    }

    [Fact]
    public void CatalogCounts_Profiles_And_HttpsOnlySources_AreConsistent()
    {
        var temp = Path.Combine(Path.GetTempPath(), $"hasberd-cat-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(temp);
            File.Copy(Path.Combine(RepoRoot, "src", "LumaToolKit", "Defaults", "apps.json"), Path.Combine(temp, "apps.json"));
            File.Copy(Path.Combine(RepoRoot, "src", "LumaToolKit", "Defaults", "sources.json"), Path.Combine(temp, "sources.json"));

            var paths = new PortablePathService(temp);
            var logger = new FileLoggerService(paths);
            var apps = new AppsConfigService(paths, logger).Load().Config.Applications;
            var sources = new SourcesService(paths, logger).Load(out _).Sources;

            Assert.Equal(55, apps.Count);
            Assert.Equal(55, sources.Count);

            // Unique IDs
            Assert.Equal(apps.Count, apps.Select(a => a.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(sources.Count, sources.Select(s => s.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());

            // Profile counts (Basic / Advanced / Shared). Advanced includes Basic by product rule.
            Assert.Equal(17, apps.Count(a => a.BelongsToProfile(ProfileKeys.Basic)));
            Assert.Equal(55, apps.Count(a => a.BelongsToProfile(ProfileKeys.Advanced)));
            Assert.Equal(14, apps.Count(a => a.IsShared));

            // System app needs no folder
            AppEntry edge = apps.Single(a => a.Id == "browser-edge");
            Assert.Equal(ProgramType.System, edge.ParsedProgramType);
            Assert.True(string.IsNullOrWhiteSpace(edge.Path));

            // Exactly 53 non-conflicting Programs/ canonical paths
            var programPaths = apps
                .Where(a => a.MainExecutable.StartsWith("../Programs/", StringComparison.OrdinalIgnoreCase))
                .Select(a => a.MainExecutable)
                .ToList();
            Assert.Equal(53, programPaths.Count);
            Assert.Equal(53, programPaths.Distinct(StringComparer.OrdinalIgnoreCase).Count());

            // 3 user files must NEVER be configured for automatic download
            string[] expectedUserFiles = ["office-pro-plus", "stardesk", "vc-runtimes"];
            var userSources = sources.Where(s => s.IsUserFile).ToList();
            Assert.Equal(3, userSources.Count);
            foreach (string uid in expectedUserFiles)
            {
                SourceEntry us = userSources.Single(s => s.Id == uid);
                Assert.True(string.IsNullOrWhiteSpace(us.DirectDownloadUrl), $"{uid} must not have directDownloadUrl");
                Assert.Empty(us.FallbackDownloadUrls);
                Assert.True(string.IsNullOrWhiteSpace(us.GitHubRepo), $"{uid} must not have githubRepo");
                Assert.True(string.IsNullOrWhiteSpace(us.WingetId), $"{uid} must not have wingetId");
            }

            // 45 auto-downloadable, 7 manual-only
            int autoCount = sources.Count(s => !s.IsUserFile &&
                (!string.IsNullOrWhiteSpace(s.GitHubRepo) ||
                 !string.IsNullOrWhiteSpace(s.WingetId) ||
                 !string.IsNullOrWhiteSpace(s.DirectDownloadUrl) ||
                 s.FallbackDownloadUrls.Count > 0));
            int manualCount = sources.Count(s => !s.IsUserFile) - autoCount;
            Assert.Equal(45, autoCount);
            Assert.Equal(7, manualCount);

            // Every populated URL in sources.json must be strictly HTTPS (zero plain HTTP)
            foreach (SourceEntry s in sources)
            {
                foreach (string url in new[] { s.OfficialWebsite, s.DirectDownloadUrl, s.AlternativeSource }
                             .Concat(s.FallbackDownloadUrls)
                             .Where(u => !string.IsNullOrWhiteSpace(u)))
                {
                    Assert.True(DownloadService.TryValidateUrl(url, out _, out string? err),
                        $"Source '{s.Id}' has non-HTTPS URL '{url}': {err}");
                }

                // Every non-empty SHA-256 must be valid 64 hex chars
                if (!string.IsNullOrWhiteSpace(s.Sha256))
                {
                    Assert.Matches("^[0-9A-Fa-f]{64}$", s.Sha256);
                }
            }
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    [Theory]
    [InlineData("stardesk", "Programs/Shared/Network/StarDesk/Installer/StarDeskSetup.exe")]
    [InlineData("stardesk", "Programs/Shared/Network/StarDesk/Installer/StarDesk.exe")]
    [InlineData("office-pro-plus", "Programs/Shared/Other/OfficeProPlus/Package/setup.exe")]
    [InlineData("office-pro-plus", "Programs/Shared/Other/OfficeProPlus/Package/OfficeProPlus.exe")]
    [InlineData("browser-tor", "Programs/Shared/Browsers/TorBrowser/Installer/tor-browser-windows-x86_64.exe")]
    [InlineData("browser-tor", "Programs/Shared/Browsers/TorBrowser/Installer/torbrowser-install-win64.exe")]
    public void LegacyFilenameAliases_ResolveCleanlyWithoutBreakingExistingUsbDrives(string appId, string relPathFromUsbRoot)
    {
        string usbRoot = Path.Combine(Path.GetTempPath(), $"hasberd-alias-{Guid.NewGuid():N}");
        string launcherDir = Path.Combine(usbRoot, "PortableLauncher");
        try
        {
            Directory.CreateDirectory(launcherDir);
            File.Copy(Path.Combine(RepoRoot, "src", "LumaToolKit", "Defaults", "apps.json"), Path.Combine(launcherDir, "apps.json"));

            string exeFull = Path.Combine(usbRoot, relPathFromUsbRoot.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(exeFull)!);
            File.WriteAllBytes(exeFull, [0x4D, 0x5A, 0x00, 0x01]);

            var paths = new PortablePathService(launcherDir);
            var logger = new FileLoggerService(paths);
            AppEntry app = new AppsConfigService(paths, logger).Load().Config.Applications.Single(a => a.Id == appId);

            var avail = new AppAvailabilityService(paths);
            var inspected = avail.Inspect(app);

            Assert.Equal(exeFull, inspected.ResolvedPrimaryExecutable);
            Assert.True(inspected.IsPrimaryAvailable);
        }
        finally
        {
            if (Directory.Exists(usbRoot)) Directory.Delete(usbRoot, recursive: true);
        }
    }

    [Fact]
    public void Documentation_ContainsNoStale39Or41CatalogCounts_AndMatchesTemplates()
    {
        string[] docFiles =
        [
            "README.md",
            Path.Combine("docs", "ARCHITECTURE.md"),
            Path.Combine("docs", "ADD_CUSTOM_APPS.md"),
            Path.Combine("src", "LumaToolKit", "Defaults", "README.txt"),
            Path.Combine("usb-template", "PortableLauncher", "README.txt"),
            Path.Combine("usb-template", "Programs", "HOW_TO_ADD_APPS.txt")
        ];

        string[] forbiddenStalePhrases =
        [
            "39 путей",
            "39 путями",
            "39 программ",
            "39 папок",
            "39 встроенных путей",
            "41 запись",
            "41 записи"
        ];

        foreach (string rel in docFiles)
        {
            string full = Path.Combine(RepoRoot, rel);
            Assert.True(File.Exists(full), $"Expected doc missing: {rel}");
            string text = File.ReadAllText(full);
            foreach (string stale in forbiddenStalePhrases)
            {
                Assert.DoesNotContain(stale, text, StringComparison.OrdinalIgnoreCase);
            }
        }

        // Byte-sync check between Defaults/ and usb-template/PortableLauncher/
        foreach (string f in new[] { "apps.json", "profiles.json", "sources.json", "README.txt" })
        {
            byte[] a = File.ReadAllBytes(Path.Combine(RepoRoot, "src", "LumaToolKit", "Defaults", f));
            byte[] b = File.ReadAllBytes(Path.Combine(RepoRoot, "usb-template", "PortableLauncher", f));
            Assert.Equal(a, b);
        }
    }

    [Fact]
    public void ConfigMigrationAndSave_PreserveUnknownJsonExtensionDataAndCreateBackup()
    {
        string root = Path.Combine(Path.GetTempPath(), $"hasberd-ext-{Guid.NewGuid():N}");
        string launcherDir = Path.Combine(root, "PortableLauncher");
        try
        {
            Directory.CreateDirectory(launcherDir);
            var paths = new PortablePathService(launcherDir);
            var logger = new FileLoggerService(paths);

            // Legacy v1 apps.json containing unknown top-level and entry-level fields
            string v1Json = """
            {
              "customCatalogTag": "usb-lab-2026",
              "applications": [
                {
                  "name": "My Portable Tool",
                  "path": "../Programs/Shared/Utilities/MyTool/Portable/tool.exe",
                  "category": "Utilities",
                  "customOwner": "admin-team",
                  "customPriority": 42
                }
              ]
            }
            """;
            File.WriteAllText(paths.AppsConfigPath, v1Json);

            var appsSvc = new AppsConfigService(paths, logger);
            var loaded = appsSvc.Load();
            Assert.True(loaded.Success);
            Assert.True(loaded.WasMigrated);
            Assert.NotNull(loaded.BackupPath);
            Assert.True(File.Exists(loaded.BackupPath!));

            // Re-save and confirm custom unknown fields survive both migration and Save()
            Assert.True(appsSvc.Save(loaded.Config, out _));
            string savedApps = File.ReadAllText(paths.AppsConfigPath);
            Assert.Contains("customCatalogTag", savedApps);
            Assert.Contains("usb-lab-2026", savedApps);
            Assert.Contains("customOwner", savedApps);
            Assert.Contains("admin-team", savedApps);
            Assert.Contains("customPriority", savedApps);

            // SourcesService extension data preservation + HTTP rejection on save
            string srcJson = """
            {
              "schemaVersion": 2,
              "customSourceHeader": "keep-header",
              "sources": [
                {
                  "id": "demo",
                  "name": "Demo",
                  "officialWebsite": "https://example.org",
                  "directDownloadUrl": "http://insecure.example.org/app.exe",
                  "customMirrorNote": "internal-note"
                }
              ]
            }
            """;
            File.WriteAllText(paths.SourcesConfigPath, srcJson);
            var srcSvc = new SourcesService(paths, logger);
            var srcCfg = srcSvc.Load(out _);
            Assert.Equal(string.Empty, srcCfg.Sources[0].DirectDownloadUrl); // HTTP stripped
            Assert.True(srcSvc.Save(srcCfg, out _));
            string savedSrc = File.ReadAllText(paths.SourcesConfigPath);
            Assert.Contains("customSourceHeader", savedSrc);
            Assert.Contains("customMirrorNote", savedSrc);

            // SettingsService extension data preservation
            Directory.CreateDirectory(paths.DataDirectory);
            File.WriteAllText(paths.SettingsPath, """{"schemaVersion":2,"activeProfile":"Advanced","futureFlag":true}""");
            var settingsSvc = new SettingsService(paths, logger);
            var loadedSettings = settingsSvc.Load();
            Assert.True(settingsSvc.Save(loadedSettings, out _));
            Assert.Contains("futureFlag", File.ReadAllText(paths.SettingsPath));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void UsbPortability_HandlesMissingOptionalFoldersAndUnavailableExternalDrive()
    {
        string usbRoot = Path.Combine(Path.GetTempPath(), $"hasberd-port-{Guid.NewGuid():N}");
        string launcherDir = Path.Combine(usbRoot, "PortableLauncher");
        try
        {
            Directory.CreateDirectory(launcherDir);
            // Intentionally do NOT create Drivers/, Scripts/, Runtimes/, or user programs
            var paths = new PortablePathService(launcherDir);
            var logger = new FileLoggerService(paths);

            Assert.False(Directory.Exists(paths.ScriptsDirectory));

            // Pointing at a non-existent external root gracefully reports null free space without throwing
            string missingDrive = Path.Combine(usbRoot, "nonexistent-volume-z");
            paths.SetExternalStorageRoot(missingDrive);
            var missingEntry = new AppEntry
            {
                Id = "stardesk",
                Name = "StarDesk",
                ProgramType = "Installer",
                Path = "../Programs/Network/StarDesk",
                MainExecutable = "../Programs/Network/StarDesk/Installer/StarDeskSetup.exe"
            };
            var inspected = new AppAvailabilityService(paths).Inspect(missingEntry);
            Assert.False(inspected.IsPrimaryAvailable);

            // Reset to launcher USB root cleanly
            paths.SetExternalStorageRoot(null);
            Assert.Equal(Path.GetFullPath(usbRoot), Path.GetFullPath(paths.ActiveStorageRoot));
        }
        finally
        {
            if (Directory.Exists(usbRoot)) Directory.Delete(usbRoot, recursive: true);
        }
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "LumaToolKit.sln")))
            {
                return dir;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        throw new DirectoryNotFoundException("Could not locate LumaToolKit.sln from test base directory.");
    }
}

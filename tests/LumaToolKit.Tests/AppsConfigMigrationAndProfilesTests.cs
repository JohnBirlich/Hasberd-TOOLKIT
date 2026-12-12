using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

/// <summary>
/// Covers scenarios 1, 2, and 3:
/// - Loading legacy v1.0.0 apps.json
/// - Safe automatic backup to Data/Backups/ & migration to schemaVersion 2 preserving all records
/// - Filtering Shared / Basic / Advanced without duplicating Shared apps
/// </summary>
public sealed class AppsConfigMigrationAndProfilesTests : IDisposable
{
    private readonly string _tempUsb;
    private readonly PortablePathService _paths;
    private readonly FileLoggerService _logger;
    private readonly AppsConfigService _appsService;

    public AppsConfigMigrationAndProfilesTests()
    {
        _tempUsb = Path.Combine(Path.GetTempPath(), $"hasberd-mig-test-{Guid.NewGuid():N}");
        string launcher = Path.Combine(_tempUsb, "PortableLauncher");
        Directory.CreateDirectory(launcher);
        _paths = new PortablePathService(launcher);
        _logger = new FileLoggerService(_paths);
        _appsService = new AppsConfigService(_paths, _logger);
    }

    [Fact]
    public void Load_MigratesLegacyV1AppsJsonWithAutomaticBackupAndPreservesAllEntries()
    {
        const string legacyJson = """
        {
          "applications": [
            {
              "name": "7-Zip Portable",
              "description": "Старый архиватор из v1",
              "category": "Archives",
              "path": "..\\Programs\\Archives\\7-Zip\\7zFM.exe",
              "arguments": "-y",
              "runAsAdmin": false
            },
            {
              "name": "CPU-Z",
              "description": "Сенсоры процессора",
              "category": "Diagnostics",
              "path": "../Programs/Diagnostics/CPU-Z/cpuz_x64.exe",
              "arguments": "",
              "runAsAdmin": true
            }
          ]
        }
        """;

        File.WriteAllText(_paths.AppsConfigPath, legacyJson);

        ConfigLoadResult result = _appsService.Load();

        Assert.True(result.Success);
        Assert.True(result.WasMigrated);
        Assert.Equal(1, result.MigratedFromVersion);
        Assert.False(result.WasCorrupted);
        Assert.NotNull(result.BackupPath);
        Assert.True(File.Exists(result.BackupPath));
        Assert.StartsWith(_paths.BackupsDirectory, result.BackupPath, StringComparison.OrdinalIgnoreCase);

        // Original backup retains raw v1 content
        string backupRaw = File.ReadAllText(result.BackupPath!);
        Assert.Contains("Старый архиватор из v1", backupRaw);
        Assert.DoesNotContain("\"schemaVersion\"", backupRaw);

        // Migrated entries preserve all data & default to both Basic & Advanced
        Assert.Equal(AppsConfig.CurrentSchemaVersion, result.Config.SchemaVersion);
        Assert.Equal(2, result.Config.Applications.Count);

        AppEntry first = result.Config.Applications[0];
        Assert.False(string.IsNullOrWhiteSpace(first.Id));
        Assert.Equal("7-Zip Portable", first.Name);
        Assert.Equal("../Programs/Archives/7-Zip/7zFM.exe", first.Path);
        Assert.Equal("../Programs/Archives/7-Zip/7zFM.exe", first.MainExecutable);
        Assert.Equal("-y", first.Arguments);
        Assert.True(first.IsShared);
        Assert.True(first.BelongsToProfile(ProfileKeys.Basic));
        Assert.True(first.BelongsToProfile(ProfileKeys.Advanced));

        AppEntry second = result.Config.Applications[1];
        Assert.True(second.RunAsAdmin);
        Assert.NotEqual(first.Id, second.Id);

        // Reloading after migration should NOT re-migrate
        ConfigLoadResult secondLoad = _appsService.Load();
        Assert.True(secondLoad.Success);
        Assert.False(secondLoad.WasMigrated);
        Assert.Equal(2, secondLoad.Config.Applications.Count);
    }

    [Fact]
    public void ProfileFiltering_ShowsSharedOnce_AndAdvancedIncludesBasic()
    {
        var entries = new[]
        {
            new AppEntry { Id = "telegram", Name = "Telegram", Profiles = ["Basic", "Advanced"], Path = "../Programs/Shared/Network/Telegram" },
            new AppEntry { Id = "winrar", Name = "WinRAR", Profiles = ["Basic"], Path = "../Programs/Basic/Archives/WinRAR" },
            new AppEntry { Id = "vc-runtimes", Name = "Visual C++ Runtimes", Profiles = ["Basic"], IsRuntime = true, Path = "../Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025" },
            new AppEntry { Id = "vscode", Name = "VS Code", Profiles = ["Advanced"], Path = "../Programs/Advanced/Development/VSCode" },
            new AppEntry { Id = "rufus", Name = "Rufus", Profiles = ["Advanced"], Path = "../Programs/Advanced/Utilities/Rufus" }
        };

        var basicApps = entries.Where(e => e.BelongsToProfile(ProfileKeys.Basic)).ToList();
        var advancedApps = entries.Where(e => e.BelongsToProfile(ProfileKeys.Advanced)).ToList();

        Assert.Equal(["telegram", "winrar", "vc-runtimes"], basicApps.Select(a => a.Id));
        // Advanced includes Basic (product decision): basic-tagged apps are also visible in Advanced.
        Assert.Equal(["telegram", "winrar", "vc-runtimes", "vscode", "rufus"], advancedApps.Select(a => a.Id));

        // Shared item is referenced once (single source of truth)
        Assert.Single(entries, e => e.Id == "telegram");
        Assert.True(entries[0].IsShared);
        Assert.False(entries[1].IsShared);
        Assert.False(entries[3].IsShared);
    }

    [Fact]
    public void ProfilesService_CreatesAndLoadsValidBasicAndAdvancedDefinitions()
    {
        var service = new ProfilesService(_paths, _logger);
        ProfilesConfig config = service.Load();

        Assert.True(File.Exists(_paths.ProfilesConfigPath));
        Assert.Equal(ProfileKeys.Basic, config.DefaultProfile);
        Assert.Equal(2, config.Profiles.Count);
        Assert.Contains(config.Profiles, p => p.Key == ProfileKeys.Basic && p.IncludeVisualCppRuntimes);
        Assert.Contains(config.Profiles, p => p.Key == ProfileKeys.Advanced);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempUsb))
        {
            Directory.Delete(_tempUsb, recursive: true);
        }
    }
}

using System.Text.Json;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PortablePathService _paths;
    private readonly SettingsService _service;

    public SettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"hasberd-settings-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _paths = new PortablePathService(_tempDir);
        var logger = new FileLoggerService(_paths);
        _service = new SettingsService(_paths, logger);
    }

    [Fact]
    public void Load_CreatesDefaultSettingsInsideDataFolder()
    {
        LauncherSettings loaded = _service.Load();

        Assert.True(File.Exists(_paths.SettingsPath));
        Assert.Equal("All", loaded.SelectedCategory);
        Assert.True(loaded.SortAscending);
        Assert.Equal("Cards", loaded.ViewMode);
        Assert.False(loaded.MinimizeToTrayOnClose);
        Assert.False(loaded.AutoCheckDrivesForPrograms);
        Assert.False(loaded.AutoCreateMissingSubfolders);
    }

    [Fact]
    public void Load_DisablesLegacyAutomaticDriveScanAndProgramsFolderCreationFlags()
    {
        Directory.CreateDirectory(_paths.DataDirectory);
        File.WriteAllText(_paths.SettingsPath, "{\"autoCheckDrivesForPrograms\":true,\"autoCreateMissingSubfolders\":true}");

        LauncherSettings loaded = _service.Load();

        Assert.False(loaded.AutoCheckDrivesForPrograms);
        Assert.False(loaded.AutoCreateMissingSubfolders);
        Assert.True(_service.Save(loaded, out string? error));
        Assert.Null(error);

        using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(_paths.SettingsPath));
        Assert.False(saved.RootElement.GetProperty("autoCheckDrivesForPrograms").GetBoolean());
        Assert.False(saved.RootElement.GetProperty("autoCreateMissingSubfolders").GetBoolean());
    }

    [Fact]
    public void Save_ClampsOutOfRangeValuesAndNormalizesCategory()
    {
        var settings = new LauncherSettings
        {
            SelectedCategory = "diagnostics",
            SortAscending = false,
            ViewMode = "list",
            UsbRefreshIntervalSeconds = 9999,
            LogRetentionDays = 0,
            WindowWidth = 100,
            WindowHeight = 99999,
            WindowLeft = double.NaN,
            MinimizeToTrayOnLaunch = true
        };

        bool ok = _service.Save(settings, out string? error);
        Assert.True(ok);
        Assert.Null(error);

        LauncherSettings reloaded = _service.Load();
        Assert.Equal("Diagnostics", reloaded.SelectedCategory);
        Assert.False(reloaded.SortAscending);
        Assert.Equal("List", reloaded.ViewMode);
        Assert.Equal(120, reloaded.UsbRefreshIntervalSeconds);
        Assert.Equal(1, reloaded.LogRetentionDays);
        Assert.Equal(940, reloaded.WindowWidth);
        Assert.Equal(2160, reloaded.WindowHeight);
        Assert.Null(reloaded.WindowLeft);
        Assert.True(reloaded.MinimizeToTrayOnLaunch);
    }

    [Theory]
    [InlineData("Cherry", "Cherry")]
    [InlineData("MacOSDark", "MacOSDark")]
    [InlineData("MacOSAuto", "MacOSAuto")]
    public void NormalizeTheme_PreservesEverySelectableTheme(string input, string expected)
    {
        Assert.Equal(expected, LauncherSettings.NormalizeTheme(input));
    }

    [Fact]
    public void Load_FallsBackToDefaultsOnCorruptedJson()
    {
        Directory.CreateDirectory(_paths.DataDirectory);
        File.WriteAllText(_paths.SettingsPath, "not-valid-json");

        LauncherSettings loaded = _service.Load();
        Assert.Equal("All", loaded.SelectedCategory);
        Assert.Equal(10, loaded.UsbRefreshIntervalSeconds);
    }

    [Fact]
    public void SaveAndLoad_IsolatesPerProfileStateAndFolderOverrides()
    {
        var settings = new LauncherSettings
        {
            ActiveProfile = ProfileKeys.Advanced,
            PreferSilentInstall = true,
            AllowAlternativeSources = false,
            Language = "en-US",
            SelectedStorageRoot = Path.Combine(_tempDir, "ChosenDrive"),
            FolderPaths = new FolderPathOverrides
            {
                Programs = "Apps"
            }
        };

        var basic = settings.GetOrCreateProfileState(ProfileKeys.Basic);
        basic.SelectedCategory = "Archives";
        basic.ViewMode = nameof(CatalogViewMode.Cards);
        basic.SelectedBrowserIds = ["browser-firefox"];
        basic.SelectedInstallAppIds = ["winrar", "happ"];
        basic.IncludeVcRuntimesInInstall = true;

        var advanced = settings.GetOrCreateProfileState(ProfileKeys.Advanced);
        advanced.SelectedCategory = "Diagnostics";
        advanced.ViewMode = nameof(CatalogViewMode.List);
        advanced.SelectedBrowserIds = ["browser-brave", "browser-tor"];
        advanced.SelectedInstallAppIds = ["vscode", "filezilla"];
        advanced.IncludeVcRuntimesInInstall = false;

        Assert.True(_service.Save(settings, out string? error));
        Assert.Null(error);

        LauncherSettings reloaded = _service.Load();
        Assert.Equal(2, reloaded.SchemaVersion);
        Assert.Equal(ProfileKeys.Advanced, reloaded.ActiveProfile);
        Assert.True(reloaded.PreferSilentInstall);
        Assert.False(reloaded.AllowAlternativeSources);
        Assert.Equal("en-US", reloaded.Language);
        Assert.Equal(Path.Combine(_tempDir, "ChosenDrive"), reloaded.SelectedStorageRoot);
        Assert.Equal("Apps", reloaded.FolderPaths.Programs);

        var rBasic = reloaded.GetOrCreateProfileState(ProfileKeys.Basic);
        var rAdv = reloaded.GetOrCreateProfileState(ProfileKeys.Advanced);

        Assert.Equal("Archives", rBasic.SelectedCategory);
        Assert.Equal("Cards", rBasic.ViewMode);
        Assert.Equal(["browser-firefox"], rBasic.SelectedBrowserIds);
        Assert.Equal(["winrar", "happ"], rBasic.SelectedInstallAppIds);
        Assert.True(rBasic.IncludeVcRuntimesInInstall);

        Assert.Equal("Diagnostics", rAdv.SelectedCategory);
        Assert.Equal("List", rAdv.ViewMode);
        Assert.Equal(["browser-brave", "browser-tor"], rAdv.SelectedBrowserIds);
        Assert.Equal(["vscode", "filezilla"], rAdv.SelectedInstallAppIds);
        Assert.False(rAdv.IncludeVcRuntimesInInstall);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}

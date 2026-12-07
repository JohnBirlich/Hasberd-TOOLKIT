using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using Xunit;

namespace HasberdLauncher.Tests;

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

    [Fact]
    public void Load_FallsBackToDefaultsOnCorruptedJson()
    {
        Directory.CreateDirectory(_paths.DataDirectory);
        File.WriteAllText(_paths.SettingsPath, "not-valid-json");

        LauncherSettings loaded = _service.Load();
        Assert.Equal("All", loaded.SelectedCategory);
        Assert.Equal(10, loaded.UsbRefreshIntervalSeconds);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}

using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using Xunit;

namespace HasberdLauncher.Tests;

public sealed class AppsConfigServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PortablePathService _paths;
    private readonly FileLoggerService _logger;
    private readonly AppsConfigService _service;

    public AppsConfigServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"hasberd-cfg-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _paths = new PortablePathService(_tempDir);
        _logger = new FileLoggerService(_paths);
        _service = new AppsConfigService(_paths, _logger);
    }

    [Fact]
    public void Load_CreatesEmptyConfigWhenMissing()
    {
        ConfigLoadResult result = _service.Load();

        Assert.True(result.Success);
        Assert.True(result.WasCreated);
        Assert.False(result.WasCorrupted);
        Assert.Empty(result.Config.Applications);
        Assert.True(File.Exists(_paths.AppsConfigPath));
    }

    [Fact]
    public void SaveAndLoad_PreservesReadableCyrillicAndNormalizesPaths()
    {
        var config = new AppsConfig
        {
            Applications =
            [
                new AppEntry
                {
                    Name = "7-Zip",
                    Description = "Архиватор",
                    Category = "archives",
                    Path = "..\\Programs\\Archives\\7-Zip\\7zFM.exe",
                    Arguments = "-t7z",
                    RunAsAdmin = false
                },
                new AppEntry
                {
                    Name = "CPU-Z",
                    Description = "Диагностика оборудования",
                    Category = "Diagnostics",
                    Path = "../Programs/Diagnostics/CPU-Z/cpuz_x64.exe",
                    Arguments = "",
                    RunAsAdmin = true
                }
            ]
        };

        bool saved = _service.Save(config, out string? error);
        Assert.True(saved);
        Assert.Null(error);

        string rawJson = File.ReadAllText(_paths.AppsConfigPath);
        Assert.Contains("Архиватор", rawJson);
        Assert.Contains("Диагностика оборудования", rawJson);
        Assert.DoesNotContain("\\u0410", rawJson);

        ConfigLoadResult loaded = _service.Load();
        Assert.True(loaded.Success);
        Assert.Equal(2, loaded.Config.Applications.Count);
        Assert.Equal("Archives", loaded.Config.Applications[0].Category);
        Assert.Equal("../Programs/Archives/7-Zip/7zFM.exe", loaded.Config.Applications[0].Path);
        Assert.Equal("-t7z", loaded.Config.Applications[0].Arguments);
        Assert.False(loaded.Config.Applications[0].RunAsAdmin);
        Assert.True(loaded.Config.Applications[1].RunAsAdmin);
    }

    [Fact]
    public void Load_SkipsInvalidEntriesAndToleratesTrailingCommas()
    {
        File.WriteAllText(_paths.AppsConfigPath, """
        {
          // Ручной комментарий пользователя
          "applications": [
            {
              "name": "",
              "description": "Без имени",
              "category": "UnknownCategory",
              "path": "../Programs/Other/MyTool.exe",
            },
            {
              "name": "Broken",
              "path": "   "
            },
          ]
        }
        """);

        ConfigLoadResult result = _service.Load();

        Assert.True(result.Success);
        Assert.Equal(1, result.SkippedInvalidEntries);
        Assert.Single(result.Config.Applications);
        Assert.Equal("MyTool", result.Config.Applications[0].Name);
        Assert.Equal("Other", result.Config.Applications[0].Category);
    }

    [Fact]
    public void Load_CorruptedJsonCreatesBackupAndDoesNotCrash()
    {
        File.WriteAllText(_paths.AppsConfigPath, "{ invalid json !!!");

        ConfigLoadResult result = _service.Load();

        Assert.False(result.Success);
        Assert.True(result.WasCorrupted);
        Assert.NotNull(result.BackupPath);
        Assert.True(File.Exists(result.BackupPath));
        Assert.Empty(result.Config.Applications);
        Assert.True(_logger.SessionErrorCount >= 1);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}

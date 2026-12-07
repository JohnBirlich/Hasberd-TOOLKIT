using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using Xunit;

namespace HasberdLauncher.Tests;

public sealed class FileLoggerServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PortablePathService _paths;
    private readonly FileLoggerService _logger;

    public FileLoggerServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"hasberd-log-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _paths = new PortablePathService(_tempDir);
        _logger = new FileLoggerService(_paths);
    }

    [Fact]
    public void WritesAndParsesStructuredDailyEntriesAndTracksErrors()
    {
        _logger.Info("App", "Старт лаунчера");
        _logger.Warn("Launcher", "Файл отсутствует");
        _logger.Error("Config", "Сбой чтения", new InvalidOperationException("Тестовое исключение"));

        Assert.Equal(1, _logger.SessionErrorCount);

        var files = _logger.GetLogFiles();
        Assert.Single(files);

        var entries = _logger.ReadEntries(files[0]);
        Assert.Equal(3, entries.Count);
        Assert.Equal(LogLevel.Info, entries[0].Level);
        Assert.Equal("App", entries[0].Source);
        Assert.Equal(LogLevel.Warning, entries[1].Level);
        Assert.Equal(LogLevel.Error, entries[2].Level);
        Assert.Contains("InvalidOperationException", entries[2].Message);

        _logger.ResetSessionErrorCount();
        Assert.Equal(0, _logger.SessionErrorCount);
    }

    [Fact]
    public void CleanupOldLogs_DeletesOnlyExpiredDailyFiles()
    {
        Directory.CreateDirectory(_paths.LogsDirectory);
        string oldFile = Path.Combine(_paths.LogsDirectory, $"launcher-{DateTime.Now.AddDays(-30):yyyy-MM-dd}.log");
        string recentFile = Path.Combine(_paths.LogsDirectory, $"launcher-{DateTime.Now.AddDays(-2):yyyy-MM-dd}.log");
        File.WriteAllText(oldFile, "old");
        File.WriteAllText(recentFile, "recent");

        int removed = _logger.CleanupOldLogs(14);

        Assert.Equal(1, removed);
        Assert.False(File.Exists(oldFile));
        Assert.True(File.Exists(recentFile));
    }

    [Fact]
    public void ClearLogFile_EmptiesTargetLog()
    {
        _logger.Info("Test", "Строка для удаления");
        string file = _logger.GetLogFiles()[0];

        Assert.True(_logger.ClearLogFile(file));
        Assert.Empty(_logger.ReadEntries(file));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}

using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class DriveMonitorServiceTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"luma-drive-monitor-{Guid.NewGuid():N}");
    private readonly string _launcherDirectory;

    public DriveMonitorServiceTests()
    {
        _launcherDirectory = Path.Combine(_tempRoot, "USB", "PortableLauncher");
        Directory.CreateDirectory(_launcherDirectory);
    }

    [Fact]
    public void GetStatus_ReflectsActiveStorageRootUnavailableAndAvailableAgain()
    {
        var paths = new PortablePathService(_launcherDirectory);
        var service = new DriveMonitorService(paths, new FileLoggerService(paths));

        DriveStatusInfo connected = service.GetStatus();
        Assert.True(connected.IsAvailable);

        string activeRoot = paths.ActiveStorageRoot;
        Directory.Delete(activeRoot, recursive: true);
        DriveStatusInfo disconnected = service.GetStatus();
        Assert.False(disconnected.IsAvailable);
        Assert.Equal("Накопитель недоступен", disconnected.StatusText);

        Directory.CreateDirectory(_launcherDirectory);
        DriveStatusInfo reconnected = service.GetStatus();
        Assert.True(reconnected.IsAvailable);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }
}

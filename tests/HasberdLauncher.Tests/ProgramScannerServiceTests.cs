using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using Xunit;

namespace HasberdLauncher.Tests;

public sealed class ProgramScannerServiceTests : IDisposable
{
    private readonly string _usbRoot;
    private readonly PortablePathService _paths;

    public ProgramScannerServiceTests()
    {
        _usbRoot = Path.Combine(Path.GetTempPath(), $"hasberd-scan-test-{Guid.NewGuid():N}");
        string launcherDir = Path.Combine(_usbRoot, "PortableLauncher");
        Directory.CreateDirectory(launcherDir);
        _paths = new PortablePathService(launcherDir);
    }

    [Fact]
    public void ScanProgramsDirectory_FindsNewExesAndSkipsRegisteredAndHelpers()
    {
        string sevenZipDir = Path.Combine(_paths.ProgramsDirectory, "Archives", "7-Zip");
        string cpuzDir = Path.Combine(_paths.ProgramsDirectory, "Diagnostics", "CPU-Z");
        string cacheDir = Path.Combine(_paths.ProgramsDirectory, "Browsers", "Firefox", "cache");

        Directory.CreateDirectory(sevenZipDir);
        Directory.CreateDirectory(cpuzDir);
        Directory.CreateDirectory(cacheDir);

        File.WriteAllBytes(Path.Combine(sevenZipDir, "7zFM.exe"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(sevenZipDir, "uninstall.exe"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(cpuzDir, "cpuz_x64.exe"), [1, 2, 3, 4]);
        File.WriteAllBytes(Path.Combine(cacheDir, "cached.exe"), [1, 2]);

        var existing = new[]
        {
            new AppEntry
            {
                Name = "7-Zip",
                Category = "Archives",
                Path = "../Programs/Archives/7-Zip/7zFM.exe"
            }
        };

        var scanner = new ProgramScannerService(_paths);
        var discovered = scanner.ScanProgramsDirectory(existing);

        Assert.Single(discovered);
        Assert.Equal("Diagnostics", discovered[0].SuggestedCategory);
        Assert.Equal("../Programs/Diagnostics/CPU-Z/cpuz_x64.exe", discovered[0].RelativePath);
        Assert.Equal(4, discovered[0].FileSizeBytes);
    }

    [Fact]
    public void ScanProgramsDirectory_ReturnsEmptyWhenFolderMissing()
    {
        var scanner = new ProgramScannerService(_paths);
        Assert.Empty(scanner.ScanProgramsDirectory([]));
    }

    public void Dispose()
    {
        if (Directory.Exists(_usbRoot))
        {
            Directory.Delete(_usbRoot, recursive: true);
        }
    }
}

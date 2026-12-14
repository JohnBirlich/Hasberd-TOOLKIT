using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class PortablePathServiceTests : IDisposable
{
    private readonly string _tempUsbRoot;
    private readonly string _launcherDir;

    public PortablePathServiceTests()
    {
        _tempUsbRoot = Path.Combine(Path.GetTempPath(), $"hasberd-path-test-{Guid.NewGuid():N}");
        _launcherDir = Path.Combine(_tempUsbRoot, "PortableLauncher");
        Directory.CreateDirectory(_launcherDir);
    }

    [Fact]
    public void InitializesExpectedSiblingAndDataPaths()
    {
        var service = new PortablePathService(_launcherDir);

        Assert.Equal(_launcherDir, service.BaseDirectory);
        Assert.Equal(_tempUsbRoot, service.UsbContainerDirectory);
        Assert.Equal(Path.Combine(_launcherDir, "apps.json"), service.AppsConfigPath);
        Assert.Equal(Path.Combine(_launcherDir, "Data", "Settings.json"), service.SettingsPath);
        Assert.Equal(Path.Combine(_launcherDir, "Data", "Logs"), service.LogsDirectory);
        Assert.Equal(Path.Combine(_tempUsbRoot, "Programs"), service.ProgramsDirectory);
    }

    [Theory]
    [InlineData("../Programs/Archives/7-Zip/7zFM.exe")]
    [InlineData("..\\Programs\\Archives\\7-Zip\\7zFM.exe")]
    [InlineData("  \"../Programs/Archives/7-Zip/7zFM.exe\"  ")]
    public void TryResolvePath_NormalizesForwardAndBackSlashes(string raw)
    {
        var service = new PortablePathService(_launcherDir);
        string? resolved = service.TryResolvePath(raw);

        string expected = Path.Combine(_tempUsbRoot, "Programs", "Archives", "7-Zip", "7zFM.exe");
        Assert.Equal(expected, resolved);
    }

    [Fact]
    public void ToPortablePath_ReturnsForwardSlashRelativePathWithUnicodeAndSpaces()
    {
        var service = new PortablePathService(_launcherDir);
        string exeFull = Path.Combine(_tempUsbRoot, "Programs", "Utilities", "Моя Утилита", "App 64.exe");

        (string portable, bool isPortable) = service.ToPortablePath(exeFull);

        Assert.True(isPortable);
        Assert.Equal("../Programs/Utilities/Моя Утилита/App 64.exe", portable);
        Assert.Equal(exeFull, service.TryResolvePath(portable));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\0path.exe")]
    public void TryResolvePath_ReturnsNullForInvalidOrBlankInput(string? invalid)
    {
        var service = new PortablePathService(_launcherDir);
        Assert.Null(service.TryResolvePath(invalid));
    }

    [Fact]
    public void RelativePathsStayValidWhenLauncherFolderMoves()
    {
        string movedRoot = Path.Combine(Path.GetTempPath(), $"hasberd-moved-{Guid.NewGuid():N}");
        try
        {
            string movedLauncher = Path.Combine(movedRoot, "PortableLauncher");
            Directory.CreateDirectory(movedLauncher);

            var serviceA = new PortablePathService(_launcherDir);
            string originalExe = Path.Combine(_tempUsbRoot, "Programs", "Diagnostics", "CPU-Z", "cpuz_x64.exe");
            (string storedRelative, bool isPortable) = serviceA.ToPortablePath(originalExe);
            Assert.True(isPortable);

            var serviceB = new PortablePathService(movedLauncher);
            string? resolvedOnNewMount = serviceB.TryResolvePath(storedRelative);
            string expectedOnNewMount = Path.Combine(movedRoot, "Programs", "Diagnostics", "CPU-Z", "cpuz_x64.exe");
            Assert.Equal(expectedOnNewMount, resolvedOnNewMount);
        }
        finally
        {
            if (Directory.Exists(movedRoot))
            {
                Directory.Delete(movedRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void GetExpectedUsbRelativeFolders_ContainsFlatProgramsRuntimesAndScriptsHierarchy_WithoutProfileFolders()
    {
        var service = new PortablePathService(_launcherDir);
        var folders = service.GetExpectedUsbRelativeFolders();

        // Flat common Programs catalog (no physical Shared/Basic/Advanced profile folders).
        Assert.Contains("Programs/Browsers", folders);
        Assert.DoesNotContain("Programs/Utilities", folders);
        Assert.Contains("Programs/Browsers/Tor", folders);
        Assert.DoesNotContain("Programs/Browsers/Tor/Portable", folders);
        Assert.Contains("Programs/Network", folders);
        Assert.Contains("Programs/Archives", folders);
        Assert.Contains("Programs/Development", folders);
        Assert.Contains("Programs/Diagnostics", folders);
        Assert.Contains("Programs/Multimedia", folders);
        Assert.Contains("Programs/BootTools", folders);
        Assert.Contains("Programs/Browsers/Firefox/Installer", folders);
        Assert.Contains("Programs/BootTools/Ventoy/Portable", folders);
        Assert.Contains("Programs/BootTools/Rufus/Portable", folders);

        Assert.DoesNotContain("Programs/Shared", folders);
        Assert.DoesNotContain("Programs/Basic", folders);
        Assert.DoesNotContain("Programs/Advanced", folders);
        Assert.DoesNotContain("Programs/Shared/Browsers", folders);
        Assert.DoesNotContain("Programs/Basic/Utilities", folders);
        Assert.DoesNotContain("Programs/Advanced/Utilities", folders);

        Assert.Contains("Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025", folders);
        Assert.DoesNotContain(folders, path => path.StartsWith("Drivers/", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Programs/AudioProduction", folders);
        Assert.DoesNotContain("Drivers/WiFi", folders);
        Assert.DoesNotContain("Drivers/Bluetooth", folders);
        Assert.DoesNotContain("Drivers/Chipset", folders);
        Assert.DoesNotContain("Drivers/Audio", folders);
        Assert.DoesNotContain("Drivers/GPU", folders);
        Assert.DoesNotContain("Drivers/Other", folders);
        Assert.Contains("Scripts", folders);
    }

    [Fact]
    public void SupportsConfigurableRelativeFolderOverridesWithoutTraversal()
    {
        var overrides = new LumaToolKit.Core.Models.FolderPathOverrides
        {
            Programs = "CustomApps",
            Runtimes = "CustomRuntimes",
            VcRuntimesSubfolder = "VC2025",
            Scripts = "../escape-attempt"
        };

        var service = new PortablePathService(_launcherDir, overrides);

        Assert.Equal(Path.Combine(_tempUsbRoot, "CustomApps"), service.ProgramsDirectory);
        Assert.Equal(Path.Combine(_tempUsbRoot, "CustomRuntimes", "VC2025"), service.VcRuntimesDirectory);
        Assert.Equal(Path.Combine(_tempUsbRoot, "Scripts"), service.ScriptsDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempUsbRoot))
        {
            Directory.Delete(_tempUsbRoot, recursive: true);
        }
    }
}

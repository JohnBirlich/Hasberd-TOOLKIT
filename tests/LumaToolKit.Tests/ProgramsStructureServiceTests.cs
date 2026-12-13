using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class ProgramsStructureServiceTests : IDisposable
{
    private readonly string _tempRoot;

    public ProgramsStructureServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"hasberd_struct_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); } catch { /* ignore */ }
    }

    [Fact]
    public void AuditAllDrives_ScansOnlyRemovableUsbDrives_AndPreservesFiles()
    {
        string fixedDrive = Path.Combine(_tempRoot, "FixedC");
        string usbWithPrograms = Path.Combine(_tempRoot, "UsbE");
        string usbLauncher = Path.Combine(_tempRoot, "UsbG");
        string launcherDir = Path.Combine(usbLauncher, "PortableLauncher");

        // Fixed/local drive has Programs, but must be ignored (USB-flash-only rule).
        // Legacy profile-based layout is preserved as-is (compat, no moves/copies).
        Directory.CreateDirectory(Path.Combine(fixedDrive, "Programs", "Shared", "Other", "Steam", "Installer"));
        string fixedMarker = Path.Combine(fixedDrive, "Programs", "Shared", "Other", "Steam", "Installer", "SteamSetup.exe");
        File.WriteAllText(fixedMarker, "ORIGINAL_STEAM_MARKER");

        // Removable USB drive with existing Programs should be audited.
        Directory.CreateDirectory(Path.Combine(usbWithPrograms, "Programs", "Shared", "Other", "Steam", "Installer"));
        string usbMarker = Path.Combine(usbWithPrograms, "Programs", "Shared", "Other", "Steam", "Installer", "SteamSetup.exe");
        File.WriteAllText(usbMarker, "USB_ORIGINAL");

        // Removable USB launcher drive without Programs should NOT be auto-created by audit.
        Directory.CreateDirectory(launcherDir);

        var fakeEnumerator = new FakeDriveEnumerator(
        [
            new DetectedDriveInfo(fixedDrive, "System", "Локальный диск", "NTFS", 100_000_000_000, 500_000_000_000, true, false, false),
            new DetectedDriveInfo(usbWithPrograms, "USBApps", "USB / Съёмный", "exFAT", 50_000_000_000, 64_000_000_000, true, false, true),
            new DetectedDriveInfo(usbLauncher, "Ventoy", "USB / Съёмный", "exFAT", 30_000_000_000, 64_000_000_000, true, true, true)
        ]);

        var paths = new PortablePathService(launcherDir);
        paths.EnsureLauncherDataDirectories();
        var logger = new FileLoggerService(paths);
        var service = new ProgramsStructureService(paths, logger, fakeEnumerator);

        var customApp = new AppEntry
        {
            Id = "my-custom-tool",
            Name = "MyCustomTool",
            Category = "Utilities",
            Profiles = [ProfileKeys.Advanced],
            ProgramType = nameof(ProgramType.Portable),
            Path = "../Programs/Utilities/MyCustomTool/Portable/MyCustomTool.exe"
        };

        AllDrivesAuditSummary summary = service.AuditAllDrives(
            apps: [customApp],
            autoCreateMissingOnExistingPrograms: true,
            includeLauncherRootEvenIfMissing: false,
            createGuideFile: true);

        // Only the removable USB drive that already had Programs/ is audited.
        Assert.Equal(1, summary.DrivesWithProgramsCount);
        Assert.True(summary.TotalCreatedFolders > 35);
        Assert.Equal(0, summary.TotalMissingAfter);

        // Fixed drive is ignored: no new folders/files created there.
        Assert.Equal("ORIGINAL_STEAM_MARKER", File.ReadAllText(fixedMarker));
        Assert.False(Directory.Exists(Path.Combine(fixedDrive, "Scripts")));

        // Removable USB drive got flat canonical hierarchy + custom app folder + guide.
        Assert.True(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Browsers", "Firefox", "Installer")));
        Assert.True(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Network", "Telegram", "Portable")));
        Assert.True(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Archives", "WinRAR", "Installer")));
        Assert.True(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Utilities", "Rufus", "Portable")));
        Assert.True(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Diagnostics", "HWiNFO", "Portable")));
        Assert.True(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Development", "VSCode", "Installer")));
        Assert.True(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Utilities", "MyCustomTool", "Portable")));
        Assert.True(Directory.Exists(Path.Combine(usbWithPrograms, "Runtimes", "Visual-C-Runtimes-All-in-One-Jul-2025")));
        Assert.False(Directory.Exists(Path.Combine(usbWithPrograms, "Drivers")));
        Assert.True(Directory.Exists(Path.Combine(usbWithPrograms, "Scripts")));
        Assert.True(File.Exists(Path.Combine(usbWithPrograms, "Programs", "HOW_TO_ADD_APPS.txt")));

        // No physical profile folders are created by the flat-layout audit.
        Assert.False(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Shared")));
        Assert.False(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Basic")));
        Assert.False(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Advanced")));

        // Existing user file in legacy location is completely untouched (compat, no moves).
        Assert.Equal("USB_ORIGINAL", File.ReadAllText(usbMarker));

        // Launcher removable USB did NOT have Programs/ before, so it MUST NOT be created automatically
        Assert.False(Directory.Exists(Path.Combine(usbLauncher, "Programs")));
    }

    [Fact]
    public void EnsureGuideFile_DoesNotOverwriteExistingUserEditsByDefault()
    {
        string drive = Path.Combine(_tempRoot, "DriveGuide");
        string launcherDir = Path.Combine(drive, "PortableLauncher");
        Directory.CreateDirectory(Path.Combine(drive, "Programs"));
        Directory.CreateDirectory(launcherDir);

        string guidePath = Path.Combine(drive, "Programs", "HOW_TO_ADD_APPS.txt");
        File.WriteAllText(guidePath, "CUSTOM USER NOTES");

        var paths = new PortablePathService(launcherDir);
        var logger = new FileLoggerService(paths);
        var service = new ProgramsStructureService(paths, logger);

        string? result = service.EnsureGuideFile(drive, overwrite: false);
        Assert.Equal(guidePath, result);
        Assert.Equal("CUSTOM USER NOTES", File.ReadAllText(guidePath));
    }

    [Fact]
    public void PortablePathService_ExternalStorageRoot_MapsRelativePathsWithoutAbsoluteLetters()
    {
        string usbRoot = Path.Combine(_tempRoot, "UsbG");
        string launcherDir = Path.Combine(usbRoot, "PortableLauncher");
        string extRoot = Path.Combine(_tempRoot, "LocalC");
        Directory.CreateDirectory(launcherDir);
        Directory.CreateDirectory(Path.Combine(extRoot, "Programs", "Shared", "Other", "Steam", "Installer"));

        var paths = new PortablePathService(launcherDir);
        Assert.False(paths.IsUsingExternalStorageRoot);

        paths.SetExternalStorageRoot(extRoot);
        Assert.True(paths.IsUsingExternalStorageRoot);
        Assert.Equal(Path.Combine(extRoot, "Programs"), paths.ProgramsDirectory);

        // Resolving ../Programs/... points into external root
        string? resolved = paths.TryResolvePath("../Programs/Shared/Other/Steam/Installer/SteamSetup.exe");
        string expectedAbs = Path.Combine(extRoot, "Programs", "Shared", "Other", "Steam", "Installer", "SteamSetup.exe");
        Assert.Equal(expectedAbs, resolved);

        // Converting absolute path inside external root back to portable path stays 100% relative!
        var (portable, isPortable) = paths.ToPortablePath(expectedAbs);
        Assert.True(isPortable);
        Assert.Equal("../Programs/Shared/Other/Steam/Installer/SteamSetup.exe", portable);

        // Reset returns back to USB root
        paths.SetExternalStorageRoot(null);
        Assert.False(paths.IsUsingExternalStorageRoot);
        Assert.Equal(Path.Combine(usbRoot, "Programs"), paths.ProgramsDirectory);
    }

    [Fact]
    public void UsbHierarchyCatalog_SanitizesInvalidFolderSegmentsAndListsBuiltInApps()
    {
        Assert.Equal(53, UsbHierarchyCatalog.BuiltInProgramFolders.Count);
        string sanitized = UsbHierarchyCatalog.SanitizeFolderSegment("foo/bar\\baz");
        Assert.DoesNotContain('/', sanitized);
        Assert.DoesNotContain('\\', sanitized);
        Assert.Equal("CustomApp", UsbHierarchyCatalog.SanitizeFolderSegment("   "));
    }

    private sealed class FakeDriveEnumerator(IReadOnlyList<DetectedDriveInfo> drives) : IDriveEnumerator
    {
        public IReadOnlyList<DetectedDriveInfo> GetReadyDrives(string launcherDriveRoot) => drives;
    }
}

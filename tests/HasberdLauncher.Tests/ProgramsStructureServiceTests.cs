using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using HasberdLauncher.Core.Utilities;
using Xunit;

namespace HasberdLauncher.Tests;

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
    public void AuditAllDrives_AutoCreatesMissingSubfoldersOnlyWhereProgramsAlreadyExists_AndPreservesFiles()
    {
        string driveC = Path.Combine(_tempRoot, "DriveC");
        string driveD = Path.Combine(_tempRoot, "DriveD");
        string driveG = Path.Combine(_tempRoot, "DriveG");
        string launcherDir = Path.Combine(driveG, "PortableLauncher");

        Directory.CreateDirectory(Path.Combine(driveC, "Programs", "Shared", "Other", "Steam", "Installer"));
        Directory.CreateDirectory(driveD); // No Programs folder here!
        Directory.CreateDirectory(launcherDir); // No Programs on USB yet

        // Existing user file that MUST NOT be deleted or modified
        string existingFile = Path.Combine(driveC, "Programs", "Shared", "Other", "Steam", "Installer", "SteamSetup.exe");
        File.WriteAllText(existingFile, "ORIGINAL_STEAM_MARKER");

        var fakeEnumerator = new FakeDriveEnumerator(
        [
            new DetectedDriveInfo(driveC, "System", "Локальный диск", "NTFS", 100_000_000_000, 500_000_000_000, true, false),
            new DetectedDriveInfo(driveD, "Media", "Локальный диск", "NTFS", 50_000_000_000, 200_000_000_000, true, false),
            new DetectedDriveInfo(driveG, "Ventoy", "USB / Съёмный", "exFAT", 30_000_000_000, 64_000_000_000, true, true)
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
            Path = "../Programs/Advanced/Utilities/MyCustomTool/Portable/MyCustomTool.exe"
        };

        AllDrivesAuditSummary summary = service.AuditAllDrives(
            apps: [customApp],
            autoCreateMissingOnExistingPrograms: true,
            includeLauncherRootEvenIfMissing: false,
            createGuideFile: true);

        Assert.Equal(1, summary.DrivesWithProgramsCount);
        Assert.True(summary.TotalCreatedFolders > 35);
        Assert.Equal(0, summary.TotalMissingAfter);

        // DriveC got full canonical hierarchy + custom app folder + HOW_TO_ADD_APPS.txt
        Assert.True(Directory.Exists(Path.Combine(driveC, "Programs", "Shared", "Browsers", "Firefox", "Installer")));
        Assert.True(Directory.Exists(Path.Combine(driveC, "Programs", "Shared", "Network", "Telegram", "Portable")));
        Assert.True(Directory.Exists(Path.Combine(driveC, "Programs", "Basic", "Archives", "WinRAR", "Installer")));
        Assert.True(Directory.Exists(Path.Combine(driveC, "Programs", "Advanced", "Utilities", "Rufus", "Portable")));
        Assert.True(Directory.Exists(Path.Combine(driveC, "Programs", "Advanced", "Diagnostics", "HWiNFO", "Portable")));
        Assert.True(Directory.Exists(Path.Combine(driveC, "Programs", "Advanced", "Development", "VSCode", "Installer")));
        Assert.True(Directory.Exists(Path.Combine(driveC, "Programs", "Advanced", "Utilities", "MyCustomTool", "Portable")));
        Assert.True(Directory.Exists(Path.Combine(driveC, "Runtimes", "Visual-C-Runtimes-All-in-One-Jul-2025")));
        Assert.True(Directory.Exists(Path.Combine(driveC, "Drivers", "WiFi")));
        Assert.True(Directory.Exists(Path.Combine(driveC, "Scripts")));
        Assert.True(File.Exists(Path.Combine(driveC, "Programs", "HOW_TO_ADD_APPS.txt")));

        // Existing user file completely untouched
        Assert.Equal("ORIGINAL_STEAM_MARKER", File.ReadAllText(existingFile));

        // DriveD did NOT have Programs/ before, so it MUST NOT be created automatically
        Assert.False(Directory.Exists(Path.Combine(driveD, "Programs")));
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
    public void UsbHierarchyCatalog_SanitizesInvalidFolderSegmentsAndLists39Apps()
    {
        Assert.Equal(39, UsbHierarchyCatalog.BuiltInProgramFolders.Count);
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

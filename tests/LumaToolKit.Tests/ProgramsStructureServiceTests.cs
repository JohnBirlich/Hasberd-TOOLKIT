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
    public void AuditAllDrives_ListsFixedProgramsDriveForExplicitSelection_ReadOnlyAndPreservesFiles()
    {
        string fixedDrive = Path.Combine(_tempRoot, "FixedC");
        string usbWithPrograms = Path.Combine(_tempRoot, "UsbE");
        string usbLauncher = Path.Combine(_tempRoot, "UsbG");
        string launcherDir = Path.Combine(usbLauncher, "PortableLauncher");

        // Windows may report a USB flash drive as Fixed. Existing Programs/ makes it selectable,
        // but inspection stays read-only until the user explicitly activates or repairs it.
        Directory.CreateDirectory(Path.Combine(fixedDrive, "Programs", "Browsers", "Chrome", "Installer"));
        string fixedMarker = Path.Combine(fixedDrive, "Programs", "Browsers", "Chrome", "Installer", "ChromeSetup.exe");
        File.WriteAllText(fixedMarker, "ORIGINAL_CHROME_MARKER");

        // Removable-by-OS USB drive with existing Programs should be audited.
        Directory.CreateDirectory(Path.Combine(usbWithPrograms, "Programs", "Browsers", "Chrome", "Installer"));
        string usbMarker = Path.Combine(usbWithPrograms, "Programs", "Browsers", "Chrome", "Installer", "ChromeSetup.exe");
        File.WriteAllText(usbMarker, "USB_ORIGINAL");

        // Removable USB launcher drive without Programs should NOT be auto-created by audit.
        Directory.CreateDirectory(launcherDir);

        var fakeEnumerator = new FakeDriveEnumerator(
        [
            new DetectedDriveInfo(fixedDrive, "System", "Локальный диск (Fixed)", "NTFS", 100_000_000_000, 500_000_000_000, true, false, false, false, true),
            new DetectedDriveInfo(usbWithPrograms, "USBApps", "Съёмный накопитель (Removable)", "exFAT", 50_000_000_000, 64_000_000_000, true, false, true, false, true),
            new DetectedDriveInfo(usbLauncher, "Ventoy", "Съёмный накопитель (Removable)", "exFAT", 30_000_000_000, 64_000_000_000, true, true, true, true, false)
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
            autoCreateMissingOnExistingPrograms: false,
            includeLauncherRootEvenIfMissing: false,
            createGuideFile: false);

        // Both removable and Fixed drives with Programs/ are available for explicit selection.
        Assert.Equal(2, summary.DrivesWithProgramsCount);
        Assert.Equal(0, summary.TotalCreatedFolders);
        Assert.True(summary.Drives.Any(d => d.DriveRoot == fixedDrive && d.CanActivate));
        Assert.True(summary.Drives.Any(d => d.DriveRoot == usbWithPrograms && d.CanActivate));

        // Read-only audit leaves both drives and all user files untouched.
        Assert.Equal("ORIGINAL_CHROME_MARKER", File.ReadAllText(fixedMarker));
        Assert.Equal("USB_ORIGINAL", File.ReadAllText(usbMarker));
        Assert.False(Directory.Exists(Path.Combine(fixedDrive, "Scripts")));
        Assert.False(Directory.Exists(Path.Combine(fixedDrive, "Drivers")));
        Assert.False(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Browsers", "Firefox")));
        Assert.False(Directory.Exists(Path.Combine(usbWithPrograms, "Drivers")));
        Assert.False(File.Exists(Path.Combine(usbWithPrograms, "Programs", "HOW_TO_ADD_APPS.txt")));

        // No physical profile-segment folders are created by the flat-layout audit.
        Assert.False(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Basic")));
        Assert.False(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Advanced")));
        // A pre-existing legacy Shared folder is not created/renamed/deleted by audit;
        // this fixture did not create one, so it must still be absent.
        Assert.False(Directory.Exists(Path.Combine(usbWithPrograms, "Programs", "Shared")));

        // Launcher removable USB did NOT have Programs/ before, so it MUST NOT be created automatically
        Assert.False(Directory.Exists(Path.Combine(usbLauncher, "Programs")));
    }

    [Fact]
    public void AuditAllDrives_IncludesFixedDriveWithPortableMarkers()
    {
        string fixedPortableDrive = Path.Combine(_tempRoot, "FixedUsbLike");
        Directory.CreateDirectory(Path.Combine(fixedPortableDrive, "PortableLauncher"));
        Directory.CreateDirectory(Path.Combine(fixedPortableDrive, "Programs", "Browsers", "Chrome", "Installer"));
        File.WriteAllText(Path.Combine(fixedPortableDrive, "Programs", "Browsers", "Chrome", "Installer", "ChromeSetup.exe"), "KEEP");

        var fakeEnumerator = new FakeDriveEnumerator(
        [
            new DetectedDriveInfo(fixedPortableDrive, "LUMA", "Локальный диск (Fixed) с портативной структурой Luma", "NTFS", 10_000_000_000, 64_000_000_000, true, false, false, true, true)
        ]);

        var paths = new PortablePathService(Path.Combine(_tempRoot, "LauncherOnly", "PortableLauncher"));
        paths.EnsureLauncherDataDirectories();
        var logger = new FileLoggerService(paths);
        var service = new ProgramsStructureService(paths, logger, fakeEnumerator);

        AllDrivesAuditSummary summary = service.AuditAllDrives([], autoCreateMissingOnExistingPrograms: false, includeLauncherRootEvenIfMissing: false, createGuideFile: false);

        Assert.Equal(1, summary.DrivesWithProgramsCount);
        Assert.Contains(summary.Drives, drive => drive.DriveRoot == fixedPortableDrive && drive.CanActivate);
        Assert.Equal("KEEP", File.ReadAllText(Path.Combine(fixedPortableDrive, "Programs", "Browsers", "Chrome", "Installer", "ChromeSetup.exe")));
        Assert.False(Directory.Exists(Path.Combine(fixedPortableDrive, "Drivers")));
    }

    [Fact]
    public void AuditAllDrives_ReadOnlyModeDoesNotCreateFoldersOrGuideAndPreservesUserFiles()
    {
        string usbRoot = Path.Combine(_tempRoot, "ReadOnlyUsb");
        string launcherDir = Path.Combine(_tempRoot, "Launcher", "PortableLauncher");
        string programsDir = Path.Combine(usbRoot, "Programs");
        string existingFolder = Path.Combine(programsDir, "Browsers", "Chrome", "Installer");
        Directory.CreateDirectory(existingFolder);
        Directory.CreateDirectory(launcherDir);
        string userFile = Path.Combine(existingFolder, "user-note.txt");
        File.WriteAllText(userFile, "KEEP EXACTLY");
        File.WriteAllBytes(Path.Combine(existingFolder, "Chrome.exe"), [0x4D, 0x5A]);
        string nestedExe = Path.Combine(programsDir, "Network", "qBittorrent", "Portable", "bin", "qbittorrent.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(nestedExe)!);
        File.WriteAllBytes(nestedExe, [0x4D, 0x5A]);

        var driveEnumerator = new FakeDriveEnumerator(
        [
            new DetectedDriveInfo(usbRoot, "USB", "Съёмный накопитель", "exFAT", 1000, 2000, true, false, true, false, true)
        ]);
        var paths = new PortablePathService(launcherDir);
        var service = new ProgramsStructureService(paths, new FileLoggerService(paths), driveEnumerator);

        AllDrivesAuditSummary summary = service.AuditAllDrives(apps: []);

        Assert.Equal(1, summary.DrivesWithProgramsCount);
        Assert.Equal(0, summary.TotalCreatedFolders);
        Assert.True(summary.TotalMissingAfter > 0);
        Assert.DoesNotContain(summary.Drives.Single().EmptyProgramFolders, path => path == "Programs/Browsers/Chrome");
        Assert.DoesNotContain(summary.Drives.Single().EmptyProgramFolders, path => path == "Programs/Network/qBittorrent");
        Assert.False(File.Exists(Path.Combine(programsDir, "HOW_TO_ADD_APPS.txt")));
        Assert.False(Directory.Exists(Path.Combine(programsDir, "Browsers", "Firefox")));
        Assert.Equal("KEEP EXACTLY", File.ReadAllText(userFile));
    }

    [Fact]
    public void ExplicitRepair_CreatesMissingStructureAndGuideWithoutOverwritingUserData()
    {
        string usbRoot = Path.Combine(_tempRoot, "RepairUsb");
        string programsDir = Path.Combine(usbRoot, "Programs");
        string existingFolder = Path.Combine(programsDir, "Browsers", "Chrome", "Installer");
        Directory.CreateDirectory(existingFolder);
        string userFile = Path.Combine(existingFolder, "user-note.txt");
        string guideFile = Path.Combine(programsDir, "HOW_TO_ADD_APPS.txt");
        File.WriteAllText(userFile, "DO NOT TOUCH");
        File.WriteAllText(guideFile, "CUSTOM GUIDE");

        var paths = new PortablePathService(Path.Combine(_tempRoot, "Launcher", "PortableLauncher"));
        var service = new ProgramsStructureService(paths, new FileLoggerService(paths));

        DriveProgramsAuditResult result = service.EnsureHierarchyAtRoot(
            usbRoot,
            apps: [],
            createProgramsIfMissing: false,
            autoCreateMissing: true,
            createGuideFile: true);

        Assert.True(result.CreatedCount > 0);
        Assert.True(Directory.Exists(Path.Combine(programsDir, "Browsers", "Firefox", "Installer")));
        Assert.Equal("DO NOT TOUCH", File.ReadAllText(userFile));
        Assert.Equal("CUSTOM GUIDE", File.ReadAllText(guideFile));
    }

    [Fact]
    public void ExplicitInitialize_CreatesProgramsHierarchyOnSelectedRoot()
    {
        string usbRoot = Path.Combine(_tempRoot, "InitializeUsb");
        var paths = new PortablePathService(Path.Combine(_tempRoot, "Launcher", "PortableLauncher"));
        var service = new ProgramsStructureService(paths, new FileLoggerService(paths));

        DriveProgramsAuditResult result = service.EnsureHierarchyAtRoot(
            usbRoot,
            apps: [],
            createProgramsIfMissing: true,
            autoCreateMissing: true,
            createGuideFile: true);

        Assert.True(result.CreatedCount > 0);
        Assert.True(Directory.Exists(Path.Combine(usbRoot, "Programs", "Browsers", "Chrome", "Installer")));
        Assert.True(Directory.Exists(Path.Combine(usbRoot, "Programs", "AI", "Gemini", "Installer")));
        Assert.True(Directory.Exists(Path.Combine(usbRoot, "Programs", "Diagnostics", "OCCT")));
        Assert.False(Directory.Exists(Path.Combine(usbRoot, "Programs", "Diagnostics", "OCCT", "Installer")));
        Assert.False(Directory.Exists(Path.Combine(usbRoot, "Programs", "AudioProduction")));
        Assert.False(Directory.Exists(Path.Combine(usbRoot, "Drivers")));
        Assert.True(File.Exists(Path.Combine(usbRoot, "Programs", "HOW_TO_ADD_APPS.txt")));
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
        Directory.CreateDirectory(Path.Combine(extRoot, "Programs", "Network", "StarDesk", "Installer"));

        var paths = new PortablePathService(launcherDir);
        Assert.False(paths.IsUsingExternalStorageRoot);

        paths.SetExternalStorageRoot(extRoot);
        Assert.True(paths.IsUsingExternalStorageRoot);
        Assert.Equal(Path.Combine(extRoot, "Programs"), paths.ProgramsDirectory);

        // Resolving ../Programs/... points into external root
        string? resolved = paths.TryResolvePath("../Programs/Network/StarDesk/Installer/StarDeskSetup.exe");
        string expectedAbs = Path.Combine(extRoot, "Programs", "Network", "StarDesk", "Installer", "StarDeskSetup.exe");
        Assert.Equal(expectedAbs, resolved);

        // Converting absolute path inside external root back to portable path stays 100% relative!
        var (portable, isPortable) = paths.ToPortablePath(expectedAbs);
        Assert.True(isPortable);
        Assert.Equal("../Programs/Network/StarDesk/Installer/StarDeskSetup.exe", portable);

        // Reset returns back to USB root
        paths.SetExternalStorageRoot(null);
        Assert.False(paths.IsUsingExternalStorageRoot);
        Assert.Equal(Path.Combine(usbRoot, "Programs"), paths.ProgramsDirectory);
    }

    [Fact]
    public void UsbHierarchyCatalog_SanitizesSegmentsAndMatchesExactProgramsTree()
    {
        Assert.Equal(34, UsbHierarchyCatalog.DefaultCategorySubfolders.Count);
        Assert.Equal(127, UsbHierarchyCatalog.BuiltInProgramAppCount);
        Assert.Equal(135, UsbHierarchyCatalog.BuiltInProgramFolders.Count);
        Assert.Equal(127, UsbHierarchyCatalog.BuiltInProgramFolders
            .Select(f => $"{f.CategoryFolder}/{f.AppFolder}")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count());
        Assert.Equal(30, UsbHierarchyCatalog.BuiltInProgramFolders.Count(f => f.StorageSubfolder == "Portable"));
        Assert.Equal(103, UsbHierarchyCatalog.BuiltInProgramFolders.Count(f => f.StorageSubfolder == "Installer"));
        Assert.Equal(2, UsbHierarchyCatalog.BuiltInProgramFolders.Count(f => string.IsNullOrEmpty(f.StorageSubfolder)));
        Assert.Contains(UsbHierarchyCatalog.BuiltInProgramFolders, f => f.AppId == "browser-tor" && f.CategoryFolder == "Browsers" && string.IsNullOrEmpty(f.StorageSubfolder));
        Assert.Contains(UsbHierarchyCatalog.BuiltInProgramFolders, f => f.AppId == "gemini" && f.CategoryFolder == "AI");
        Assert.Contains(UsbHierarchyCatalog.BuiltInProgramFolders, f => f.AppId == "occt" && f.CategoryFolder == "Diagnostics" && string.IsNullOrEmpty(f.StorageSubfolder));
        Assert.Contains(UsbHierarchyCatalog.BuiltInProgramFolders, f => f.AppId == "browser-chrome" && f.CategoryFolder == "Browsers");
        Assert.Contains(UsbHierarchyCatalog.BuiltInProgramFolders, f => f.AppId == "browser-firefox" && f.CategoryFolder == "Browsers");
        Assert.DoesNotContain("AudioProduction", UsbHierarchyCatalog.DefaultCategorySubfolders);
        Assert.DoesNotContain(UsbHierarchyCatalog.BuiltInProgramFolders, f => f.AppId is "fl-studio" or "coolreader" or "djvu-reader" or "happ-setup" or "nmap");

        IReadOnlyList<string> expected = UsbHierarchyCatalog.GetExpectedRelativeFolders(customApps: []);
        Assert.DoesNotContain(expected, path => path.StartsWith("Drivers/", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(expected, path => path.StartsWith("Programs/Utilities", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(expected, path => path.Equals("Programs/Network/Telegram", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(expected, path => path.Equals("Programs/Network/Telegram/Portable", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(expected, path => path.Equals("Programs/Browsers/Tor/Portable", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(expected, path => path.StartsWith("Programs/AudioProduction", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Programs/AI/Gemini/Installer", expected);
        Assert.Contains("Programs/Diagnostics/OCCT", expected);
        Assert.DoesNotContain("Programs/Diagnostics/OCCT/Installer", expected);
        Assert.DoesNotContain("Utilities", UsbHierarchyCatalog.DefaultCategorySubfolders);
        Assert.Contains("Utilities", UsbHierarchyCatalog.KnownCategorySubfolders);
        Assert.Null(UsbHierarchyCatalog.TryExtractRootRelativeFolder(
            new AppEntry { MainExecutable = "../Programs/Utilities/MyTool/Portable/mytool.exe" }));
        Assert.Null(UsbHierarchyCatalog.TryExtractRootRelativeFolder(
            new AppEntry { MainExecutable = "../Programs/Shared/Utilities/MyTool/Portable/mytool.exe" }));
        Assert.Null(UsbHierarchyCatalog.TryExtractRootRelativeFolder(
            new AppEntry { MainExecutable = "../Programs/Utilities/MyTool/Shared/Portable/mytool.exe" }));
        IReadOnlyList<string> customExpected = UsbHierarchyCatalog.GetExpectedRelativeFolders(customApps:
        [
            new AppEntry { MainExecutable = "../Programs/Utilities/MyTool/Portable/mytool.exe" },
            new AppEntry { MainExecutable = "../Programs/Shared/Utilities/OldTool/Portable/old.exe" }
        ]);
        Assert.DoesNotContain(customExpected, path => path.StartsWith("Programs/Utilities", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(customExpected, path => path.Contains("Shared", StringComparison.OrdinalIgnoreCase));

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

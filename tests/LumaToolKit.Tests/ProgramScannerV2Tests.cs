using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

/// <summary>
/// Covers scenarios 5, 6, 7, and 8:
/// - Scanning the canonical flat Programs/{Category}/{Application}/{Type} hierarchy passively
/// - Never scanning non-canonical profile-folder layouts
/// - Auto-detecting Portable / Installer / Package + grouping multiple EXEs inside Package/
/// - Excluding duplicates, uninstallers, crash reporters, and cache/update helpers
/// </summary>
public sealed class ProgramScannerV2Tests : IDisposable
{
    private readonly string _usbRoot;
    private readonly PortablePathService _paths;
    private readonly ProgramScannerService _scanner;

    public ProgramScannerV2Tests()
    {
        _usbRoot = Path.Combine(Path.GetTempPath(), $"hasberd-scanv2-{Guid.NewGuid():N}");
        string launcher = Path.Combine(_usbRoot, "PortableLauncher");
        Directory.CreateDirectory(launcher);
        _paths = new PortablePathService(launcher);
        _scanner = new ProgramScannerService(_paths);
    }

    [Theory]
    [InlineData("../Programs/Browsers/Firefox/Installer/FirefoxSetup.exe", "Browsers", "Shared", ProgramType.Installer)]
    [InlineData("../Programs/Network/Telegram/Portable/Telegram.exe", "Network", "Shared", ProgramType.Portable)]
    [InlineData("../Programs/Archives/WinRAR/Installer/winrar-x64.exe", "Archives", "Shared", ProgramType.Installer)]
    [InlineData("../Programs/Diagnostics/HWiNFO/Portable/HWiNFO64.exe", "Diagnostics", "Shared", ProgramType.Portable)]
    [InlineData("../Programs/Utilities/TotalCommander/Package/TOTALCMD64.EXE", "Utilities", "Shared", ProgramType.Package)]
    [InlineData("../Programs/Development/VSCode/Installer/VSCodeUserSetup-x64.exe", "Development", "Shared", ProgramType.Installer)]
    public void CategoryCatalog_ExtractsCategoryProfileAndTypeNeverUsingProfileAsCategory(
        string relPath,
        string expectedCategory,
        string expectedProfile,
        ProgramType expectedType)
    {
        Assert.Equal(expectedCategory, CategoryCatalog.DetectFromPath(relPath));
        Assert.Equal(expectedProfile, CategoryCatalog.DetectProfileFromPath(relPath));
        Assert.Equal(expectedType, CategoryCatalog.DetectProgramTypeFromPath(relPath));
    }

    [Theory]
    [InlineData("Shared")]
    [InlineData("Basic")]
    [InlineData("Advanced")]
    public void CategoryCatalog_NeverAcceptsProfileFolderAsCategory(string profileName)
    {
        Assert.Equal("Other", CategoryCatalog.NormalizeAssignableKey(profileName));
    }

    [Fact]
    public void ScanProgramsDirectory_DetectsProfileCategoryTypeGroupsPackageExesAndSkipsHelpers()
    {
        // Network -> qBittorrent -> Installer (EXE)
        string qbitDir = Path.Combine(_paths.ProgramsDirectory, "Network", "qBittorrent", "Installer");
        Directory.CreateDirectory(qbitDir);
        File.WriteAllBytes(Path.Combine(qbitDir, "qbittorrent_x64_setup.exe"), new byte[120]);

        // Archives -> WinRAR -> Installer (already registered -> must deduplicate)
        string winrarDir = Path.Combine(_paths.ProgramsDirectory, "Archives", "WinRAR", "Installer");
        Directory.CreateDirectory(winrarDir);
        File.WriteAllBytes(Path.Combine(winrarDir, "winrar-x64.exe"), new byte[90]);

        // Utilities -> TotalCommander -> Package (multiple EXEs grouped into 1 candidate!)
        string tcDir = Path.Combine(_paths.ProgramsDirectory, "Utilities", "TotalCommander", "Package");
        Directory.CreateDirectory(tcDir);
        File.WriteAllBytes(Path.Combine(tcDir, "TOTALCMD64.EXE"), new byte[200]);
        File.WriteAllBytes(Path.Combine(tcDir, "TOTALCMD.EXE"), new byte[150]);
        File.WriteAllBytes(Path.Combine(tcDir, "unins000.exe"), new byte[50]); // must skip uninstaller
        File.WriteAllBytes(Path.Combine(tcDir, "crashreporter.exe"), new byte[40]); // must skip helper
        File.WriteAllBytes(Path.Combine(tcDir, "plugin.dll"), new byte[64]); // non-exe preserved untouched

        // Diagnostics -> ValiDrive -> Portable
        string valiDir = Path.Combine(_paths.ProgramsDirectory, "Diagnostics", "ValiDrive", "Portable");
        Directory.CreateDirectory(valiDir);
        File.WriteAllBytes(Path.Combine(valiDir, "ValiDrive.exe"), new byte[80]);

        var existing = new[]
        {
            new AppEntry
            {
                Id = "winrar",
                Name = "WinRAR",
                Category = "Archives",
                Profiles = [ProfileKeys.Shared],
                ProgramType = "Installer",
                Path = "../Programs/Archives/WinRAR",
                MainExecutable = "../Programs/Archives/WinRAR/Installer/winrar-x64.exe"
            }
        };

        var discovered = _scanner.ScanProgramsDirectory(existing);

        Assert.Equal(3, discovered.Count);

        // WinRAR deduplicated
        Assert.DoesNotContain(discovered, d => d.RelativePath.Contains("winrar", StringComparison.OrdinalIgnoreCase));

        // qBittorrent (Network, Installer)
        var qbit = Assert.Single(discovered, d => d.RelativePath.Contains("qBittorrent"));
        Assert.Equal(ProfileKeys.Shared, qbit.SuggestedProfile);
        Assert.Equal("Network", qbit.SuggestedCategory);
        Assert.Equal(ProgramType.Installer, qbit.SuggestedProgramType);

        // TotalCommander (Utilities, Package with 2 grouped candidate EXEs — no unins000/crashreporter)
        var tc = Assert.Single(discovered, d => d.RelativePath.Contains("TotalCommander"));
        Assert.Equal(ProfileKeys.Shared, tc.SuggestedProfile);
        Assert.Equal("Utilities", tc.SuggestedCategory);
        Assert.Equal(ProgramType.Package, tc.SuggestedProgramType);
        Assert.NotNull(tc.CandidateExecutables);
        Assert.Equal(2, tc.CandidateExecutables!.Count);
        Assert.DoesNotContain(tc.CandidateExecutables, c => c.FileName.Contains("unins", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(tc.CandidateExecutables, c => c.FileName.Contains("crash", StringComparison.OrdinalIgnoreCase));

        // ValiDrive (Diagnostics, Portable)
        var vali = Assert.Single(discovered, d => d.RelativePath.Contains("ValiDrive"));
        Assert.Equal(ProfileKeys.Shared, vali.SuggestedProfile);
        Assert.Equal("Diagnostics", vali.SuggestedCategory);
        Assert.Equal(ProgramType.Portable, vali.SuggestedProgramType);

        // Companion DLL untouched
        Assert.True(File.Exists(Path.Combine(tcDir, "plugin.dll")));
    }

    [Fact]
    public void ScanProgramsDirectory_RejectsProfileFoldersAndGroupsNestedFilesAtApplicationRoot()
    {
        string canonicalNested = Path.Combine(_paths.ProgramsDirectory, "Utilities", "NestedTool", "Portable", "bin", "NestedTool.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(canonicalNested)!);
        File.WriteAllBytes(canonicalNested, [0x4D, 0x5A]);

        string nonCanonical = Path.Combine(_paths.ProgramsDirectory, "Shared", "Utilities", "OldTool", "Portable", "OldTool.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(nonCanonical)!);
        File.WriteAllBytes(nonCanonical, [0x4D, 0x5A]);

        IReadOnlyList<DiscoveredExecutable> discovered = _scanner.ScanProgramsDirectory([]);

        var nested = Assert.Single(discovered);
        Assert.Equal("NestedTool", nested.SuggestedName);
        Assert.Equal("Utilities", nested.SuggestedCategory);
        Assert.EndsWith("../Programs/Utilities/NestedTool", nested.ProgramFolderRelativePath, StringComparison.Ordinal);
        Assert.DoesNotContain(discovered, app => app.RelativePath.Contains("OldTool", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ScanProgramsDirectory_DiscoversEveryCanonicalAppFromSelectedProgramsRoot()
    {
        foreach (ProgramFolderSpec spec in UsbHierarchyCatalog.BuiltInProgramFolders)
        {
            string appDirectory = Path.Combine(_paths.ProgramsDirectory, spec.CategoryFolder, spec.AppFolder);
            string executableDirectory = string.IsNullOrWhiteSpace(spec.StorageSubfolder)
                ? appDirectory
                : Path.Combine(appDirectory, spec.StorageSubfolder);
            Directory.CreateDirectory(executableDirectory);
            string exeName = Path.ChangeExtension(spec.ExampleExecutable, ".exe");
            File.WriteAllBytes(Path.Combine(executableDirectory, exeName), [0x4D, 0x5A]);
        }

        IReadOnlyList<DiscoveredExecutable> discovered = _scanner.ScanProgramsDirectory([]);

        Assert.Equal(UsbHierarchyCatalog.BuiltInProgramAppCount, discovered.Count);
        Assert.Contains(discovered, app => app.SuggestedName.Contains("Gemini", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(discovered, app => app.SuggestedName.Contains("OCCT", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(discovered, app => app.SuggestedCategory == "DriverManagement" && app.SuggestedName.Contains("DDU", StringComparison.OrdinalIgnoreCase));
        Assert.All(discovered, app => Assert.StartsWith("../Programs/", app.RelativePath, StringComparison.Ordinal));
    }

    [Fact]
    public void ScanProgramsDirectory_DetectsFlatLayoutWithoutProfileFolders()
    {
        // New flat layout: Programs/<Category>/<AppName>/<Type>/... (no Shared/Basic/Advanced)
        string qbitDir = Path.Combine(_paths.ProgramsDirectory, "Network", "qBittorrent", "Installer");
        Directory.CreateDirectory(qbitDir);
        File.WriteAllBytes(Path.Combine(qbitDir, "qbittorrent_x64_setup.exe"), new byte[120]);

        string tcDir = Path.Combine(_paths.ProgramsDirectory, "Utilities", "TotalCommander", "Package");
        Directory.CreateDirectory(tcDir);
        File.WriteAllBytes(Path.Combine(tcDir, "TOTALCMD64.EXE"), new byte[200]);
        File.WriteAllBytes(Path.Combine(tcDir, "TOTALCMD.EXE"), new byte[150]);
        File.WriteAllBytes(Path.Combine(tcDir, "unins000.exe"), new byte[50]); // must skip helper

        var discovered = _scanner.ScanProgramsDirectory([]).ToList();

        var qbit = Assert.Single(discovered, d => d.RelativePath.Contains("qBittorrent", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(ProfileKeys.Shared, qbit.SuggestedProfile); // no profile segment => shared/default
        Assert.Equal("Network", qbit.SuggestedCategory);
        Assert.Equal(ProgramType.Installer, qbit.SuggestedProgramType);

        var tc = Assert.Single(discovered, d => d.RelativePath.Contains("TotalCommander", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Utilities", tc.SuggestedCategory);
        Assert.Equal(ProgramType.Package, tc.SuggestedProgramType);
        Assert.NotNull(tc.CandidateExecutables);
        Assert.Equal(2, tc.CandidateExecutables!.Count);
        Assert.DoesNotContain(tc.CandidateExecutables, c => c.FileName.Contains("unins", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CategoryCatalog_DetectsFlatLayoutAndDefaultsProfileToShared()
    {
        Assert.Equal("Browsers", CategoryCatalog.DetectFromPath("../Programs/Browsers/Firefox/Installer/FirefoxSetup.exe"));
        Assert.Equal(ProfileKeys.Shared, CategoryCatalog.DetectProfileFromPath("../Programs/Browsers/Firefox/Installer/FirefoxSetup.exe"));
        Assert.Equal(ProgramType.Installer, CategoryCatalog.DetectProgramTypeFromPath("../Programs/Browsers/Firefox/Installer/FirefoxSetup.exe"));

        Assert.Equal("Utilities", CategoryCatalog.DetectFromPath("../Programs/Utilities/TotalCommander/Package/TOTALCMD64.EXE"));
        Assert.Equal(ProfileKeys.Shared, CategoryCatalog.DetectProfileFromPath("../Programs/Utilities/TotalCommander/Package/TOTALCMD64.EXE"));
        Assert.Equal(ProgramType.Package, CategoryCatalog.DetectProgramTypeFromPath("../Programs/Utilities/TotalCommander/Package/TOTALCMD64.EXE"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_usbRoot))
        {
            Directory.Delete(_usbRoot, recursive: true);
        }
    }
}

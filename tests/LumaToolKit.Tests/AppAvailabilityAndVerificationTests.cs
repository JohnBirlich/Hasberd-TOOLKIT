using System.Security.Cryptography;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

/// <summary>
/// Covers scenario 11 plus file verification (SHA-256) and driver/script catalog inspection:
/// - Missing files report Missing / NotDownloaded gracefully without crashing
/// - Portable, Installer, Package subfolders auto-discovered in read-only mode
/// - SHA-256 verification detects matches and mismatches accurately
/// </summary>
public sealed class AppAvailabilityAndVerificationTests : IDisposable
{
    private readonly string _usbRoot;
    private readonly PortablePathService _paths;
    private readonly AppAvailabilityService _availability;
    private readonly FileVerificationService _verification;

    public AppAvailabilityAndVerificationTests()
    {
        _usbRoot = Path.Combine(Path.GetTempPath(), $"hasberd-avail-{Guid.NewGuid():N}");
        string launcher = Path.Combine(_usbRoot, "PortableLauncher");
        Directory.CreateDirectory(launcher);
        _paths = new PortablePathService(launcher);
        _availability = new AppAvailabilityService(_paths);
        _verification = new FileVerificationService();
    }

    [Fact]
    public void Inspect_ReturnsNotDownloadedOrMissingWhenFilesAbsent()
    {
        var browserEntry = new AppEntry
        {
            Id = "browser-firefox",
            Name = "Mozilla Firefox",
            Category = "Browsers",
            ProgramType = "Installer",
            IsBrowser = true,
            Path = "../Programs/Shared/Browsers/Firefox",
            MainExecutable = "../Programs/Shared/Browsers/Firefox/Installer/FirefoxSetup.exe"
        };

        var portableEntry = new AppEntry
        {
            Id = "rufus",
            Name = "Rufus",
            Category = "Utilities",
            ProgramType = "Portable",
            Path = "../Programs/Advanced/Utilities/Rufus",
            MainExecutable = "../Programs/Advanced/Utilities/Rufus/Portable/rufus.exe"
        };

        var browserSnap = _availability.Inspect(browserEntry);
        Assert.False(browserSnap.HasInstaller);
        Assert.False(browserSnap.HasPortable);
        Assert.False(browserSnap.IsPrimaryAvailable);

        var portableSnap = _availability.Inspect(portableEntry);
        Assert.False(portableSnap.IsPrimaryAvailable);
        Assert.True(portableSnap.State is ProgramState.Missing or ProgramState.NotDownloaded);
    }

    [Fact]
    public void Inspect_DetectsPortableInstallerAndPackageWithOwnWorkingDirectory()
    {
        string portableDir = Path.Combine(_paths.ProgramsDirectory, "Shared", "Utilities", "MemReduct", "Portable");
        Directory.CreateDirectory(portableDir);
        string portableExe = Path.Combine(portableDir, "memreduct.exe");
        File.WriteAllBytes(portableExe, [1, 2, 3, 4, 5]);

        var memEntry = new AppEntry
        {
            Id = "mem-reduct",
            Name = "Mem Reduct",
            ProgramType = "Portable",
            Path = "../Programs/Shared/Utilities/MemReduct",
            MainExecutable = "../Programs/Shared/Utilities/MemReduct/Portable/memreduct.exe"
        };

        var snap = _availability.Inspect(memEntry);
        Assert.True(snap.IsPrimaryAvailable);
        Assert.True(snap.HasPortable);
        Assert.Equal(ProgramState.PortableFound, snap.State);
        Assert.Equal(portableExe, snap.ResolvedPrimaryExecutable);
        Assert.Equal(portableDir, snap.ResolvedWorkingDirectory);

        // Package folder with multiple executables
        string pkgDir = Path.Combine(_paths.ProgramsDirectory, "Advanced", "Utilities", "DDU", "Package");
        Directory.CreateDirectory(pkgDir);
        File.WriteAllBytes(Path.Combine(pkgDir, "Display Driver Uninstaller.exe"), [9, 8, 7]);
        File.WriteAllBytes(Path.Combine(pkgDir, "helper-tool.exe"), [4, 5]);
        File.WriteAllBytes(Path.Combine(pkgDir, "settings.dll"), [1]);

        var dduEntry = new AppEntry
        {
            Id = "ddu",
            Name = "DDU",
            ProgramType = "Package",
            Path = "../Programs/Advanced/Utilities/DDU",
            MainExecutable = "../Programs/Advanced/Utilities/DDU/Package/Display Driver Uninstaller.exe"
        };

        var pkgSnap = _availability.Inspect(dduEntry);
        Assert.True(pkgSnap.IsPrimaryAvailable);
        Assert.True(pkgSnap.HasPackage);
        Assert.Equal(ProgramState.PackageFound, pkgSnap.State);
        Assert.Equal(2, pkgSnap.DiscoveredPackageExecutables.Count);
    }

    [Fact]
    public async Task VerifyFileAsync_ComputesSha256AndFlagsMatchAndMismatch()
    {
        string file = Path.Combine(_usbRoot, "sample.bin");
        byte[] data = "Luma-ToolKit-V2"u8.ToArray();
        await File.WriteAllBytesAsync(file, data);
        string expectedHash = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

        var ok = await _verification.VerifyFileAsync(file, expectedHash);
        Assert.True(ok.FileExists);
        Assert.Equal(expectedHash, ok.ActualSha256?.ToLowerInvariant());
        Assert.True(ok.HashMatches);

        var bad = await _verification.VerifyFileAsync(file, new string('0', 64));
        Assert.False(bad.HashMatches);
    }

    [Fact]
    public void ScriptCatalogService_ListsScriptsReadOnly()
    {
        Directory.CreateDirectory(_paths.ScriptsDirectory);
        File.WriteAllText(Path.Combine(_paths.ScriptsDirectory, "check-net.ps1"), "Get-NetAdapter");

        var catalog = new ScriptCatalogService(_paths);
        var scripts = catalog.ListScripts();

        Assert.Empty(scripts.Warnings);
        var script = Assert.Single(scripts.Files);
        Assert.Equal("check-net.ps1", script.FileName);
        Assert.EndsWith(".ps1", script.Extension);
    }

    [Fact]
    public void ScriptCatalogService_ReportsUnavailableRootInsteadOfAnEmptyScan()
    {
        var result = new ScriptCatalogService(_paths).ListScripts();

        Assert.Empty(result.Files);
        Assert.Contains(result.Warnings, warning => warning.Contains(_paths.ScriptsDirectory));
        Assert.False(Directory.Exists(_paths.ScriptsDirectory));
    }

    public void Dispose()
    {
        if (Directory.Exists(_usbRoot))
        {
            Directory.Delete(_usbRoot, recursive: true);
        }
    }
}

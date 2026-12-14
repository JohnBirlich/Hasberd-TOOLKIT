using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class UsbToolPathResolverTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"usb-tools-{Guid.NewGuid():N}");

    [Fact]
    public void Find_ResolvesRufusAndVentoyFromActiveProgramsBootToolsPortableFolders()
    {
        string programs = Path.Combine(_tempRoot, "E", "Programs");
        string rufus = Path.Combine(programs, "BootTools", "Rufus", "Portable", "rufus.exe");
        string ventoy = Path.Combine(programs, "BootTools", "Ventoy", "Portable", "Ventoy2Disk.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(rufus)!);
        Directory.CreateDirectory(Path.GetDirectoryName(ventoy)!);
        File.WriteAllBytes(rufus, []);
        File.WriteAllBytes(ventoy, []);

        (string? foundRufus, string? foundVentoy) = UsbToolPathResolver.Find([programs], Path.Combine(_tempRoot, "launcher"));

        Assert.Equal(rufus, foundRufus);
        Assert.Equal(ventoy, foundVentoy);
    }

    [Fact]
    public void Find_PrefersActiveProgramsRootAndSupportsVersionedPortableExecutables()
    {
        string activePrograms = Path.Combine(_tempRoot, "active", "Programs");
        string launcherPrograms = Path.Combine(_tempRoot, "launcher", "Programs");
        string preferredRufus = Path.Combine(activePrograms, "BootTools", "Rufus", "Portable", "rufus-4.10.exe");
        string preferredVentoy = Path.Combine(activePrograms, "BootTools", "Ventoy", "Portable", "Ventoy2Disk-1.1.exe");
        string otherRufus = Path.Combine(launcherPrograms, "BootTools", "Rufus", "Portable", "rufus.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(preferredRufus)!);
        Directory.CreateDirectory(Path.GetDirectoryName(preferredVentoy)!);
        Directory.CreateDirectory(Path.GetDirectoryName(otherRufus)!);
        File.WriteAllBytes(preferredRufus, []);
        File.WriteAllBytes(preferredVentoy, []);
        File.WriteAllBytes(otherRufus, []);

        (string? foundRufus, string? foundVentoy) = UsbToolPathResolver.Find(
            [activePrograms, launcherPrograms], Path.Combine(_tempRoot, "launcher"));

        Assert.Equal(preferredRufus, foundRufus);
        Assert.Equal(preferredVentoy, foundVentoy);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, recursive: true);
    }
}

using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class PortableDeploymentServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"luma-portable-copy-{Guid.NewGuid():N}");

    [Fact]
    public void Deploy_CopiesEntirePortableTreeToDesktopWithoutOverwritingExistingFolder()
    {
        string source = Path.Combine(_root, "Programs", "Utilities", "Demo", "Portable");
        string desktop = Path.Combine(_root, "Desktop");
        Directory.CreateDirectory(Path.Combine(source, "Data", "Config"));
        Directory.CreateDirectory(desktop);
        File.WriteAllText(Path.Combine(source, "Demo.exe"), "exe");
        File.WriteAllText(Path.Combine(source, "Data", "Config", "settings.ini"), "config");
        Directory.CreateDirectory(Path.Combine(desktop, "Demo"));
        File.WriteAllText(Path.Combine(desktop, "Demo", "keep.txt"), "keep");

        PortableDeploymentResult result = PortableDeploymentService.Deploy(source, desktop, "Demo");

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(Path.Combine(desktop, "Demo (2)"), result.DestinationPath);
        Assert.Equal("exe", File.ReadAllText(Path.Combine(result.DestinationPath!, "Demo.exe")));
        Assert.Equal("config", File.ReadAllText(Path.Combine(result.DestinationPath!, "Data", "Config", "settings.ini")));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(desktop, "Demo", "keep.txt")));
        Assert.True(Directory.Exists(source));
    }

    [Fact]
    public void Deploy_SanitizesWindowsFolderNameAndFailsForMissingSource()
    {
        string source = Path.Combine(_root, "Portable");
        string desktop = Path.Combine(_root, "Desktop");
        Directory.CreateDirectory(source);

        PortableDeploymentResult result = PortableDeploymentService.Deploy(source, desktop, "Bad/App:*?");

        Assert.True(result.IsSuccess, result.Message);
        Assert.True(Directory.Exists(Path.Combine(desktop, "Bad_App____")));

        PortableDeploymentResult missing = PortableDeploymentService.Deploy(Path.Combine(_root, "absent"), desktop, "App");
        Assert.False(missing.IsSuccess);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}

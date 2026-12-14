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
    public void DeployExecutable_CopiesEntirePortableTreeAndReturnsCorrespondingDesktopExecutable()
    {
        string source = Path.Combine(_root, "Programs", "Communication", "Telegram", "Portable");
        string desktop = Path.Combine(_root, "Desktop");
        string selectedExecutable = Path.Combine(source, "tdata", "bin", "Telegram.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(selectedExecutable)!);
        File.WriteAllText(selectedExecutable, "telegram-exe");
        File.WriteAllText(Path.Combine(source, "Telegram.exe"), "root-exe");
        File.WriteAllText(Path.Combine(source, "tdata", "settings.ini"), "settings");

        PortableDeploymentResult result = PortableDeploymentService.DeployExecutable(
            source, selectedExecutable, desktop, "Telegram");

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(Path.Combine(desktop, "Telegram"), result.DestinationPath);
        Assert.Equal(Path.Combine(desktop, "Telegram", "tdata", "bin", "Telegram.exe"), result.DeployedExecutablePath);
        Assert.Equal("telegram-exe", File.ReadAllText(result.DeployedExecutablePath!));
        Assert.Equal("root-exe", File.ReadAllText(Path.Combine(result.DestinationPath!, "Telegram.exe")));
        Assert.Equal("settings", File.ReadAllText(Path.Combine(result.DestinationPath!, "tdata", "settings.ini")));
        Assert.Equal("telegram-exe", File.ReadAllText(selectedExecutable));
    }

    [Fact]
    public void DeployExecutable_RejectsAnExecutableOutsidePortableSource()
    {
        string source = Path.Combine(_root, "Programs", "Demo", "Portable");
        string desktop = Path.Combine(_root, "Desktop");
        string outside = Path.Combine(_root, "Programs", "Demo", "Installer", "setup.exe");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
        File.WriteAllText(outside, "installer");

        PortableDeploymentResult result = PortableDeploymentService.DeployExecutable(
            source, outside, desktop, "Demo");

        Assert.False(result.IsSuccess);
        Assert.False(Directory.Exists(desktop));
    }

    [Fact]
    public void PortableLaunchCommandDeploysBeforeStartingTheCopiedExecutable()
    {
        string? directory = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(directory) && !File.Exists(Path.Combine(directory, "LumaToolKit.sln")))
        {
            directory = Directory.GetParent(directory)?.FullName;
        }
        Assert.False(string.IsNullOrEmpty(directory), "Repository root was not found.");

        string viewModel = File.ReadAllText(Path.Combine(directory!, "src", "LumaToolKit", "ViewModels", "MainViewModel.cs"));
        Assert.Contains("AsyncRelayCommand<AppCardViewModel>(card => LaunchCardAsync", viewModel, StringComparison.Ordinal);
        Assert.Contains("PortableDeploymentService.DeployExecutable", viewModel, StringComparison.Ordinal);
        Assert.Contains("overrideExecutablePath: targetExe", viewModel, StringComparison.Ordinal);
        Assert.Contains("workingDirectoryOverride: workingDirectoryOverride", viewModel, StringComparison.Ordinal);
        Assert.True(viewModel.IndexOf("PortableDeploymentService.DeployExecutable", StringComparison.Ordinal) <
                    viewModel.IndexOf("_launcher.Launch(", viewModel.IndexOf("PortableDeploymentService.DeployExecutable", StringComparison.Ordinal), StringComparison.Ordinal));
    }

    [Fact]
    public void Deploy_SanitizesWindowsFolderNameAndFailsForMissingSource()
    {
        string source = Path.Combine(_root, "Portable");
        string desktop = Path.Combine(_root, "Desktop");
        Directory.CreateDirectory(source);

        PortableDeploymentResult result = PortableDeploymentService.Deploy(source, desktop, "Bad/App:*?");

        Assert.True(result.IsSuccess, result.Message);
        Assert.True(Directory.Exists(Path.Combine(desktop, "Bad_App___")));

        PortableDeploymentResult missing = PortableDeploymentService.Deploy(Path.Combine(_root, "absent"), desktop, "App");
        Assert.False(missing.IsSuccess);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}

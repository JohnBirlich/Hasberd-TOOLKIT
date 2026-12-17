using System.Security.Cryptography;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

/// <summary>
/// Covers scenarios 15 & 16:
/// - Visual C++ Runtimes (Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025/install_all.bat) read-only inspection & companion check
/// - Running install_all.bat strictly from its own WorkingDirectory, streaming output, saving log & history record
/// - Handling missing BAT gracefully without throwing
/// </summary>
public sealed class VcRuntimesServiceTests : IDisposable
{
    private readonly string _usbRoot;
    private readonly PortablePathService _paths;
    private readonly FileLoggerService _logger;
    private readonly InstallationQueueService _history;

    public VcRuntimesServiceTests()
    {
        _usbRoot = Path.Combine(Path.GetTempPath(), $"hasberd-vc-{Guid.NewGuid():N}");
        string launcher = Path.Combine(_usbRoot, "PortableLauncher");
        Directory.CreateDirectory(launcher);
        _paths = new PortablePathService(launcher);
        _logger = new FileLoggerService(_paths);
        var dummyRunner = new CaptureRunner(_ => new ProcessRunResult(true, false, 0, null));
        _history = new InstallationQueueService(_paths, new AppAvailabilityService(_paths), dummyRunner, _logger);
    }

    [Fact]
    public void InspectPackage_ReportsMissingWhenFolderAbsent()
    {
        var service = new VcRuntimesService(_paths, new CaptureRunner(_ => new ProcessRunResult(false, false, null, "nope")), _history, _logger);
        RuntimePackageStatus status = service.InspectPackage();

        Assert.False(status.FolderExists);
        Assert.False(status.InstallBatExists);
        Assert.False(status.IsReady);
        Assert.NotEmpty(status.Warnings);
    }

    [Fact]
    public async Task RunInstallAllAsync_ExecutesWithPackageFolderAsVerifiedWorkingDirectoryStreamsOutputAndLogs()
    {
        Directory.CreateDirectory(_paths.VcRuntimesDirectory);
        string batPath = Path.Combine(_paths.VcRuntimesDirectory, "install_all.bat");
        const string batBody = "@echo off\r\necho Installing VC++ 2015-2022...\r\nvcredist2022_x64.exe /install /passive /norestart\r\n";
        File.WriteAllText(batPath, batBody);
        File.WriteAllBytes(Path.Combine(_paths.VcRuntimesDirectory, "vcredist2022_x64.exe"), [1, 2, 3, 4]);
        File.WriteAllBytes(Path.Combine(_paths.VcRuntimesDirectory, "vcredist2022_x86.exe"), [5, 6, 7]);

        ProcessRunRequest? captured = null;
        var runner = new CaptureRunner((req, emit) =>
        {
            captured = req;
            Assert.NotEqual(_paths.VcRuntimesDirectory, req.WorkingDirectory);
            Assert.Equal(batBody, File.ReadAllText(Path.Combine(req.WorkingDirectory, "install_all.bat")));
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(Path.Combine(req.WorkingDirectory, "vcredist2022_x64.exe")));
            emit?.Invoke("Installing VC++ 2015-2022...");
            emit?.Invoke("Completed.");
            return new ProcessRunResult(true, false, 0, null, "Installing VC++ 2015-2022...\nCompleted.");
        });

        var service = CreateWithFixtureManifest(runner);

        RuntimePackageStatus inspected = service.InspectPackage();
        Assert.True(inspected.FolderExists);
        Assert.True(inspected.InstallBatExists);
        Assert.True(inspected.HasCompanionFiles);
        Assert.True(inspected.IsReady);
        Assert.Equal(2, inspected.ExecutableCount);
        Assert.Contains("vcredist2022_x64.exe", inspected.BatScriptContent);

        var streamed = new List<string>();
        RuntimeRunResult result = await service.RunInstallAllAsync(
            runAsAdmin: false,
            activeProfileKey: ProfileKeys.Basic,
            onOutputLine: line => streamed.Add(line));

        Assert.True(result.Succeeded);
        Assert.False(result.CancelledByUser);
        Assert.Equal(0, result.ExitCode);
        Assert.NotNull(captured);
        Assert.False(Directory.Exists(captured!.WorkingDirectory));
        Assert.Contains("install_all.bat", captured.Arguments + " " + captured.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, streamed.Count);
        Assert.NotNull(result.SavedOutputLogPath);
        Assert.True(File.Exists(result.SavedOutputLogPath));

        // Original files untouched
        Assert.Equal(batBody, File.ReadAllText(batPath));

        // Recorded in persistent install history
        var history = _history.LoadHistory();
        Assert.Contains(history, r => r.AppId == "vc-runtimes" && r.ExitCode == 0);
    }

    [Theory]
    [InlineData("changed-bat")]
    [InlineData("changed-exe")]
    [InlineData("missing-companion")]
    [InlineData("extra-file")]
    public async Task RunInstallAllAsync_BlocksChangesAfterSuccessfulInspection(string mutation)
    {
        string folder = _paths.VcRuntimesDirectory;
        Directory.CreateDirectory(folder);
        string bat = Path.Combine(folder, VcRuntimesService.ScriptFileName);
        string exe = Path.Combine(folder, "vcredist2022_x64.exe");
        File.WriteAllText(bat, "@echo off");
        File.WriteAllBytes(exe, [1, 2, 3]);
        var service = CreateWithFixtureManifest(new CaptureRunner(_ => throw new InvalidOperationException("Unexpected launch")));

        Assert.True(service.InspectPackage().IsReady);
        switch (mutation)
        {
            case "changed-bat": File.WriteAllText(bat, "@echo yes"); break;
            case "changed-exe": File.WriteAllBytes(exe, [1, 2, 4]); break;
            case "missing-companion": File.Delete(exe); break;
            case "extra-file": File.WriteAllText(Path.Combine(folder, "unexpected.dat"), "extra"); break;
        }

        Assert.False(service.InspectPackage().IsReady);
        var result = await service.RunInstallAllAsync(true, ProfileKeys.Basic);
        Assert.False(result.Succeeded);
        Assert.True(result.VerificationBlocked);
        Assert.False(result.ProcessStarted);
    }

    [Fact]
    public async Task Queue_BlocksUnverifiedRuntimeEvenWhenManifestIsNotRequestedByUi()
    {
        string folder = _paths.VcRuntimesDirectory;
        Directory.CreateDirectory(folder);
        string bat = Path.Combine(folder, VcRuntimesService.ScriptFileName);
        File.WriteAllText(bat, "@echo off");
        File.WriteAllBytes(Path.Combine(folder, "vcredist2010_x64.exe"), [1, 2, 3]);
        var runner = new CaptureRunner(_ => throw new InvalidOperationException("Unexpected launch"));
        var queue = new InstallationQueueService(_paths, new AppAvailabilityService(_paths), runner, _logger);
        var item = new InstallQueueItem
        {
            Entry = new AppEntry
            {
                Id = "vc-runtimes",
                Name = "Visual C++ Runtimes",
                Path = _paths.ToPortablePath(bat).Path,
                IsRuntime = false
            },
            ProfileKey = ProfileKeys.Basic,
            RunAsAdmin = true
        };

        await queue.ExecuteQueueAsync([item], new InstallExecutionOptions(false));
        Assert.Equal(InstallItemStatus.BlockedSecurity, item.Status);
    }

    private VcRuntimesService CreateWithFixtureManifest(IProcessRunner runner)
    {
        var fixtureManifest = Directory.EnumerateFiles(_paths.VcRuntimesDirectory)
            .ToDictionary(file => Path.GetFileName(file),
                file =>
                {
                    byte[] bytes = File.ReadAllBytes(file);
                    return (bytes.LongLength, Convert.ToHexString(SHA256.HashData(bytes)));
                }, StringComparer.OrdinalIgnoreCase);

        return new VcRuntimesService(_paths, runner, _history, _logger, fixtureManifest);
    }

    public void Dispose()
    {
        if (Directory.Exists(_usbRoot))
        {
            Directory.Delete(_usbRoot, recursive: true);
        }
    }

    private sealed class CaptureRunner : IProcessRunner
    {
        private readonly Func<ProcessRunRequest, Action<string>?, ProcessRunResult> _fn;

        public CaptureRunner(Func<ProcessRunRequest, ProcessRunResult> fn)
            => _fn = (req, _) => fn(req);

        public CaptureRunner(Func<ProcessRunRequest, Action<string>?, ProcessRunResult> fn)
            => _fn = fn;

        public Task<ProcessRunResult> RunAndWaitAsync(
            ProcessRunRequest request,
            Action<string>? onOutputLine = null,
            CancellationToken waitCancellationToken = default)
            => Task.FromResult(_fn(request, onOutputLine));
    }
}

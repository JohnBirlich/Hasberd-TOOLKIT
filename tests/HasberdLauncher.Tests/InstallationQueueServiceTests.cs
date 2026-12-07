using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using Xunit;

namespace HasberdLauncher.Tests;

/// <summary>
/// Covers scenarios 12, 13, 14, 16, and 18:
/// - Sequential execution order, verified silent flags vs interactive fallback, own WorkingDirectory
/// - Exit code contract: 0=Succeeded, 3010=RebootRequired, 1602=Cancelled, null=LaunchedUnverified, non-zero=Failed
/// - Graceful queue stop (RequestStopAfterCurrent halts subsequent items, NEVER kills active installer)
/// - Persistent install-history.json saved in Data/Logs/
/// - Async non-blocking execution confirming caller responsiveness during and after long operations
/// </summary>
public sealed class InstallationQueueServiceTests : IDisposable
{
    private readonly string _usbRoot;
    private readonly PortablePathService _paths;
    private readonly FileLoggerService _logger;
    private readonly AppAvailabilityService _availability;

    public InstallationQueueServiceTests()
    {
        _usbRoot = Path.Combine(Path.GetTempPath(), $"hasberd-queue-{Guid.NewGuid():N}");
        string launcher = Path.Combine(_usbRoot, "PortableLauncher");
        Directory.CreateDirectory(launcher);
        _paths = new PortablePathService(launcher);
        _logger = new FileLoggerService(_paths);
        _availability = new AppAvailabilityService(_paths);
    }

    [Fact]
    public async Task ExecuteQueueAsync_RunsSequentiallyAppliesVerifiedSilentFlagsAndWritesHistory()
    {
        string ffDir = Path.Combine(_paths.ProgramsDirectory, "Shared", "Browsers", "Firefox", "Installer");
        string steamDir = Path.Combine(_paths.ProgramsDirectory, "Shared", "Other", "Steam", "Installer");
        string msiDir = Path.Combine(_paths.ProgramsDirectory, "Advanced", "Utilities", "Tool", "Installer");
        Directory.CreateDirectory(ffDir);
        Directory.CreateDirectory(steamDir);
        Directory.CreateDirectory(msiDir);

        string ffExe = Path.Combine(ffDir, "FirefoxSetup.exe");
        string steamExe = Path.Combine(steamDir, "SteamSetup.exe");
        string toolMsi = Path.Combine(msiDir, "tool.msi");
        File.WriteAllBytes(ffExe, [1]);
        File.WriteAllBytes(steamExe, [1]);
        File.WriteAllBytes(toolMsi, [1]);

        var recorded = new List<ProcessRunRequest>();
        var runner = new FakeProcessRunner(req =>
        {
            recorded.Add(req);
            if (req.FileName.EndsWith("FirefoxSetup.exe", StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(new ProcessRunResult(true, false, 0, null));
            if (req.FileName.EndsWith("SteamSetup.exe", StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(new ProcessRunResult(true, false, 3010, null));
            return Task.FromResult(new ProcessRunResult(true, false, null, null)); // delegated unverified
        });

        var service = new InstallationQueueService(
            _paths, _availability, runner, _logger,
            verification: new TrustedStubVerifier());

        var items = new List<InstallQueueItem>
        {
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                UseSilentMode = true,
                Entry = new AppEntry
                {
                    Id = "browser-firefox",
                    Name = "Mozilla Firefox",
                    ProgramType = "Installer",
                    MainExecutable = "../Programs/Shared/Browsers/Firefox/Installer/FirefoxSetup.exe",
                    SilentArguments = "/S",
                    SupportsSilentInstall = true
                }
            },
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                UseSilentMode = true, // must fall back to interactive because SupportsSilentInstall == false
                Entry = new AppEntry
                {
                    Id = "steam",
                    Name = "Steam",
                    ProgramType = "Installer",
                    MainExecutable = "../Programs/Shared/Other/Steam/Installer/SteamSetup.exe",
                    SilentArguments = "",
                    SupportsSilentInstall = false
                }
            },
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                UseSilentMode = false,
                Entry = new AppEntry
                {
                    Id = "missing-app",
                    Name = "Missing App",
                    ProgramType = "Installer",
                    MainExecutable = "../Programs/Basic/Utilities/Missing/Installer/setup.exe"
                }
            },
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                UseSilentMode = false,
                Entry = new AppEntry
                {
                    Id = "msi-tool",
                    Name = "MSI Tool",
                    ProgramType = "Installer",
                    MainExecutable = "../Programs/Advanced/Utilities/Tool/Installer/tool.msi"
                }
            }
        };

        InstallQueueProgress final = await service.ExecuteQueueAsync(
            items,
            new InstallExecutionOptions(PreferSilentWhenSupported: true, SkipMissingInstallers: true));

        Assert.False(final.IsRunning);
        Assert.Equal(3, recorded.Count);

        // 1. Firefox ran with documented /S and own WorkingDirectory
        Assert.Equal(ffExe, recorded[0].FileName);
        Assert.Equal("/S", recorded[0].Arguments);
        Assert.Equal(ffDir, recorded[0].WorkingDirectory);
        Assert.Equal(InstallItemStatus.Succeeded, items[0].Status);

        // 2. Steam fell back to interactive (no invented switch!), exit 3010 => reboot required
        Assert.Equal(steamExe, recorded[1].FileName);
        Assert.Equal(string.Empty, recorded[1].Arguments);
        Assert.Equal(steamDir, recorded[1].WorkingDirectory);
        Assert.Equal(InstallItemStatus.SucceededRebootRequired, items[1].Status);

        // 3. Missing installer skipped cleanly
        Assert.Equal(InstallItemStatus.SkippedMissing, items[2].Status);

        // 4. MSI launched via msiexec.exe; null exit code => LaunchedUnverified (NOT falsely Succeeded!)
        Assert.Contains("msiexec", recorded[2].FileName, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/i", recorded[2].Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(InstallItemStatus.LaunchedUnverified, items[3].Status);

        // Persistent history written in Data/Logs/install-history.json
        var history = service.LoadHistory();
        Assert.Equal(4, history.Count);
        Assert.True(File.Exists(_paths.InstallHistoryPath));
    }

    [Fact]
    public async Task ExecuteQueueAsync_HandlesFailureAndUserCancellationWithoutStoppingQueue()
    {
        string dir = Path.Combine(_paths.ProgramsDirectory, "Basic", "Utilities", "Err", "Installer");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "fail.exe"), [1]);
        File.WriteAllBytes(Path.Combine(dir, "cancel.exe"), [1]);

        int call = 0;
        var runner = new FakeProcessRunner(_ =>
        {
            call++;
            return Task.FromResult(call == 1
                ? new ProcessRunResult(true, false, 1603, "Fatal error")
                : new ProcessRunResult(true, false, 1602, null));
        });

        var service = new InstallationQueueService(
            _paths, _availability, runner, _logger,
            verification: new TrustedStubVerifier());
        var items = new List<InstallQueueItem>
        {
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                Entry = new AppEntry { Id = "a", Name = "FailApp", ProgramType = "Installer", MainExecutable = "../Programs/Basic/Utilities/Err/Installer/fail.exe" }
            },
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                Entry = new AppEntry { Id = "b", Name = "CancelApp", ProgramType = "Installer", MainExecutable = "../Programs/Basic/Utilities/Err/Installer/cancel.exe" }
            }
        };

        await service.ExecuteQueueAsync(items, new InstallExecutionOptions(false));

        Assert.Equal(InstallItemStatus.Failed, items[0].Status);
        Assert.Equal(1603, items[0].ExitCode);
        Assert.Equal(InstallItemStatus.CancelledByUser, items[1].Status);
        Assert.Equal(1602, items[1].ExitCode);
    }

    [Fact]
    public async Task RequestStopAfterCurrent_LetsRunningInstallerFinishAndStopsRemainingNonBlocking()
    {
        string dir = Path.Combine(_paths.ProgramsDirectory, "Shared", "Utilities", "Slow", "Installer");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "first.exe"), [1]);
        File.WriteAllBytes(Path.Combine(dir, "second.exe"), [1]);

        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowFirstExit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int launchedCount = 0;
        bool cancellationTriggeredOnActive = false;

        var runner = new FakeProcessRunner(async (req, ct) =>
        {
            launchedCount++;
            firstStarted.TrySetResult();
            using var reg = ct.Register(() => cancellationTriggeredOnActive = true);
            await allowFirstExit.Task;
            return new ProcessRunResult(true, false, 0, null);
        });

        var service = new InstallationQueueService(
            _paths, _availability, runner, _logger,
            verification: new TrustedStubVerifier());
        var items = new List<InstallQueueItem>
        {
            new()
            {
                ProfileKey = ProfileKeys.Advanced,
                Entry = new AppEntry { Id = "first", Name = "First", ProgramType = "Installer", MainExecutable = "../Programs/Shared/Utilities/Slow/Installer/first.exe" }
            },
            new()
            {
                ProfileKey = ProfileKeys.Advanced,
                Entry = new AppEntry { Id = "second", Name = "Second", ProgramType = "Installer", MainExecutable = "../Programs/Shared/Utilities/Slow/Installer/second.exe" }
            }
        };

        // Start long-running queue asynchronously (must NOT block caller thread!)
        Task<InstallQueueProgress> runTask = service.ExecuteQueueAsync(items, new InstallExecutionOptions(false));
        await firstStarted.Task;

        // Caller stays responsive while installer runs
        Assert.True(service.IsRunning);
        service.RequestStopAfterCurrent();
        Assert.True(service.IsStopRequested);

        // Allow running installer to complete naturally
        allowFirstExit.SetResult();
        InstallQueueProgress done = await runTask;

        Assert.False(service.IsRunning);
        Assert.False(done.IsRunning);
        Assert.False(cancellationTriggeredOnActive); // Never force-killed active installer!
        Assert.Equal(1, launchedCount);
        Assert.Equal(InstallItemStatus.Succeeded, items[0].Status);
        Assert.Equal(InstallItemStatus.StoppedBeforeStart, items[1].Status);
    }

    public void Dispose()
    {
        if (Directory.Exists(_usbRoot))
        {
            Directory.Delete(_usbRoot, recursive: true);
        }
    }

    private sealed class FakeProcessRunner : IProcessRunner
    {
        private readonly Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> _handler;

        public FakeProcessRunner(Func<ProcessRunRequest, Task<ProcessRunResult>> handler)
            => _handler = (req, _) => handler(req);

        public FakeProcessRunner(Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> handler)
            => _handler = handler;

        public Task<ProcessRunResult> RunAndWaitAsync(
            ProcessRunRequest request,
            Action<string>? onOutputLine = null,
            CancellationToken waitCancellationToken = default)
            => _handler(request, waitCancellationToken);
    }

    private sealed class TrustedStubVerifier : IFileVerificationService
    {
        public Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
            => Task.FromResult(new string('A', 64));

        public Task<FileVerificationResult> VerifyFileAsync(
            string filePath,
            string? expectedSha256 = null,
            string? expectedPublisher = null,
            CancellationToken cancellationToken = default)
        {
            bool exists = File.Exists(filePath);
            return Task.FromResult(new FileVerificationResult(
                filePath, exists, exists ? new FileInfo(filePath).Length : 0,
                new string('A', 64), expectedSha256,
                string.IsNullOrWhiteSpace(expectedSha256) ? null : true,
                exists ? SignatureStatus.ValidTrusted : SignatureStatus.FileNotFound,
                "CN=Trusted Stub", "CN=Root Stub", true, "Доверенная тестовая подпись"));
        }
    }
}

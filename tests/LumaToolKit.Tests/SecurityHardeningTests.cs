using System.IO.Compression;
using System.Security.Cryptography;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class SecurityHardeningTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly PortablePathService _paths;
    private readonly FileLoggerService _logger;
    private readonly AppAvailabilityService _availability;

    public SecurityHardeningTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"hasberd-sec-{Guid.NewGuid():N}");
        string launcherDir = Path.Combine(_tempRoot, "PortableLauncher");
        Directory.CreateDirectory(launcherDir);
        _paths = new PortablePathService(launcherDir);
        _logger = new FileLoggerService(_paths);
        _availability = new AppAvailabilityService(_paths);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, recursive: true);
        }
        catch { /* ignore temp cleanup */ }
    }

    [Theory]
    [InlineData(0x00000000u, SignatureStatus.ValidTrusted)]
    [InlineData(0x800B0100u, SignatureStatus.Unsigned)]
    [InlineData(0x800B0003u, SignatureStatus.Unsigned)]
    [InlineData(0x800B010Cu, SignatureStatus.Revoked)]
    [InlineData(0x800B010Eu, SignatureStatus.RevocationStatusUnknown)]
    [InlineData(0x80092012u, SignatureStatus.RevocationStatusUnknown)]
    [InlineData(0x80092013u, SignatureStatus.RevocationStatusUnknown)]
    [InlineData(0x800B0109u, SignatureStatus.UntrustedPublisher)]
    [InlineData(0x800B0111u, SignatureStatus.UntrustedPublisher)]
    [InlineData(0x80092026u, SignatureStatus.UntrustedPublisher)]
    [InlineData(0x800B010Au, SignatureStatus.UntrustedPublisher)]
    [InlineData(0x800B010Bu, SignatureStatus.UntrustedPublisher)]
    [InlineData(0x800B0110u, SignatureStatus.UntrustedPublisher)]
    [InlineData(0x80096010u, SignatureStatus.UntrustedOrInvalid)]
    [InlineData(0x80096004u, SignatureStatus.UntrustedOrInvalid)]
    [InlineData(0x800B0101u, SignatureStatus.UntrustedOrInvalid)]
    [InlineData(0x80096005u, SignatureStatus.UntrustedOrInvalid)]
    [InlineData(0x8009200Du, SignatureStatus.UntrustedOrInvalid)]
    [InlineData(0x800B0001u, SignatureStatus.Error)]
    [InlineData(0x800B0002u, SignatureStatus.Error)]
    [InlineData(0x800B0004u, SignatureStatus.Error)]
    public void ClassifyWinTrustResult_MapsDistinctStatusesAccurately(uint hresult, SignatureStatus expected)
    {
        var (status, diagnostic) = FileVerificationService.ClassifyWinTrustResult(hresult);
        Assert.Equal(expected, status);
        Assert.False(string.IsNullOrWhiteSpace(diagnostic));
    }

    [Fact]
    public void SecurityGatePolicy_EvaluatesAllVerificationOutcomesDeterministically()
    {
        static FileVerificationResult Make(
            SignatureStatus sig,
            bool exists = true,
            bool? hashMatch = null,
            bool? pubMatch = null,
            bool malformed = false,
            string? expectedPublisher = null) =>
            new("C:\\app.exe", exists, 100, new string('A', 64), hashMatch.HasValue ? new string('A', 64) : null,
                hashMatch, sig, "CN=Vendor", "CN=Root", pubMatch, "summary", null, null, malformed, expectedPublisher);

        // ValidTrusted + matching or absent hash -> Allowed
        Assert.Equal(ExecutionSecurityDecision.Allowed, SecurityGatePolicy.Evaluate(Make(SignatureStatus.ValidTrusted, hashMatch: true)).Decision);
        Assert.Equal(ExecutionSecurityDecision.Allowed, SecurityGatePolicy.Evaluate(Make(SignatureStatus.ValidTrusted, hashMatch: null)).Decision);

        // ValidTrusted + publisher mismatch when required -> BlockedUntrustedPublisher
        Assert.Equal(ExecutionSecurityDecision.BlockedUntrustedPublisher,
            SecurityGatePolicy.Evaluate(Make(SignatureStatus.ValidTrusted, pubMatch: false), requirePublisherMatch: true).Decision);
        Assert.Equal(ExecutionSecurityDecision.Allowed,
            SecurityGatePolicy.Evaluate(Make(SignatureStatus.ValidTrusted, pubMatch: true, expectedPublisher: "Vendor")).Decision);
        Assert.Equal(ExecutionSecurityDecision.BlockedUntrustedPublisher,
            SecurityGatePolicy.Evaluate(Make(SignatureStatus.ValidTrusted, pubMatch: false, expectedPublisher: "Vendor")).Decision);
        Assert.Equal(ExecutionSecurityDecision.BlockedUntrustedPublisher,
            SecurityGatePolicy.Evaluate(Make(SignatureStatus.ValidTrusted, pubMatch: null, expectedPublisher: "Vendor")).Decision);
        Assert.Equal(ExecutionSecurityDecision.BlockedUntrustedPublisher,
            SecurityGatePolicy.Evaluate(Make(SignatureStatus.Unsigned, expectedPublisher: "Vendor")).Decision);

        var unknownRevocation = SecurityGatePolicy.Evaluate(Make(SignatureStatus.RevocationStatusUnknown));
        Assert.Equal(ExecutionSecurityDecision.BlockedRevocationStatusUnknown, unknownRevocation.Decision);
        Assert.True(unknownRevocation.IsHardBlocked);

        // Unsigned -> RequiresUnsignedConfirmation (NOT hard-blocked, NOT immediately allowed)
        var unsigned = SecurityGatePolicy.Evaluate(Make(SignatureStatus.Unsigned));
        Assert.Equal(ExecutionSecurityDecision.RequiresUnsignedConfirmation, unsigned.Decision);
        Assert.True(unsigned.RequiresExplicitConfirmation);
        Assert.False(unsigned.IsHardBlocked);
        Assert.False(unsigned.IsAllowedImmediately);

        // Hard-blocked outcomes
        Assert.Equal(ExecutionSecurityDecision.BlockedHashMismatch, SecurityGatePolicy.Evaluate(Make(SignatureStatus.ValidTrusted, hashMatch: false)).Decision);
        Assert.Equal(ExecutionSecurityDecision.BlockedHashMismatch, SecurityGatePolicy.Evaluate(Make(SignatureStatus.ValidTrusted, malformed: true)).Decision);
        Assert.Equal(ExecutionSecurityDecision.BlockedInvalidOrRevokedSignature, SecurityGatePolicy.Evaluate(Make(SignatureStatus.Revoked)).Decision);
        Assert.Equal(ExecutionSecurityDecision.BlockedInvalidOrRevokedSignature, SecurityGatePolicy.Evaluate(Make(SignatureStatus.UntrustedOrInvalid)).Decision);
        Assert.Equal(ExecutionSecurityDecision.BlockedUntrustedPublisher, SecurityGatePolicy.Evaluate(Make(SignatureStatus.UntrustedPublisher)).Decision);
        Assert.Equal(ExecutionSecurityDecision.BlockedVerificationError, SecurityGatePolicy.Evaluate(Make(SignatureStatus.Error)).Decision);
        Assert.Equal(ExecutionSecurityDecision.BlockedVerificationError, SecurityGatePolicy.Evaluate(Make(SignatureStatus.NotChecked)).Decision);
        Assert.Equal(ExecutionSecurityDecision.BlockedVerificationError, SecurityGatePolicy.Evaluate(Make(SignatureStatus.UnsupportedOnPlatform)).Decision);
        Assert.Equal(ExecutionSecurityDecision.BlockedFileNotFound, SecurityGatePolicy.Evaluate(Make(SignatureStatus.FileNotFound, exists: false)).Decision);
    }

    [Theory]
    [InlineData("CN=Example Publisher, O=Example Corp, C=US", "example corp", true)]
    [InlineData("CN=Example Publisher, O=Example Corp, C=US", "EXAMPLE-CORP", true)]
    [InlineData("CN=Example Publisher, O=Example Corp, C=US", "Example", true)]
    [InlineData("CN=Example Publisher, O=Example Corp, C=US", "Example Corporation", true)]
    [InlineData("CN=Example Publisher, O=Example Corp, C=US", "Example Software", false)]
    [InlineData("CN=Other Publisher, O=Other Corp, C=US", "Example Corp", false)]
    public void PublisherMatching_UsesCompleteNormalizedX500Attributes(string subject, string expectedPublisher, bool expected)
    {
        Assert.Equal(expected, FileVerificationService.PublisherMatchesExpected(subject, expectedPublisher));
    }

    [Fact]
    public void PublisherMatching_ReturnsUnknownOnlyWhenNoExpectedPublisherWasConfigured()
    {
        Assert.Null(FileVerificationService.PublisherMatchesExpected("CN=Example", null));
        Assert.False(FileVerificationService.PublisherMatchesExpected(null, "Example"));
    }

    [Fact]
    public async Task FileVerificationService_Sha256_HandlesValidMismatchMissingAndMalformed()
    {
        string file = Path.Combine(_tempRoot, "sample.bin");
        byte[] data = "Luma-ToolKit-SECURITY-TEST"u8.ToArray();
        await File.WriteAllBytesAsync(file, data);
        string realSha = Convert.ToHexString(SHA256.HashData(data));

        var svc = new FileVerificationService();

        var ok = await svc.VerifyFileAsync(file, realSha.ToLowerInvariant());
        Assert.True(ok.FileExists);
        Assert.True(ok.HashMatches);
        Assert.False(ok.ExpectedHashMalformed);
        Assert.Equal(realSha, ok.ActualSha256);

        var mismatch = await svc.VerifyFileAsync(file, new string('0', 64));
        Assert.False(mismatch.HashMatches);
        Assert.False(mismatch.ExpectedHashMalformed);

        var missingHash = await svc.VerifyFileAsync(file, null);
        Assert.Null(missingHash.HashMatches);
        Assert.False(missingHash.ExpectedHashMalformed);
        Assert.Contains("эталон не задан", missingHash.Summary, StringComparison.OrdinalIgnoreCase);

        var malformed = await svc.VerifyFileAsync(file, "not-a-sha256");
        Assert.True(malformed.ExpectedHashMalformed);
        Assert.False(malformed.HashMatches);
        Assert.Equal(ExecutionSecurityDecision.BlockedHashMismatch, SecurityGatePolicy.Evaluate(malformed).Decision);

        var absent = await svc.VerifyFileAsync(Path.Combine(_tempRoot, "missing.exe"));
        Assert.False(absent.FileExists);
        Assert.Equal(SignatureStatus.FileNotFound, absent.SignatureStatus);
    }

    [Fact]
    public void UnsignedFileApprovalStore_IsStrictlyPerFileAndContentBound()
    {
        var store = new UnsignedFileApprovalStore();
        string fileA = Path.Combine(_tempRoot, "a.exe");
        string fileB = Path.Combine(_tempRoot, "b.exe");
        string sha1 = new('1', 64);
        string sha2 = new('2', 64);

        Assert.False(store.IsApproved(fileA, sha1));

        store.RecordApproval(fileA, sha1);
        Assert.True(store.IsApproved(fileA, sha1));
        Assert.True(store.IsApproved(fileA, sha1.ToLowerInvariant()));

        // Approving fileA NEVER approves fileB (even with identical SHA-256!)
        Assert.False(store.IsApproved(fileB, sha1));

        // Changing fileA's SHA-256 invalidates prior approval immediately
        Assert.False(store.IsApproved(fileA, sha2));

        // Null/empty hash never approves
        Assert.False(store.IsApproved(fileA, null));

        store.RevokeForFile(fileA);
        Assert.False(store.IsApproved(fileA, sha1));
    }

    [Fact]
    public async Task Queue_DefaultConstructor_CannotBypassSecurityGateForUnsignedFile()
    {
        string exe = CreateDummyExe("Shared/Utilities/Unsigned/Installer/unsigned.exe", "UNSIGNED-PAYLOAD"u8.ToArray());
        var runner = new RecordingRunner();

        // Construct with minimal 4 args (no confirmation callback) -> must fail closed and NEVER run process!
        var queue = new InstallationQueueService(_paths, _availability, runner, _logger);
        var item = MakeQueueItem("u1", "UnsignedTool", "../Programs/Shared/Utilities/Unsigned/Installer/unsigned.exe");

        await queue.ExecuteQueueAsync([item], new InstallExecutionOptions(false));

        Assert.Empty(runner.Launched);
        Assert.True(
            item.Status is InstallItemStatus.CancelledByUser or InstallItemStatus.BlockedSecurity,
            $"Expected fail-closed status, got {item.Status}: {item.StatusMessage}");
        Assert.True(File.Exists(exe));
    }

    [Fact]
    public async Task Queue_TrustedSignatureWithWrongExpectedPublisher_IsBlockedBeforeLaunch()
    {
        CreateDummyExe("Shared/Utilities/Publisher/Installer/app.exe", "SIGNED-BUT-WRONG-VENDOR"u8.ToArray());
        var runner = new RecordingRunner();
        var expectedSource = new SourceEntry { Id = "expected-vendor", Publisher = "Expected Vendor Ltd" };
        var queue = new InstallationQueueService(
            _paths,
            _availability,
            runner,
            _logger,
            sourceLookup: id => id == expectedSource.Id ? expectedSource : null,
            verification: new FixedStatusVerifier(SignatureStatus.ValidTrusted, publisherMatches: false));

        var item = MakeQueueItem("vendor-app", "Vendor App", "../Programs/Shared/Utilities/Publisher/Installer/app.exe");
        item.Entry.SourceId = expectedSource.Id;
        await queue.ExecuteQueueAsync([item], new InstallExecutionOptions(false));

        Assert.Empty(runner.Launched);
        Assert.Equal(InstallItemStatus.BlockedSecurity, item.Status);
        Assert.Contains("издатель", item.StatusMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Queue_UnsignedConfirmation_IsPerFile_AndRePromptsWhenFileChanges()
    {
        string exeA = CreateDummyExe("Shared/Utilities/U/Installer/a.exe", "VERSION-1"u8.ToArray());
        CreateDummyExe("Shared/Utilities/U/Installer/b.exe", "OTHER-APP"u8.ToArray());

        var promptedFiles = new List<string>();
        var approvals = new UnsignedFileApprovalStore();
        var verifier = new FixedStatusVerifier(SignatureStatus.Unsigned);
        var runner = new RecordingRunner();

        var queue = new InstallationQueueService(
            _paths, _availability, runner, _logger,
            verification: verifier,
            confirmUnsignedAsync: (item, assessment) =>
            {
                promptedFiles.Add(Path.GetFileName(assessment.Verification.FilePath));
                return Task.FromResult(true);
            },
            approvalStore: approvals);

        var itemA1 = MakeQueueItem("a", "App A", "../Programs/Shared/Utilities/U/Installer/a.exe");
        var itemB = MakeQueueItem("b", "App B", "../Programs/Shared/Utilities/U/Installer/b.exe");
        await queue.ExecuteQueueAsync([itemA1, itemB], new InstallExecutionOptions(false));

        // Both distinct files prompted separately — no global approval!
        Assert.Equal(["a.exe", "b.exe"], promptedFiles);
        Assert.Equal(2, runner.Launched.Count);

        // Re-running identical unchanged a.exe in same session reuses exact (path, sha256) approval
        var itemA2 = MakeQueueItem("a", "App A", "../Programs/Shared/Utilities/U/Installer/a.exe");
        await queue.ExecuteQueueAsync([itemA2], new InstallExecutionOptions(false));
        Assert.Equal(2, promptedFiles.Count);

        // Modifying 1 byte in a.exe changes SHA-256 -> MUST prompt again!
        File.WriteAllBytes(exeA, "VERSION-2"u8.ToArray());
        var itemA3 = MakeQueueItem("a", "App A", "../Programs/Shared/Utilities/U/Installer/a.exe");
        await queue.ExecuteQueueAsync([itemA3], new InstallExecutionOptions(false));
        Assert.Equal(["a.exe", "b.exe", "a.exe"], promptedFiles);
    }

    [Fact]
    public async Task Queue_UnsignedCancelledByUser_DoesNotLaunchProcess()
    {
        CreateDummyExe("Shared/Utilities/Cancel/Installer/tool.exe", "DATA"u8.ToArray());
        var runner = new RecordingRunner();
        var verifier = new FixedStatusVerifier(SignatureStatus.Unsigned);

        var queue = new InstallationQueueService(
            _paths, _availability, runner, _logger,
            verification: verifier,
            confirmUnsignedAsync: (_, _) => Task.FromResult(false));

        var item = MakeQueueItem("c", "CancelMe", "../Programs/Shared/Utilities/Cancel/Installer/tool.exe");
        var summary = await queue.ExecuteQueueAsync([item], new InstallExecutionOptions(false));

        Assert.Empty(runner.Launched);
        Assert.Equal(InstallItemStatus.CancelledByUser, item.Status);
        Assert.Equal(1, summary.SkippedCount);
    }

    [Theory]
    [InlineData(SignatureStatus.Revoked)]
    [InlineData(SignatureStatus.UntrustedOrInvalid)]
    [InlineData(SignatureStatus.UntrustedPublisher)]
    [InlineData(SignatureStatus.Error)]
    [InlineData(SignatureStatus.UnsupportedOnPlatform)]
    public async Task Queue_HardBlocksUntrustedRevokedInvalidAndErrorSignatures_EvenIfConfirmCallbackReturnsTrue(SignatureStatus badStatus)
    {
        CreateDummyExe("Shared/Utilities/Bad/Installer/bad.exe", "TAMPERED"u8.ToArray());
        bool confirmWasCalled = false;
        var runner = new RecordingRunner();
        var verifier = new FixedStatusVerifier(badStatus);

        var queue = new InstallationQueueService(
            _paths, _availability, runner, _logger,
            verification: verifier,
            confirmUnsignedAsync: (_, _) => { confirmWasCalled = true; return Task.FromResult(true); });

        var item = MakeQueueItem("bad", "BadApp", "../Programs/Shared/Utilities/Bad/Installer/bad.exe");
        var progress = await queue.ExecuteQueueAsync([item], new InstallExecutionOptions(false));

        Assert.False(confirmWasCalled);
        Assert.Empty(runner.Launched);
        Assert.Equal(InstallItemStatus.BlockedSecurity, item.Status);
        Assert.Equal(1, progress.FailedCount);
    }

    [Fact]
    public async Task Queue_HashMismatch_BlocksValidSignedFileWithoutRunning()
    {
        CreateDummyExe("Shared/Utilities/Hash/Installer/app.exe", "REAL"u8.ToArray());
        var runner = new RecordingRunner();
        var verifier = new FixedStatusVerifier(SignatureStatus.ValidTrusted);

        var queue = new InstallationQueueService(
            _paths, _availability, runner, _logger,
            verification: verifier,
            confirmUnsignedAsync: (_, _) => Task.FromResult(true));

        var item = MakeQueueItem("h", "HashApp", "../Programs/Shared/Utilities/Hash/Installer/app.exe");
        item.Entry.Sha256 = new string('F', 64); // wrong hash

        await queue.ExecuteQueueAsync([item], new InstallExecutionOptions(false));

        Assert.Empty(runner.Launched);
        Assert.Equal(InstallItemStatus.BlockedSecurity, item.Status);
    }

    [Fact]
    public async Task Queue_PreventsDuplicateConcurrentRunOnDoubleClick()
    {
        CreateDummyExe("Shared/Utilities/Dup/Installer/slow.exe", "SLOW"u8.ToArray());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int startCount = 0;

        var runner = new CallbackRunner(async _ =>
        {
            Interlocked.Increment(ref startCount);
            entered.TrySetResult();
            await release.Task;
            return new ProcessRunResult(true, false, 0, null);
        });

        var queue = new InstallationQueueService(
            _paths, _availability, runner, _logger,
            verification: new FixedStatusVerifier(SignatureStatus.ValidTrusted));

        var task1 = queue.ExecuteQueueAsync(
            [MakeQueueItem("s1", "Slow", "../Programs/Shared/Utilities/Dup/Installer/slow.exe")],
            new InstallExecutionOptions(false));

        await entered.Task;

        await Assert.ThrowsAsync<InvalidOperationException>(() => queue.ExecuteQueueAsync(
            [MakeQueueItem("s2", "Slow", "../Programs/Shared/Utilities/Dup/Installer/slow.exe")],
            new InstallExecutionOptions(false)));

        release.SetResult();
        await task1;
        Assert.Equal(1, startCount);
    }

    [Theory]
    [InlineData(SignatureStatus.Revoked)]
    [InlineData(SignatureStatus.UntrustedOrInvalid)]
    [InlineData(SignatureStatus.UntrustedPublisher)]
    [InlineData(SignatureStatus.Error)]
    public async Task MissingAppsDownload_DeletesUntrustedOrInvalidBinaryAndReturnsBlockedSecurity(SignatureStatus status)
    {
        var app = new AppEntry
        {
            Id = "demo-sec",
            Name = "DemoSec",
            Category = "Utilities",
            Profiles = [ProfileKeys.Advanced],
            ProgramType = "Installer",
            Path = "../Programs/Advanced/Utilities/DemoSec",
            MainExecutable = "../Programs/Advanced/Utilities/DemoSec/Installer/demo.exe",
            SourceId = "demo-sec"
        };
        var src = new SourceEntry
        {
            Id = "demo-sec",
            Name = "DemoSec",
            DirectDownloadUrl = "https://official.example/demo.exe",
            OfficialWebsite = "https://official.example"
        };

        string saved = string.Empty;
        var fakeDl = new StubDownloader((_, dest) =>
        {
            saved = dest;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest, "PAYLOAD"u8.ToArray());
            return new DownloadResult(true, false, dest, 7, null);
        });

        var svc = new MissingAppsDownloadService(
            _paths, _availability, new EmptyOnlineSearch(), fakeDl, new FixedStatusVerifier(status), _logger);

        var res = await svc.DownloadSingleMissingAsync(app, src);

        Assert.Equal(BatchDownloadItemStatus.BlockedSecurity, res.Status);
        Assert.False(File.Exists(saved));
    }

    [Theory]
    [InlineData(".exe", SignatureStatus.Revoked)]
    [InlineData(".msi", SignatureStatus.UntrustedOrInvalid)]
    [InlineData(".exe", SignatureStatus.ValidTrusted)]
    public async Task MissingAppsDownload_StagesDirectReplacementBeforeVerification(string extension, SignatureStatus status)
    {
        string filename = "setup" + extension;
        var app = new AppEntry
        {
            Id = "direct-staged",
            Name = "DirectStaged",
            Category = "Diagnostics",
            Profiles = [ProfileKeys.Advanced],
            ProgramType = "Installer",
            Path = "../Programs/Diagnostics/DirectStaged",
            MainExecutable = "../Programs/Diagnostics/DirectStaged/Installer/" + filename
        };
        var src = new SourceEntry { DirectDownloadUrl = "https://official.example/" + filename };
        string folder = Path.Combine(_paths.ProgramsDirectory, "Diagnostics", "DirectStaged", "Installer");
        Directory.CreateDirectory(folder);
        string previous = Path.Combine(folder, filename);
        File.WriteAllText(previous, "ORIGINAL");

        string? staged = null;
        var downloader = new StubDownloader((_, dest) =>
        {
            staged = dest;
            Assert.NotEqual(previous, dest);
            File.WriteAllText(dest, "REPLACEMENT");
            return new DownloadResult(true, false, dest, 11, null);
        });
        var verifier = new PerExtensionVerifier(ext =>
        {
            Assert.Equal(extension, ext);
            Assert.Equal("ORIGINAL", File.ReadAllText(previous));
            return status;
        });
        var service = new MissingAppsDownloadService(
            _paths, _availability, new EmptyOnlineSearch(), downloader, verifier, _logger);
        BatchDownloadItemResult result = await service.DownloadSingleMissingAsync(app, src,
            new BatchDownloadOptions(OverwriteExisting: true));

        Assert.NotNull(staged);
        Assert.False(File.Exists(staged));
        Assert.Equal(status == SignatureStatus.ValidTrusted ? BatchDownloadItemStatus.Downloaded :
            BatchDownloadItemStatus.BlockedSecurity, result.Status);
        if (result.IsSuccess) Assert.Equal(previous, result.SavedFilePath);
        Assert.Equal(status == SignatureStatus.ValidTrusted ? "REPLACEMENT" : "ORIGINAL", File.ReadAllText(previous));
    }

    [Theory]
    [InlineData(SignatureStatus.Revoked, true)]
    [InlineData(SignatureStatus.Revoked, false)]
    [InlineData(SignatureStatus.ValidTrusted, true)]
    [InlineData(SignatureStatus.ValidTrusted, false)]
    public async Task MissingAppsDownload_StagesZipBeforeReplacingExistingFiles(SignatureStatus payloadStatus, bool extract)
    {
        var app = new AppEntry
        {
            Id = "zip-sec",
            Name = "ZipSec",
            Category = "Diagnostics",
            Profiles = [ProfileKeys.Advanced],
            ProgramType = "Portable",
            Path = "../Programs/Diagnostics/ZipSec",
            MainExecutable = "../Programs/Diagnostics/ZipSec/Portable/tool.exe",
            SourceId = "zip-sec"
        };

        string srcZip = Path.Combine(_tempRoot, "fixture.zip");
        using (var z = ZipFile.Open(srcZip, ZipArchiveMode.Create))
        {
            using (var s = z.CreateEntry("tool.exe").Open())
                s.Write("NEW-PROGRAM"u8);
            using (var s = z.CreateEntry("secondary.msi").Open())
                s.Write("SECONDARY-INSTALLER"u8);
            using (var s = z.CreateEntry("settings.txt").Open())
                s.Write("NEW-SETTINGS"u8);
        }
        byte[] zipBytes = File.ReadAllBytes(srcZip);
        var src = new SourceEntry
        {
            Id = "zip-sec",
            Name = "ZipSec",
            DirectDownloadUrl = "https://official.example/tool.zip",
            OfficialWebsite = "https://official.example",
            Sha256 = Convert.ToHexString(SHA256.HashData(zipBytes))
        };

        string folder = Path.Combine(_paths.ProgramsDirectory, "Diagnostics", "ZipSec", "Portable");
        Directory.CreateDirectory(folder);
        string originalExe = Path.Combine(folder, "tool.exe");
        string originalSettings = Path.Combine(folder, "settings.txt");
        string originalArchive = Path.Combine(folder, "tool.zip");
        File.WriteAllText(originalExe, "ORIGINAL-PROGRAM");
        File.WriteAllText(originalSettings, "ORIGINAL-SETTINGS");
        File.WriteAllText(originalArchive, "ORIGINAL-ARCHIVE");

        string stagedZip = string.Empty;
        using var realExtractor = new DownloadService(_paths, _logger);
        var fakeDl = new StubDownloader((_, dest) =>
        {
            stagedZip = dest;
            Assert.NotEqual(originalArchive, stagedZip);
            File.Copy(srcZip, dest, overwrite: false);
            return new DownloadResult(true, false, dest, zipBytes.Length, null);
        }, realExtractor);

        var verifier = new PerExtensionVerifier(ext =>
        {
            Assert.Equal("ORIGINAL-PROGRAM", File.ReadAllText(originalExe));
            Assert.Equal("ORIGINAL-SETTINGS", File.ReadAllText(originalSettings));
            Assert.Equal("ORIGINAL-ARCHIVE", File.ReadAllText(originalArchive));
            return ext switch
            {
                ".zip" => SignatureStatus.Unsigned,
                ".msi" => payloadStatus,
                _ => SignatureStatus.ValidTrusted
            };
        });

        var svc = new MissingAppsDownloadService(
            _paths, _availability, new EmptyOnlineSearch(), fakeDl, verifier, _logger);

        var res = await svc.DownloadSingleMissingAsync(app, src,
            new BatchDownloadOptions(OverwriteExisting: true, AutoExtractPortableZips: extract));

        Assert.NotEmpty(stagedZip);
        Assert.False(File.Exists(stagedZip));
        Assert.Empty(Directory.GetDirectories(Path.GetDirectoryName(folder)!, ".luma-download-*"));
        if (payloadStatus == SignatureStatus.Revoked)
        {
            Assert.Equal(BatchDownloadItemStatus.BlockedSecurity, res.Status);
            Assert.Equal("ORIGINAL-PROGRAM", File.ReadAllText(originalExe));
            Assert.Equal("ORIGINAL-SETTINGS", File.ReadAllText(originalSettings));
            Assert.Equal("ORIGINAL-ARCHIVE", File.ReadAllText(originalArchive));
        }
        else
        {
            Assert.Equal(BatchDownloadItemStatus.Downloaded, res.Status);
            Assert.Equal(extract ? originalExe : originalArchive, res.Verification?.FilePath);
            Assert.Equal(extract ? "NEW-PROGRAM" : "ORIGINAL-PROGRAM", File.ReadAllText(originalExe));
            Assert.Equal(extract ? "NEW-SETTINGS" : "ORIGINAL-SETTINGS", File.ReadAllText(originalSettings));
            Assert.Equal(extract, File.Exists(Path.Combine(folder, "secondary.msi")));
            if (extract)
                Assert.Equal(Convert.ToHexString(SHA256.HashData("NEW-PROGRAM"u8)), res.ExpectedSha256);
            else
                Assert.Null(res.ExpectedSha256);
            Assert.Equal(zipBytes, File.ReadAllBytes(originalArchive));
        }
    }

    [Fact]
    public void ZipInstallStaging_CancelsAndRefusesConflictsBeforeChangingExistingFiles()
    {
        string folder = Path.Combine(_tempRoot, "installed");
        Directory.CreateDirectory(folder);
        string existing = Path.Combine(folder, "settings.txt");
        File.WriteAllText(existing, "original");

        using var download = new DownloadService(_paths, _logger);
        using var zip = new ZipInstallStaging(folder, "bundle.zip");
        using (var archive = ZipFile.Open(zip.DownloadPath, ZipArchiveMode.Create))
        {
            using (var stream = archive.CreateEntry("new.txt").Open()) stream.Write("new"u8);
            using (var stream = archive.CreateEntry("settings.txt").Open()) stream.Write("replacement"u8);
        }

        Assert.True(zip.Extract(download).Success);
        Assert.Throws<IOException>(() => zip.Commit(overwriteExisting: false, CancellationToken.None));
        Assert.Throws<OperationCanceledException>(() => zip.Commit(overwriteExisting: true, new CancellationToken(canceled: true)));
        Assert.Equal("original", File.ReadAllText(existing));
        Assert.False(File.Exists(zip.CommittedArchivePath));
        Assert.False(File.Exists(Path.Combine(folder, "new.txt")));
    }

    [Fact]
    public async Task MissingAppsDownload_KeepsUnsignedExeWithExplicitUnsignedBadge()
    {
        var app = new AppEntry
        {
            Id = "uns-app",
            Name = "UnsignedPortable",
            Category = "Utilities",
            Profiles = [ProfileKeys.Advanced],
            ProgramType = "Portable",
            Path = "../Programs/Advanced/Utilities/UnsignedPortable",
            MainExecutable = "../Programs/Advanced/Utilities/UnsignedPortable/Portable/tool.exe",
            SourceId = "uns-app"
        };
        var src = new SourceEntry
        {
            Id = "uns-app",
            Name = "UnsignedPortable",
            DirectDownloadUrl = "https://official.example/tool.exe",
            OfficialWebsite = "https://official.example"
        };

        var fakeDl = new StubDownloader((_, dest) =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest, "UNSIGNED-OK"u8.ToArray());
            return new DownloadResult(true, false, dest, 11, null);
        });

        var svc = new MissingAppsDownloadService(
            _paths, _availability, new EmptyOnlineSearch(), fakeDl, new FixedStatusVerifier(SignatureStatus.Unsigned), _logger);

        var res = await svc.DownloadSingleMissingAsync(app, src);

        Assert.Equal(BatchDownloadItemStatus.Downloaded, res.Status);
        Assert.Equal(SignatureStatus.Unsigned, res.Verification?.SignatureStatus);
        Assert.Contains("без подписи", res.StatusBadgeText, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(res.SavedFilePath!));
    }

    private string CreateDummyExe(string relFromPrograms, byte[] bytes)
    {
        string full = Path.Combine(_paths.ProgramsDirectory, relFromPrograms.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
        return full;
    }

    private static InstallQueueItem MakeQueueItem(string id, string name, string mainExe) => new()
    {
        ProfileKey = ProfileKeys.Advanced,
        Entry = new AppEntry
        {
            Id = id,
            Name = name,
            ProgramType = "Installer",
            MainExecutable = mainExe
        }
    };

    private sealed class RecordingRunner : IProcessRunner
    {
        public List<string> Launched { get; } = [];
        public Task<ProcessRunResult> RunAndWaitAsync(ProcessRunRequest request, Action<string>? onOutputLine = null, CancellationToken waitCancellationToken = default)
        {
            Launched.Add(request.FileName);
            return Task.FromResult(new ProcessRunResult(true, false, 0, null));
        }
    }

    private sealed class CallbackRunner(Func<ProcessRunRequest, Task<ProcessRunResult>> fn) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAndWaitAsync(ProcessRunRequest request, Action<string>? onOutputLine = null, CancellationToken waitCancellationToken = default)
            => fn(request);
    }

    private sealed class FixedStatusVerifier(SignatureStatus status, bool? publisherMatches = true) : IFileVerificationService
    {
        public async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
            => Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(filePath, cancellationToken)));

        public async Task<FileVerificationResult> VerifyFileAsync(string filePath, string? expectedSha256 = null, string? expectedPublisher = null, CancellationToken cancellationToken = default)
        {
            if (!File.Exists(filePath))
            {
                return new FileVerificationResult(filePath, false, 0, null, expectedSha256, null, SignatureStatus.FileNotFound, null, null, null, "Not found");
            }
            string sha = await ComputeSha256Async(filePath, cancellationToken);
            bool? match = string.IsNullOrWhiteSpace(expectedSha256)
                ? null
                : string.Equals(sha, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase);
            return new FileVerificationResult(
                filePath, true, new FileInfo(filePath).Length, sha, expectedSha256, match,
                status, "CN=Stub", "CN=Root", publisherMatches, $"Status={status}",
                ExpectedPublisher: expectedPublisher);
        }
    }

    private sealed class PerExtensionVerifier(Func<string, SignatureStatus> selector) : IFileVerificationService
    {
        public async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
            => Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(filePath, cancellationToken)));

        public async Task<FileVerificationResult> VerifyFileAsync(string filePath, string? expectedSha256 = null, string? expectedPublisher = null, CancellationToken cancellationToken = default)
        {
            string sha = await ComputeSha256Async(filePath, cancellationToken);
            bool? match = string.IsNullOrWhiteSpace(expectedSha256)
                ? null
                : string.Equals(sha, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase);
            SignatureStatus st = selector(Path.GetExtension(filePath));
            return new FileVerificationResult(filePath, true, new FileInfo(filePath).Length, sha, expectedSha256, match, st, "CN=Stub", "CN=Root", true, $"Status={st}");
        }
    }

    private sealed class EmptyOnlineSearch : IOnlineAppSearchService
    {
        public Task<OnlineResolveResult> ResolveAppOnlineAsync(AppEntry app, SourceEntry? source, CancellationToken cancellationToken = default)
            => Task.FromResult(new OnlineResolveResult(false, app.Id, app.Name, false, string.Empty, source?.OfficialWebsite ?? string.Empty, [], [], string.Empty));
        public Task<IReadOnlyList<OnlineSearchResultItem>> SearchOnlineAsync(string query, IReadOnlyList<SourceEntry> localSources, IReadOnlyList<AppEntry> localApps, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OnlineSearchResultItem>>([]);
        public Task<IReadOnlyList<OnlineDownloadCandidate>> ResolveGitHubReleaseAsync(string ownerRepo, bool preferPortable, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OnlineDownloadCandidate>>([]);
        public Task<IReadOnlyList<OnlineDownloadCandidate>> ResolveWingetPackageAsync(string wingetId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OnlineDownloadCandidate>>([]);
        public string BuildWebSearchUrl(string query, string engineKey = "google") => "https://example.org";
        public void Dispose() { }
    }

    private sealed class StubDownloader(Func<string, string, DownloadResult> handler, IDownloadService? extractor = null) : IDownloadService
    {
        public Task<RemoteFileProbeResult> ProbeAsync(string url, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<DownloadResult> DownloadFileAsync(string url, string destinationFilePath, IProgress<DownloadProgressInfo>? progress = null, CancellationToken cancellationToken = default)
            => Task.FromResult(handler(url, destinationFilePath));
        public ZipExtractResult ExtractZipSafely(string zipFilePath, string destinationFolder, bool deleteArchiveAfterExtract = false, ZipConflictPolicy conflictPolicy = ZipConflictPolicy.Overwrite)
            => extractor is not null
                ? extractor.ExtractZipSafely(zipFilePath, destinationFolder, deleteArchiveAfterExtract, conflictPolicy)
                : new ZipExtractResult(false, destinationFolder, 0, [], "Not used");
    }
}

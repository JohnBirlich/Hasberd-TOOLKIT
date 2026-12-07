namespace HasberdLauncher.Core.Services;

/// <summary>
/// Request describing an installer or batch script execution.
/// </summary>
public sealed record ProcessRunRequest(
    string FileName,
    string Arguments,
    string WorkingDirectory,
    bool RunAsAdmin,
    bool CaptureOutput);

/// <summary>
/// Outcome returned after awaiting process completion (without force-killing).
/// </summary>
public sealed record ProcessRunResult(
    bool Started,
    bool CancelledByUac,
    int? ExitCode,
    string? ErrorMessage,
    string CapturedOutput = "");

/// <summary>
/// Injectable process execution boundary enabling deterministic unit tests
/// for installation queues and Visual C++ runtime execution without executing real installers.
/// </summary>
public interface IProcessRunner
{
    Task<ProcessRunResult> RunAndWaitAsync(
        ProcessRunRequest request,
        Action<string>? onOutputLine = null,
        CancellationToken waitCancellationToken = default);
}

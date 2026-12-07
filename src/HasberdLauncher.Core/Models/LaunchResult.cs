namespace HasberdLauncher.Core.Models;

/// <summary>
/// Outcome status when launching a portable executable.
/// </summary>
public enum LaunchStatus
{
    Success = 0,
    FileNotFound = 1,
    InvalidPath = 2,
    CancelledByUser = 3,
    AccessDenied = 4,
    DriveUnavailable = 5,
    Error = 6
}

/// <summary>
/// Detailed result of an application launch request.
/// </summary>
public sealed record LaunchResult(
    LaunchStatus Status,
    string Message,
    string? ResolvedPath = null,
    string? WorkingDirectory = null,
    int? ProcessId = null,
    int? NativeErrorCode = null)
{
    public bool IsSuccess => Status == LaunchStatus.Success;
}

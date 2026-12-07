using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Manages sequential installation queues and persists installation history to Data/Logs/install-history.json.
/// Never force-kills running installers, never invents silent switches, and never equates launch with success.
/// </summary>
public interface IInstallationQueueService
{
    bool IsRunning { get; }
    bool IsStopRequested { get; }

    /// <summary>
    /// Requests the active queue to halt before starting the next item.
    /// The currently running installer is allowed to finish normally and is NEVER force-killed.
    /// </summary>
    void RequestStopAfterCurrent();

    /// <summary>
    /// Executes queued items sequentially from their own WorkingDirectory, recording progress and persistent history.
    /// </summary>
    Task<InstallQueueProgress> ExecuteQueueAsync(
        IReadOnlyList<InstallQueueItem> items,
        InstallExecutionOptions options,
        IProgress<InstallQueueProgress>? progress = null,
        Action<InstallQueueItem>? onItemUpdated = null);

    /// <summary>
    /// Loads persistent history entries from Data/Logs/install-history.json (newest first).
    /// </summary>
    IReadOnlyList<InstallHistoryRecord> LoadHistory();

    /// <summary>
    /// Appends a single history record (e.g. from Visual C++ Runtimes execution).
    /// </summary>
    void AppendHistoryRecord(InstallHistoryRecord record);

    /// <summary>
    /// Clears persistent installation history.
    /// </summary>
    bool ClearHistory(out string? errorMessage);
}

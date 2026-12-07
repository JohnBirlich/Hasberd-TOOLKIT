using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Thread-safe portable log service writing daily logs into Data/Logs next to HASBERD.exe.
/// </summary>
public interface ILoggerService
{
    /// <summary>Total number of error entries recorded in the current launcher session.</summary>
    int SessionErrorCount { get; }

    /// <summary>Raised whenever a new entry is appended to the log.</summary>
    event EventHandler<LogEntry>? EntryLogged;

    void Info(string source, string message);
    void Warn(string source, string message);
    void Error(string source, string message, Exception? exception = null);

    /// <summary>Lists available daily log files ordered newest-first.</summary>
    IReadOnlyList<string> GetLogFiles();

    /// <summary>Reads and parses entries from the specified log file (or today's log if null).</summary>
    IReadOnlyList<LogEntry> ReadEntries(string? logFilePath = null);

    /// <summary>Deletes log files older than retentionDays.</summary>
    int CleanupOldLogs(int retentionDays);

    /// <summary>Clears the specified log file contents.</summary>
    bool ClearLogFile(string logFilePath);

    /// <summary>Resets the in-memory session error badge counter.</summary>
    void ResetSessionErrorCount();
}

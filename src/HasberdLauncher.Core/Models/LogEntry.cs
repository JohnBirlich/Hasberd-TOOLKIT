namespace HasberdLauncher.Core.Models;

/// <summary>
/// Severity levels supported by the portable file logger.
/// </summary>
public enum LogLevel
{
    Info = 0,
    Warning = 1,
    Error = 2
}

/// <summary>
/// Structured representation of a line in a launcher daily log file.
/// </summary>
public sealed record LogEntry(
    string Timestamp,
    LogLevel Level,
    string LevelText,
    string Source,
    string Message,
    string RawLine);

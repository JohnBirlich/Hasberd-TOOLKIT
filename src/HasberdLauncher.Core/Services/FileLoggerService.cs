using System.Globalization;
using System.Text;
using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Writes structured daily UTF-8 logs to Data/Logs/launcher-YYYY-MM-DD.log.
/// Never throws on read-only or disconnected USB media so logging never crashes the app.
/// </summary>
public sealed class FileLoggerService : ILoggerService
{
    private const string FilePrefix = "launcher-";
    private const string FileExtension = ".log";
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly IPathService _paths;
    private readonly Lock _sync = new();
    private readonly List<LogEntry> _memoryFallback = [];
    private int _sessionErrorCount;

    public FileLoggerService(IPathService paths)
    {
        _paths = paths;
    }

    public int SessionErrorCount => Volatile.Read(ref _sessionErrorCount);

    public event EventHandler<LogEntry>? EntryLogged;

    public void Info(string source, string message) => Write(LogLevel.Info, source, message, null);

    public void Warn(string source, string message) => Write(LogLevel.Warning, source, message, null);

    public void Error(string source, string message, Exception? exception = null) =>
        Write(LogLevel.Error, source, message, exception);

    public string GetCurrentLogFilePath()
    {
        string fileName = $"{FilePrefix}{DateTime.Now:yyyy-MM-dd}{FileExtension}";
        return Path.Combine(_paths.LogsDirectory, fileName);
    }

    public IReadOnlyList<string> GetLogFiles()
    {
        try
        {
            if (!Directory.Exists(_paths.LogsDirectory))
            {
                return [];
            }

            return Directory.EnumerateFiles(_paths.LogsDirectory, $"{FilePrefix}*{FileExtension}")
                .OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch
        {
            return [];
        }
    }

    public IReadOnlyList<LogEntry> ReadEntries(string? logFilePath = null)
    {
        string targetPath = string.IsNullOrWhiteSpace(logFilePath)
            ? GetCurrentLogFilePath()
            : logFilePath;

        lock (_sync)
        {
            try
            {
                if (!File.Exists(targetPath))
                {
                    return string.Equals(targetPath, GetCurrentLogFilePath(), StringComparison.OrdinalIgnoreCase)
                        ? _memoryFallback.ToArray()
                        : [];
                }

                using var stream = new FileStream(targetPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream, Utf8NoBom);

                var entries = new List<LogEntry>();
                string? line;
                while ((line = reader.ReadLine()) is not null)
                {
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    entries.Add(ParseLine(line));
                }

                return entries;
            }
            catch
            {
                return _memoryFallback.ToArray();
            }
        }
    }

    public int CleanupOldLogs(int retentionDays)
    {
        int clampedDays = Math.Clamp(retentionDays, 1, 90);
        DateOnly cutoff = DateOnly.FromDateTime(DateTime.Now.Date.AddDays(-clampedDays));
        int deleted = 0;

        try
        {
            if (!Directory.Exists(_paths.LogsDirectory))
            {
                return 0;
            }

            foreach (string file in Directory.EnumerateFiles(_paths.LogsDirectory, $"{FilePrefix}*{FileExtension}"))
            {
                string fileName = Path.GetFileNameWithoutExtension(file);
                if (fileName.Length <= FilePrefix.Length)
                {
                    continue;
                }

                string datePart = fileName[FilePrefix.Length..];
                if (DateOnly.TryParseExact(datePart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fileDate) &&
                    fileDate < cutoff)
                {
                    try
                    {
                        File.Delete(file);
                        deleted++;
                    }
                    catch
                    {
                        // Skip locked or protected file.
                    }
                }
            }
        }
        catch
        {
            // Ignore IO errors during background cleanup.
        }

        return deleted;
    }

    public bool ClearLogFile(string logFilePath)
    {
        if (string.IsNullOrWhiteSpace(logFilePath))
        {
            return false;
        }

        lock (_sync)
        {
            try
            {
                if (File.Exists(logFilePath))
                {
                    File.WriteAllText(logFilePath, string.Empty, Utf8NoBom);
                }

                if (string.Equals(logFilePath, GetCurrentLogFilePath(), StringComparison.OrdinalIgnoreCase))
                {
                    _memoryFallback.Clear();
                }

                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public void ResetSessionErrorCount() => Interlocked.Exchange(ref _sessionErrorCount, 0);

    private void Write(LogLevel level, string source, string message, Exception? exception)
    {
        string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        string levelText = level switch
        {
            LogLevel.Info => "INFO",
            LogLevel.Warning => "WARN",
            LogLevel.Error => "ERROR",
            _ => "INFO"
        };

        string safeSource = string.IsNullOrWhiteSpace(source) ? "App" : source.Trim();
        string fullMessage = SanitizeSingleLine(message);

        if (exception is not null)
        {
            string exSummary = $"{exception.GetType().Name}: {SanitizeSingleLine(exception.Message)}";
            fullMessage = string.IsNullOrEmpty(fullMessage) ? exSummary : $"{fullMessage} | {exSummary}";
        }

        string rawLine = $"[{timestamp}] [{levelText,-5}] [{safeSource}] {fullMessage}";
        var entry = new LogEntry(timestamp, level, levelText, safeSource, fullMessage, rawLine);

        if (level == LogLevel.Error)
        {
            Interlocked.Increment(ref _sessionErrorCount);
        }

        lock (_sync)
        {
            if (_memoryFallback.Count >= 500)
            {
                _memoryFallback.RemoveAt(0);
            }

            _memoryFallback.Add(entry);

            try
            {
                Directory.CreateDirectory(_paths.LogsDirectory);
                string filePath = GetCurrentLogFilePath();
                File.AppendAllText(filePath, rawLine + Environment.NewLine, Utf8NoBom);
            }
            catch
            {
                // Keep in-memory copy when drive is detached or read-only.
            }
        }

        EntryLogged?.Invoke(this, entry);
    }

    private static LogEntry ParseLine(string line)
    {
        // Format: [2026-12-07 14:22:10] [ERROR] [Launcher] Message text
        if (line.Length > 22 && line[0] == '[')
        {
            int firstClose = line.IndexOf(']');
            int secondOpen = firstClose > 0 ? line.IndexOf('[', firstClose + 1) : -1;
            int secondClose = secondOpen > 0 ? line.IndexOf(']', secondOpen + 1) : -1;
            int thirdOpen = secondClose > 0 ? line.IndexOf('[', secondClose + 1) : -1;
            int thirdClose = thirdOpen > 0 ? line.IndexOf(']', thirdOpen + 1) : -1;

            if (firstClose > 0 && secondClose > secondOpen && thirdClose > thirdOpen)
            {
                string timestamp = line[1..firstClose].Trim();
                string rawLevel = line[(secondOpen + 1)..secondClose].Trim().ToUpperInvariant();
                string source = line[(thirdOpen + 1)..thirdClose].Trim();
                string message = thirdClose + 1 < line.Length ? line[(thirdClose + 1)..].Trim() : string.Empty;

                LogLevel level = rawLevel switch
                {
                    "ERROR" => LogLevel.Error,
                    "WARN" or "WARNING" => LogLevel.Warning,
                    _ => LogLevel.Info
                };

                return new LogEntry(timestamp, level, rawLevel, source, message, line);
            }
        }

        return new LogEntry(string.Empty, LogLevel.Info, "INFO", "Raw", line, line);
    }

    private static string SanitizeSingleLine(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value
            .Replace("\r\n", " ⏎ ", StringComparison.Ordinal)
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Trim();
    }
}

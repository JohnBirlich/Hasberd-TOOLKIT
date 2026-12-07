using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;

namespace HasberdLauncher.ViewModels;

public sealed record LogFileItem(string FileName, string FullPath);

public sealed record LogEntryRow(
    string Timestamp,
    LogLevel Level,
    string LevelText,
    string Source,
    string Message,
    string RawLine,
    string BadgeColorHex,
    string BadgeBgHex);

/// <summary>
/// ViewModel for the built-in dark event & error log viewer reading Data/Logs/*.log.
/// </summary>
public sealed class LogsViewModel : ObservableObject
{
    private readonly ILoggerService _logger;
    private readonly IPathService _paths;
    private readonly IProgramLauncherService _launcher;
    private readonly int _retentionDays;

    private IReadOnlyList<LogEntry> _allCurrentEntries = [];
    private LogFileItem? _selectedLogFile;
    private string _selectedLevelFilter = "All";
    private string _searchText = string.Empty;
    private string _statusMessage = string.Empty;
    private int _totalCount;
    private int _errorCount;
    private int _warningCount;

    public LogsViewModel(
        ILoggerService logger,
        IPathService paths,
        IProgramLauncherService launcher,
        int retentionDays)
    {
        _logger = logger;
        _paths = paths;
        _launcher = launcher;
        _retentionDays = retentionDays;

        RefreshCommand = new RelayCommand(ReloadFilesAndEntries);
        SetLevelFilterCommand = new RelayCommand<string>(level =>
        {
            if (!string.IsNullOrWhiteSpace(level))
            {
                SelectedLevelFilter = level;
            }
        });
        CopyAllCommand = new RelayCommand(CopyFilteredEntries, () => Entries.Count > 0);
        ClearCurrentLogCommand = new RelayCommand(ClearCurrentLog, () => SelectedLogFile is not null);
        CleanupOldLogsCommand = new RelayCommand(CleanupOldLogs);
        OpenLogsFolderCommand = new RelayCommand(OpenLogsFolder);
        CloseCommand = new RelayCommand(() => CloseRequested?.Invoke());

        _logger.ResetSessionErrorCount();
        ReloadFilesAndEntries();
    }

    public event Action? CloseRequested;

    public ObservableCollection<LogFileItem> LogFiles { get; } = [];
    public ObservableCollection<LogEntryRow> Entries { get; } = [];

    public string LogsDirectory => _paths.LogsDirectory;

    public LogFileItem? SelectedLogFile
    {
        get => _selectedLogFile;
        set
        {
            if (SetProperty(ref _selectedLogFile, value))
            {
                LoadSelectedFileEntries();
            }
        }
    }

    public string SelectedLevelFilter
    {
        get => _selectedLevelFilter;
        set
        {
            if (SetProperty(ref _selectedLevelFilter, value))
            {
                OnPropertyChanged(nameof(IsFilterAll));
                OnPropertyChanged(nameof(IsFilterError));
                OnPropertyChanged(nameof(IsFilterWarning));
                OnPropertyChanged(nameof(IsFilterInfo));
                ApplyFilter();
            }
        }
    }

    public bool IsFilterAll => SelectedLevelFilter == "All";
    public bool IsFilterError => SelectedLevelFilter == "Error";
    public bool IsFilterWarning => SelectedLevelFilter == "Warning";
    public bool IsFilterInfo => SelectedLevelFilter == "Info";

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                ApplyFilter();
            }
        }
    }

    public int TotalCount
    {
        get => _totalCount;
        private set => SetProperty(ref _totalCount, value);
    }

    public int ErrorCount
    {
        get => _errorCount;
        private set => SetProperty(ref _errorCount, value);
    }

    public int WarningCount
    {
        get => _warningCount;
        private set => SetProperty(ref _warningCount, value);
    }

    public bool IsEmpty => Entries.Count == 0;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public ICommand RefreshCommand { get; }
    public ICommand SetLevelFilterCommand { get; }
    public ICommand CopyAllCommand { get; }
    public ICommand ClearCurrentLogCommand { get; }
    public ICommand CleanupOldLogsCommand { get; }
    public ICommand OpenLogsFolderCommand { get; }
    public ICommand CloseCommand { get; }

    private void ReloadFilesAndEntries()
    {
        string? previousPath = SelectedLogFile?.FullPath;
        LogFiles.Clear();

        foreach (string file in _logger.GetLogFiles())
        {
            LogFiles.Add(new LogFileItem(Path.GetFileName(file), file));
        }

        if (LogFiles.Count > 0)
        {
            SelectedLogFile = LogFiles.FirstOrDefault(f =>
                string.Equals(f.FullPath, previousPath, StringComparison.OrdinalIgnoreCase)) ?? LogFiles[0];
        }
        else
        {
            SelectedLogFile = null;
            _allCurrentEntries = _logger.ReadEntries(null);
            UpdateCounts();
            ApplyFilter();
        }
    }

    private void LoadSelectedFileEntries()
    {
        _allCurrentEntries = _logger.ReadEntries(SelectedLogFile?.FullPath);
        UpdateCounts();
        ApplyFilter();
    }

    private void UpdateCounts()
    {
        TotalCount = _allCurrentEntries.Count;
        ErrorCount = _allCurrentEntries.Count(e => e.Level == LogLevel.Error);
        WarningCount = _allCurrentEntries.Count(e => e.Level == LogLevel.Warning);
    }

    private void ApplyFilter()
    {
        Entries.Clear();
        string query = SearchText.Trim();

        // Display newest entries at the top for fast troubleshooting.
        for (int i = _allCurrentEntries.Count - 1; i >= 0; i--)
        {
            LogEntry entry = _allCurrentEntries[i];

            bool matchesLevel = SelectedLevelFilter switch
            {
                "Error" => entry.Level == LogLevel.Error,
                "Warning" => entry.Level == LogLevel.Warning,
                "Info" => entry.Level == LogLevel.Info,
                _ => true
            };

            if (!matchesLevel)
            {
                continue;
            }

            if (query.Length > 0 &&
                !entry.Message.Contains(query, StringComparison.CurrentCultureIgnoreCase) &&
                !entry.Source.Contains(query, StringComparison.CurrentCultureIgnoreCase) &&
                !entry.Timestamp.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            (string fg, string bg) = entry.Level switch
            {
                LogLevel.Error => ("#F87171", "#2AEF4444"),
                LogLevel.Warning => ("#FBBF24", "#2AF59E0B"),
                _ => ("#38BDF8", "#2438BDF8")
            };

            Entries.Add(new LogEntryRow(
                entry.Timestamp,
                entry.Level,
                entry.LevelText,
                entry.Source,
                entry.Message,
                entry.RawLine,
                fg,
                bg));
        }

        OnPropertyChanged(nameof(IsEmpty));
        StatusMessage = $"Показано записей: {Entries.Count} из {TotalCount}";
    }

    private void CopyFilteredEntries()
    {
        try
        {
            var sb = new StringBuilder();
            foreach (var row in Entries)
            {
                sb.AppendLine(row.RawLine);
            }

            Clipboard.SetText(sb.ToString());
            StatusMessage = $"Скопировано строк в буфер обмена: {Entries.Count}.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось скопировать: {ex.Message}";
        }
    }

    private void ClearCurrentLog()
    {
        if (SelectedLogFile is null)
        {
            return;
        }

        if (_logger.ClearLogFile(SelectedLogFile.FullPath))
        {
            LoadSelectedFileEntries();
            StatusMessage = $"Файл {SelectedLogFile.FileName} очищен.";
        }
        else
        {
            StatusMessage = "Не удалось очистить файл журнала (возможно, накопитель защищён от записи).";
        }
    }

    private void CleanupOldLogs()
    {
        int removed = _logger.CleanupOldLogs(_retentionDays);
        ReloadFilesAndEntries();
        StatusMessage = removed > 0
            ? $"Удалено устаревших журналов (старше {_retentionDays} дн.): {removed}."
            : $"Устаревших журналов (старше {_retentionDays} дн.) не найдено.";
    }

    private void OpenLogsFolder()
    {
        try
        {
            Directory.CreateDirectory(_paths.LogsDirectory);
        }
        catch
        {
            // Handled below if folder still absent.
        }

        if (!_launcher.OpenFolderInExplorer(_paths.LogsDirectory, SelectedLogFile?.FullPath, out string? error))
        {
            StatusMessage = error ?? "Не удалось открыть папку журналов.";
        }
    }
}

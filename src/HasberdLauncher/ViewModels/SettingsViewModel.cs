using System.Windows.Input;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;

namespace HasberdLauncher.ViewModels;

/// <summary>
/// ViewModel for the portable Settings dialog (saved strictly to Data/Settings.json).
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly IPathService _paths;
    private readonly IDriveMonitorService _driveMonitor;
    private readonly IProgramLauncherService _launcher;
    private readonly LauncherSettings _workingCopy;
    private string _actionFeedback = string.Empty;

    public SettingsViewModel(
        LauncherSettings currentSettings,
        IPathService paths,
        IDriveMonitorService driveMonitor,
        IProgramLauncherService launcher)
    {
        _workingCopy = currentSettings.Clone();
        _paths = paths;
        _driveMonitor = driveMonitor;
        _launcher = launcher;

        SaveCommand = new RelayCommand(Save);
        CancelCommand = new RelayCommand(() => CloseRequested?.Invoke(false));
        ResetDefaultsCommand = new RelayCommand(ResetDefaults);
        OpenLauncherFolderCommand = new RelayCommand(() => OpenFolder(_paths.BaseDirectory));
        OpenAppsJsonCommand = new RelayCommand(OpenAppsJson);
        OpenReadmeCommand = new RelayCommand(OpenReadme);
        CreateUsbFoldersCommand = new RelayCommand(CreateUsbFolders);
    }

    public event Action<bool>? CloseRequested;

    public bool ShowMissingApplications
    {
        get => _workingCopy.ShowMissingApplications;
        set
        {
            if (_workingCopy.ShowMissingApplications != value)
            {
                _workingCopy.ShowMissingApplications = value;
                OnPropertyChanged();
            }
        }
    }

    public bool MinimizeToTrayOnMinimize
    {
        get => _workingCopy.MinimizeToTrayOnMinimize;
        set
        {
            if (_workingCopy.MinimizeToTrayOnMinimize != value)
            {
                _workingCopy.MinimizeToTrayOnMinimize = value;
                OnPropertyChanged();
            }
        }
    }

    public bool MinimizeToTrayOnClose
    {
        get => _workingCopy.MinimizeToTrayOnClose;
        set
        {
            if (_workingCopy.MinimizeToTrayOnClose != value)
            {
                _workingCopy.MinimizeToTrayOnClose = value;
                OnPropertyChanged();
            }
        }
    }

    public bool MinimizeToTrayOnLaunch
    {
        get => _workingCopy.MinimizeToTrayOnLaunch;
        set
        {
            if (_workingCopy.MinimizeToTrayOnLaunch != value)
            {
                _workingCopy.MinimizeToTrayOnLaunch = value;
                OnPropertyChanged();
            }
        }
    }

    public bool ShowTrayNotifications
    {
        get => _workingCopy.ShowTrayNotifications;
        set
        {
            if (_workingCopy.ShowTrayNotifications != value)
            {
                _workingCopy.ShowTrayNotifications = value;
                OnPropertyChanged();
            }
        }
    }

    public bool ConfirmBeforeDelete
    {
        get => _workingCopy.ConfirmBeforeDelete;
        set
        {
            if (_workingCopy.ConfirmBeforeDelete != value)
            {
                _workingCopy.ConfirmBeforeDelete = value;
                OnPropertyChanged();
            }
        }
    }

    public int UsbRefreshIntervalSeconds
    {
        get => _workingCopy.UsbRefreshIntervalSeconds;
        set
        {
            int clamped = Math.Clamp(value, 3, 120);
            if (_workingCopy.UsbRefreshIntervalSeconds != clamped)
            {
                _workingCopy.UsbRefreshIntervalSeconds = clamped;
                OnPropertyChanged();
            }
        }
    }

    public int LogRetentionDays
    {
        get => _workingCopy.LogRetentionDays;
        set
        {
            int clamped = Math.Clamp(value, 1, 90);
            if (_workingCopy.LogRetentionDays != clamped)
            {
                _workingCopy.LogRetentionDays = clamped;
                OnPropertyChanged();
            }
        }
    }

    public bool IsCardsDefault
    {
        get => string.Equals(_workingCopy.ViewMode, nameof(CatalogViewMode.Cards), StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value)
            {
                _workingCopy.ViewMode = nameof(CatalogViewMode.Cards);
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsListDefault));
            }
        }
    }

    public bool IsListDefault
    {
        get => string.Equals(_workingCopy.ViewMode, nameof(CatalogViewMode.List), StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value)
            {
                _workingCopy.ViewMode = nameof(CatalogViewMode.List);
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsCardsDefault));
            }
        }
    }

    public string LauncherDirectory => _paths.BaseDirectory;
    public string AppsConfigPath => _paths.AppsConfigPath;
    public string SettingsPath => _paths.SettingsPath;
    public string LogsDirectory => _paths.LogsDirectory;
    public string ProgramsDirectory => _paths.ProgramsDirectory;
    public string DriversDirectory => _paths.DriversDirectory;

    public string ActionFeedback
    {
        get => _actionFeedback;
        private set
        {
            if (SetProperty(ref _actionFeedback, value))
            {
                OnPropertyChanged(nameof(HasActionFeedback));
            }
        }
    }

    public bool HasActionFeedback => !string.IsNullOrWhiteSpace(ActionFeedback);

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand ResetDefaultsCommand { get; }
    public ICommand OpenLauncherFolderCommand { get; }
    public ICommand OpenAppsJsonCommand { get; }
    public ICommand OpenReadmeCommand { get; }
    public ICommand CreateUsbFoldersCommand { get; }

    public LauncherSettings BuildResult()
    {
        _workingCopy.Normalize();
        return _workingCopy.Clone();
    }

    private void Save()
    {
        _workingCopy.Normalize();
        CloseRequested?.Invoke(true);
    }

    private void ResetDefaults()
    {
        var defaults = new LauncherSettings();
        ShowMissingApplications = defaults.ShowMissingApplications;
        MinimizeToTrayOnMinimize = defaults.MinimizeToTrayOnMinimize;
        MinimizeToTrayOnClose = defaults.MinimizeToTrayOnClose;
        MinimizeToTrayOnLaunch = defaults.MinimizeToTrayOnLaunch;
        ShowTrayNotifications = defaults.ShowTrayNotifications;
        ConfirmBeforeDelete = defaults.ConfirmBeforeDelete;
        UsbRefreshIntervalSeconds = defaults.UsbRefreshIntervalSeconds;
        LogRetentionDays = defaults.LogRetentionDays;
        IsCardsDefault = true;
        ActionFeedback = "Восстановлены параметры по умолчанию. Нажмите «Сохранить» для применения.";
    }

    private void OpenFolder(string path)
    {
        if (!_launcher.OpenFolderInExplorer(path, null, out string? error))
        {
            ActionFeedback = error ?? "Не удалось открыть папку.";
        }
    }

    private void OpenAppsJson()
    {
        if (!_launcher.OpenTextFile(_paths.AppsConfigPath, out string? error))
        {
            ActionFeedback = error ?? "Не удалось открыть apps.json.";
        }
    }

    private void OpenReadme()
    {
        if (!_launcher.OpenTextFile(_paths.ReadmePath, out string? error))
        {
            ActionFeedback = error ?? "Файл README.txt не найден рядом с HASBERD.exe.";
        }
    }

    private void CreateUsbFolders()
    {
        int created = _driveMonitor.EnsureUsbFolderStructure(out string? error);
        if (error is not null)
        {
            ActionFeedback = $"Ошибка: {error}";
            return;
        }

        ActionFeedback = created > 0
            ? $"Создано недостающих папок структуры USB: {created}."
            : "Все стандартные папки Programs/ и Drivers/ уже существуют.";
    }
}

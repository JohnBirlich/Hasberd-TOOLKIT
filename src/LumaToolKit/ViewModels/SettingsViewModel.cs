using System.Collections.ObjectModel;
using System.Windows.Input;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;

namespace LumaToolKit.ViewModels;

/// <summary>
/// ViewModel for the portable Settings dialog (saved strictly to Data/Settings.json beside Luma-ToolKit.exe).
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly IPathService _paths;
    private readonly IDriveMonitorService _driveMonitor;
    private readonly IProgramLauncherService _launcher;
    private readonly IProgramsStructureService _programsStructure;
    private readonly LauncherSettings _workingCopy;
    private string _actionFeedback = string.Empty;

    public sealed record ThemeOption(string Name, string DisplayName);
    public sealed record LanguageOption(string Key, string DisplayName);
    public sealed record StorageOption(string RootPath, string DisplayName);

    public ObservableCollection<StorageOption> AvailableStorageDrives { get; } = [];
    public IReadOnlyList<LanguageOption> AvailableLanguages { get; } =
    [
        new("ru-RU", "Русский (Russian)"),
        new("en-US", "English")
    ];

    public IReadOnlyList<ThemeOption> AvailableThemes { get; } =
        LumaToolKit.Services.ThemeService.Palettes
            .Select(p => new ThemeOption(p.Name, LocalizationService.Translate(p.DisplayName)))
            .ToList();

    public SettingsViewModel(
        LauncherSettings currentSettings,
        IPathService paths,
        IDriveMonitorService driveMonitor,
        IProgramLauncherService launcher,
        IProgramsStructureService programsStructure)
    {
        _workingCopy = currentSettings.Clone();
        _workingCopy.Normalize();
        _paths = paths;
        _driveMonitor = driveMonitor;
        _launcher = launcher;
        _programsStructure = programsStructure;
        LoadStorageOptions();

        SaveCommand = new RelayCommand(Save);
        CancelCommand = new RelayCommand(() => CloseRequested?.Invoke(false));
        ResetDefaultsCommand = new RelayCommand(ResetDefaults);
        OpenLauncherFolderCommand = new RelayCommand(() => OpenFolder(_paths.BaseDirectory));
        OpenAppsJsonCommand = new RelayCommand(() => OpenText(_paths.AppsConfigPath, "apps.json"));
        OpenProfilesJsonCommand = new RelayCommand(() => OpenText(_paths.ProfilesConfigPath, "profiles.json"));
        OpenSourcesJsonCommand = new RelayCommand(() => OpenText(_paths.SourcesConfigPath, "sources.json"));
        OpenReadmeCommand = new RelayCommand(() => OpenText(_paths.ReadmePath, "README.txt"));
        OpenBackupsFolderCommand = new RelayCommand(() => OpenFolder(_paths.BackupsDirectory));
        CreateUsbFoldersCommand = new RelayCommand(CreateUsbFolders);
    }

    public event Action<bool>? CloseRequested;

    public bool IsAllDefaultProfile
    {
        get => string.Equals(_workingCopy.ActiveProfile, ProfileKeys.All, StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value)
            {
                _workingCopy.ActiveProfile = ProfileKeys.All;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsBasicDefaultProfile));
                OnPropertyChanged(nameof(IsAdvancedDefaultProfile));
            }
        }
    }

    public bool IsBasicDefaultProfile
    {
        get => string.Equals(_workingCopy.ActiveProfile, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value)
            {
                _workingCopy.ActiveProfile = ProfileKeys.Basic;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsAllDefaultProfile));
                OnPropertyChanged(nameof(IsAdvancedDefaultProfile));
            }
        }
    }

    public bool IsAdvancedDefaultProfile
    {
        get => string.Equals(_workingCopy.ActiveProfile, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value)
            {
                _workingCopy.ActiveProfile = ProfileKeys.Advanced;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsAllDefaultProfile));
                OnPropertyChanged(nameof(IsBasicDefaultProfile));
            }
        }
    }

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

    public bool PreferSilentInstall
    {
        get => _workingCopy.PreferSilentInstall;
        set
        {
            if (_workingCopy.PreferSilentInstall != value)
            {
                _workingCopy.PreferSilentInstall = value;
                OnPropertyChanged();
            }
        }
    }

    public bool AllowAlternativeSources
    {
        get => _workingCopy.AllowAlternativeSources;
        set
        {
            if (_workingCopy.AllowAlternativeSources != value)
            {
                _workingCopy.AllowAlternativeSources = value;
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

    public string SelectedTheme
    {
        get => _workingCopy.Theme;
        set
        {
            string normalized = LumaToolKit.Core.Models.LauncherSettings.NormalizeTheme(value);
            if (!string.Equals(_workingCopy.Theme, normalized, StringComparison.Ordinal))
            {
                _workingCopy.Theme = normalized;
                OnPropertyChanged();
            }
        }
    }

    public string Language
    {
        get => _workingCopy.Language;
        set
        {
            string normalized = string.Equals(value, "en-US", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(value, "en", StringComparison.OrdinalIgnoreCase)
                ? "en-US"
                : "ru-RU";
            if (!string.Equals(_workingCopy.Language, normalized, StringComparison.OrdinalIgnoreCase))
            {
                _workingCopy.Language = normalized;
                OnPropertyChanged();
            }
        }
    }

    public string SelectedStorageRoot
    {
        get => string.IsNullOrWhiteSpace(_workingCopy.SelectedStorageRoot)
            ? _paths.ActiveStorageRoot
            : _workingCopy.SelectedStorageRoot;
        set
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            if (!string.Equals(_workingCopy.SelectedStorageRoot, value, StringComparison.OrdinalIgnoreCase))
            {
                _workingCopy.SelectedStorageRoot = value;
                OnPropertyChanged();
            }
        }
    }

    public string ActiveStorageRootLabel => _paths.ActiveStorageRoot;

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

    // Configurable relative folder overrides (relative to USB root)
    public string ProgramsFolderOverride
    {
        get => _workingCopy.FolderPaths.Programs;
        set { _workingCopy.FolderPaths.Programs = value; OnPropertyChanged(); }
    }

    public string RuntimesFolderOverride
    {
        get => _workingCopy.FolderPaths.Runtimes;
        set { _workingCopy.FolderPaths.Runtimes = value; OnPropertyChanged(); }
    }

    public string VcRuntimesSubfolderOverride
    {
        get => _workingCopy.FolderPaths.VcRuntimesSubfolder;
        set { _workingCopy.FolderPaths.VcRuntimesSubfolder = value; OnPropertyChanged(); }
    }


    public string ScriptsFolderOverride
    {
        get => _workingCopy.FolderPaths.Scripts;
        set { _workingCopy.FolderPaths.Scripts = value; OnPropertyChanged(); }
    }

    public string LauncherDirectory => _paths.BaseDirectory;
    public string AppsConfigPath => _paths.AppsConfigPath;
    public string SettingsPath => _paths.SettingsPath;
    public string LogsDirectory => _paths.LogsDirectory;
    public string ProgramsDirectory => _paths.ProgramsDirectory;

    public string ActionFeedback
    {
        get => _actionFeedback;
        private set
        {
            if (SetProperty(ref _actionFeedback, LocalizationService.Translate(value)))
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
    public ICommand OpenProfilesJsonCommand { get; }
    public ICommand OpenSourcesJsonCommand { get; }
    public ICommand OpenReadmeCommand { get; }
    public ICommand OpenBackupsFolderCommand { get; }
    public ICommand CreateUsbFoldersCommand { get; }

    private void LoadStorageOptions()
    {
        string current = SelectedStorageRoot;
        AvailableStorageDrives.Add(new StorageOption(current,
            LocalizationService.IsEnglish ? $"{current} — in use" : $"{current} — используется"));
        _ = LoadStorageOptionsAsync(current);
    }

    private async Task LoadStorageOptionsAsync(string currentRoot)
    {
        try
        {
            AllDrivesAuditSummary summary = await Task.Run(() => _programsStructure.AuditAllDrives(
                apps: [],
                autoCreateMissingOnExistingPrograms: false,
                includeLauncherRootEvenIfMissing: true,
                createGuideFile: false)).ConfigureAwait(false);
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is null || dispatcher.HasShutdownStarted) return;
            await dispatcher.InvokeAsync(() =>
            {
                var known = new HashSet<string>(AvailableStorageDrives.Select(option => option.RootPath), StringComparer.OrdinalIgnoreCase);
                foreach (DriveProgramsAuditResult drive in summary.Drives.Where(drive => drive.IsLauncherDrive || drive.HasProgramsFolder))
                {
                    string root = drive.IsLauncherDrive ? _paths.UsbContainerDirectory : drive.DriveRoot;
                    if (!known.Add(root)) continue;
                    string label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? root : $"{root} ({drive.VolumeLabel})";
                    if (drive.HasProgramsFolder) label += " — Programs";
                    if (string.Equals(root, currentRoot, StringComparison.OrdinalIgnoreCase))
                        label += LocalizationService.IsEnglish ? " — in use" : " — используется";
                    AvailableStorageDrives.Add(new StorageOption(root, label));
                }
            }).Task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ActionFeedback = $"Не удалось перечислить диски: {ex.Message}";
        }
    }

    public LauncherSettings BuildResult()
    {
        _workingCopy.SelectedStorageRoot = SelectedStorageRoot;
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
        IsAllDefaultProfile = true;
        ShowMissingApplications = defaults.ShowMissingApplications;
        PreferSilentInstall = defaults.PreferSilentInstall;
        AllowAlternativeSources = defaults.AllowAlternativeSources;
        MinimizeToTrayOnMinimize = defaults.MinimizeToTrayOnMinimize;
        MinimizeToTrayOnClose = defaults.MinimizeToTrayOnClose;
        MinimizeToTrayOnLaunch = defaults.MinimizeToTrayOnLaunch;
        ShowTrayNotifications = defaults.ShowTrayNotifications;
        ConfirmBeforeDelete = defaults.ConfirmBeforeDelete;
        UsbRefreshIntervalSeconds = defaults.UsbRefreshIntervalSeconds;
        LogRetentionDays = defaults.LogRetentionDays;
        IsCardsDefault = true;
        SelectedTheme = defaults.Theme;
        _workingCopy.SelectedStorageRoot = _paths.UsbContainerDirectory;
        OnPropertyChanged(nameof(SelectedStorageRoot));
        Language = defaults.Language;
        ProgramsFolderOverride = defaults.FolderPaths.Programs;
        RuntimesFolderOverride = defaults.FolderPaths.Runtimes;
        VcRuntimesSubfolderOverride = defaults.FolderPaths.VcRuntimesSubfolder;
        ScriptsFolderOverride = defaults.FolderPaths.Scripts;
        ActionFeedback = "Восстановлены параметры по умолчанию. Нажмите «Сохранить» для применения.";
    }

    private void OpenFolder(string path)
    {
        if (!_launcher.OpenFolderInExplorer(path, null, out string? error))
        {
            ActionFeedback = error ?? "Не удалось открыть папку.";
        }
    }

    private void OpenText(string path, string label)
    {
        if (!_launcher.OpenTextFile(path, out string? error))
        {
            ActionFeedback = error ?? $"Файл {label} не найден рядом с Luma-ToolKit.exe.";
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
            ? $"Создано недостающих папок структуры USB {AppVersionInfo.DisplayVersion}: {created}."
            : "Все стандартные папки Programs/, Runtimes/ и Scripts/ уже существуют.";
    }
}

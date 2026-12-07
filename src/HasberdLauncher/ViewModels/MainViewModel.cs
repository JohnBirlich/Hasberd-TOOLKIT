using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using HasberdLauncher.Core.Utilities;
using HasberdLauncher.Services;

namespace HasberdLauncher.ViewModels;

/// <summary>
/// Primary ViewModel orchestrating HASBERD TOOLKIT's catalog, categories, search, sorting,
/// USB drive monitoring, configuration persistence, and native icon loading.
/// </summary>
public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly IPathService _paths;
    private readonly ILoggerService _logger;
    private readonly IAppsConfigService _configService;
    private readonly ISettingsService _settingsService;
    private readonly IDriveMonitorService _driveMonitor;
    private readonly IProgramLauncherService _launcherService;
    private readonly IIconExtractorService _iconExtractor;
    private readonly IDialogService _dialogs;

    private readonly List<AppCardViewModel> _allApps = [];
    private readonly DispatcherTimer _toastTimer;
    private CancellationTokenSource? _iconLoadCts;
    private bool _isInitializing;
    private bool _disposed;

    private LauncherSettings _settings;
    private CategoryItemViewModel _selectedCategory;
    private string _searchQuery = string.Empty;
    private bool _sortAscending = true;
    private bool _isCardsView = true;
    private bool _onlyMissingFilter;

    // Header USB state
    private bool _isDriveAvailable = true;
    private string _driveStatusText = "Проверка диска...";
    private string _driveVolumeTooltip = string.Empty;
    private string _freeSpaceText = "—";
    private string _freeSpaceDetailText = string.Empty;
    private double _usedSpacePercent;
    private bool _isLowSpace;
    private bool _isCriticalSpace;
    private string _driveWarningBannerText = string.Empty;

    // Config warning banner
    private string _configWarningText = string.Empty;

    // Counters
    private int _foundCount;
    private int _totalCount;
    private int _missingCount;
    private int _activeCategoriesCount;
    private int _sessionErrorCount;

    // Empty state
    private bool _isEmptyState;
    private string _emptyStateTitle = string.Empty;
    private string _emptyStateSubtitle = string.Empty;
    private bool _canResetFilters;

    // Toast notification
    private string _toastMessage = string.Empty;
    private string _toastAccentHex = "#8B5CF6";
    private bool _isToastVisible;

    public MainViewModel(
        IPathService paths,
        ILoggerService logger,
        IAppsConfigService configService,
        ISettingsService settingsService,
        IDriveMonitorService driveMonitor,
        IProgramLauncherService launcherService,
        IIconExtractorService iconExtractor,
        IDialogService dialogs,
        LauncherSettings initialSettings)
    {
        _paths = paths;
        _logger = logger;
        _configService = configService;
        _settingsService = settingsService;
        _driveMonitor = driveMonitor;
        _launcherService = launcherService;
        _iconExtractor = iconExtractor;
        _dialogs = dialogs;
        _settings = initialSettings;

        Version? asmVersion = Assembly.GetExecutingAssembly().GetName().Version;
        AppVersion = asmVersion is not null
            ? $"v{asmVersion.Major}.{asmVersion.Minor}.{asmVersion.Build}"
            : "v1.0.0";

        _isInitializing = true;

        foreach (var cat in CategoryCatalog.AllSidebarCategories)
        {
            Categories.Add(new CategoryItemViewModel(cat));
        }

        string savedCategoryKey = CategoryCatalog.NormalizeFilterKey(_settings.SelectedCategory);
        _selectedCategory = Categories.FirstOrDefault(c =>
            string.Equals(c.Key, savedCategoryKey, StringComparison.OrdinalIgnoreCase)) ?? Categories[0];
        _selectedCategory.IsSelected = true;

        _sortAscending = _settings.SortAscending;
        _isCardsView = !string.Equals(_settings.ViewMode, nameof(CatalogViewMode.List), StringComparison.OrdinalIgnoreCase);

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.6) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            IsToastVisible = false;
        };

        _logger.EntryLogged += OnLogEntryLogged;

        // Wire commands
        SelectCategoryCommand = new RelayCommand<CategoryItemViewModel>(SelectCategory);
        ClearSearchCommand = new RelayCommand(() => SearchQuery = string.Empty, () => HasSearchQuery);
        ToggleSortCommand = new RelayCommand(ToggleSort);
        SetCardsViewCommand = new RelayCommand(() => SetViewMode(CatalogViewMode.Cards));
        SetListViewCommand = new RelayCommand(() => SetViewMode(CatalogViewMode.List));
        ToggleOnlyMissingCommand = new RelayCommand(() => OnlyMissingFilter = !OnlyMissingFilter);
        ResetFiltersCommand = new RelayCommand(ResetFilters);
        DismissConfigWarningCommand = new RelayCommand(() => ConfigWarningText = string.Empty);

        LaunchAppCommand = new RelayCommand<AppCardViewModel>(card => LaunchApp(card, forceAdmin: false), card => card is not null);
        LaunchAppAsAdminCommand = new RelayCommand<AppCardViewModel>(card => LaunchApp(card, forceAdmin: true), card => card is not null && card.IsAvailable);
        AddAppCommand = new RelayCommand(AddProgram);
        EditAppCommand = new RelayCommand<AppCardViewModel>(EditProgram, card => card is not null);
        DeleteAppCommand = new RelayCommand<AppCardViewModel>(DeleteProgram, card => card is not null);
        OpenAppFolderCommand = new RelayCommand<AppCardViewModel>(OpenProgramFolder, card => card is not null);
        CopyRelativePathCommand = new RelayCommand<AppCardViewModel>(CopyRelativePath, card => card is not null);

        RefreshCommand = new RelayCommand(() => RefreshAll(showToast: true, reloadIcons: true));
        ScanProgramsCommand = new RelayCommand(ScanPrograms);
        OpenSettingsCommand = new RelayCommand(OpenSettings);
        OpenLogsCommand = new RelayCommand(OpenLogs);
        OpenUsbInfoCommand = new RelayCommand(OpenUsbInfo);
        OpenProgramsFolderCommand = new RelayCommand(() => OpenQuickFolder(_paths.ProgramsDirectory, "Programs"));
        OpenDriversFolderCommand = new RelayCommand(() => OpenQuickFolder(_paths.DriversDirectory, "Drivers"));
        MinimizeToTrayCommand = new RelayCommand(() => RequestMinimizeToTray?.Invoke(this, EventArgs.Empty));

        _isInitializing = false;
    }

    public event EventHandler? RequestMinimizeToTray;
    public event EventHandler<int>? RefreshIntervalChanged;
    public event EventHandler<string>? TrayTooltipUpdated;

    public string AppTitle => "HASBERD TOOLKIT";
    public string AppSubtitle => "PORTABLE LAUNCHER";
    public string AppVersion { get; }
    public string RuntimeTag => ".NET 10 • x64";
    public string LauncherDirectory => _paths.BaseDirectory;
    public int TotalCategoriesCount => CategoryCatalog.AssignableCategories.Count;

    public LauncherSettings CurrentSettings => _settings;

    public ObservableCollection<CategoryItemViewModel> Categories { get; } = [];
    public ObservableCollection<AppCardViewModel> VisibleApps { get; } = [];

    public CategoryItemViewModel SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (value is null || ReferenceEquals(_selectedCategory, value))
            {
                return;
            }

            _selectedCategory.IsSelected = false;
            _selectedCategory = value;
            _selectedCategory.IsSelected = true;

            OnPropertyChanged();
            OnPropertyChanged(nameof(ActiveCategoryTitle));
            OnPropertyChanged(nameof(ActiveCategoryAccentHex));

            if (!_isInitializing)
            {
                _settings.SelectedCategory = _selectedCategory.Key;
                PersistSettingsQuietly();
            }

            ApplyFilterAndSort();
        }
    }

    public string ActiveCategoryTitle => OnlyMissingFilter
        ? $"{SelectedCategory.DisplayName} — отсутствующие файлы"
        : SelectedCategory.DisplayName;

    public string ActiveCategoryAccentHex => SelectedCategory.AccentHex;

    public string ActiveCategorySubtitle =>
        TotalCount == 0
            ? "Добавьте первую портативную программу с USB-накопителя"
            : FoundCount == TotalCount && SelectedCategory.IsAll && !HasSearchQuery && !OnlyMissingFilter
                ? $"Всего в каталоге: {TotalCount} • Доступно: {TotalCount - MissingCount}"
                : $"Показано: {FoundCount} из {TotalCount}";

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
            {
                OnPropertyChanged(nameof(HasSearchQuery));
                ApplyFilterAndSort();
            }
        }
    }

    public bool HasSearchQuery => !string.IsNullOrWhiteSpace(SearchQuery);

    public bool SortAscending
    {
        get => _sortAscending;
        private set
        {
            if (SetProperty(ref _sortAscending, value))
            {
                OnPropertyChanged(nameof(SortLabel));
                OnPropertyChanged(nameof(SortTooltip));
            }
        }
    }

    public string SortLabel => SortAscending ? "А → Я" : "Я → А";
    public string SortTooltip => SortAscending
        ? "Сортировка по алфавиту (от А до Я). Нажмите для обратного порядка."
        : "Обратная сортировка (от Я до А). Нажмите для прямого порядка.";

    public bool IsCardsView
    {
        get => _isCardsView;
        private set
        {
            if (SetProperty(ref _isCardsView, value))
            {
                OnPropertyChanged(nameof(IsListView));
            }
        }
    }

    public bool IsListView => !IsCardsView;

    public bool OnlyMissingFilter
    {
        get => _onlyMissingFilter;
        set
        {
            if (SetProperty(ref _onlyMissingFilter, value))
            {
                OnPropertyChanged(nameof(ActiveCategoryTitle));
                ApplyFilterAndSort();
            }
        }
    }

    // Header USB properties
    public bool IsDriveAvailable
    {
        get => _isDriveAvailable;
        private set
        {
            if (SetProperty(ref _isDriveAvailable, value))
            {
                OnPropertyChanged(nameof(HasDriveWarning));
            }
        }
    }

    public bool HasDriveWarning => !IsDriveAvailable;

    public string DriveStatusText
    {
        get => _driveStatusText;
        private set => SetProperty(ref _driveStatusText, value);
    }

    public string DriveVolumeTooltip
    {
        get => _driveVolumeTooltip;
        private set => SetProperty(ref _driveVolumeTooltip, value);
    }

    public string FreeSpaceText
    {
        get => _freeSpaceText;
        private set => SetProperty(ref _freeSpaceText, value);
    }

    public string FreeSpaceDetailText
    {
        get => _freeSpaceDetailText;
        private set => SetProperty(ref _freeSpaceDetailText, value);
    }

    public double UsedSpacePercent
    {
        get => _usedSpacePercent;
        private set => SetProperty(ref _usedSpacePercent, value);
    }

    public bool IsLowSpace
    {
        get => _isLowSpace;
        private set => SetProperty(ref _isLowSpace, value);
    }

    public bool IsCriticalSpace
    {
        get => _isCriticalSpace;
        private set => SetProperty(ref _isCriticalSpace, value);
    }

    public string DriveWarningBannerText
    {
        get => _driveWarningBannerText;
        private set => SetProperty(ref _driveWarningBannerText, value);
    }

    // Config warning banner
    public string ConfigWarningText
    {
        get => _configWarningText;
        private set
        {
            if (SetProperty(ref _configWarningText, value))
            {
                OnPropertyChanged(nameof(HasConfigWarning));
            }
        }
    }

    public bool HasConfigWarning => !string.IsNullOrWhiteSpace(ConfigWarningText);

    // Counters
    public int FoundCount
    {
        get => _foundCount;
        private set
        {
            if (SetProperty(ref _foundCount, value))
            {
                OnPropertyChanged(nameof(ActiveCategorySubtitle));
            }
        }
    }

    public int TotalCount
    {
        get => _totalCount;
        private set
        {
            if (SetProperty(ref _totalCount, value))
            {
                OnPropertyChanged(nameof(ActiveCategorySubtitle));
            }
        }
    }

    public int MissingCount
    {
        get => _missingCount;
        private set
        {
            if (SetProperty(ref _missingCount, value))
            {
                OnPropertyChanged(nameof(HasAnyMissing));
                OnPropertyChanged(nameof(ActiveCategorySubtitle));
            }
        }
    }

    public bool HasAnyMissing => MissingCount > 0;

    public int ActiveCategoriesCount
    {
        get => _activeCategoriesCount;
        private set => SetProperty(ref _activeCategoriesCount, value);
    }

    public int SessionErrorCount
    {
        get => _sessionErrorCount;
        private set
        {
            if (SetProperty(ref _sessionErrorCount, value))
            {
                OnPropertyChanged(nameof(HasSessionErrors));
            }
        }
    }

    public bool HasSessionErrors => SessionErrorCount > 0;

    // Empty state
    public bool IsEmptyState
    {
        get => _isEmptyState;
        private set => SetProperty(ref _isEmptyState, value);
    }

    public string EmptyStateTitle
    {
        get => _emptyStateTitle;
        private set => SetProperty(ref _emptyStateTitle, value);
    }

    public string EmptyStateSubtitle
    {
        get => _emptyStateSubtitle;
        private set => SetProperty(ref _emptyStateSubtitle, value);
    }

    public bool CanResetFilters
    {
        get => _canResetFilters;
        private set => SetProperty(ref _canResetFilters, value);
    }

    // Toast notification
    public string ToastMessage
    {
        get => _toastMessage;
        private set => SetProperty(ref _toastMessage, value);
    }

    public string ToastAccentHex
    {
        get => _toastAccentHex;
        private set => SetProperty(ref _toastAccentHex, value);
    }

    public bool IsToastVisible
    {
        get => _isToastVisible;
        private set => SetProperty(ref _isToastVisible, value);
    }

    // Commands
    public ICommand SelectCategoryCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand ToggleSortCommand { get; }
    public ICommand SetCardsViewCommand { get; }
    public ICommand SetListViewCommand { get; }
    public ICommand ToggleOnlyMissingCommand { get; }
    public ICommand ResetFiltersCommand { get; }
    public ICommand DismissConfigWarningCommand { get; }

    public ICommand LaunchAppCommand { get; }
    public ICommand LaunchAppAsAdminCommand { get; }
    public ICommand AddAppCommand { get; }
    public ICommand EditAppCommand { get; }
    public ICommand DeleteAppCommand { get; }
    public ICommand OpenAppFolderCommand { get; }
    public ICommand CopyRelativePathCommand { get; }

    public ICommand RefreshCommand { get; }
    public ICommand ScanProgramsCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand OpenLogsCommand { get; }
    public ICommand OpenUsbInfoCommand { get; }
    public ICommand OpenProgramsFolderCommand { get; }
    public ICommand OpenDriversFolderCommand { get; }
    public ICommand MinimizeToTrayCommand { get; }

    /// <summary>
    /// Initializes drive monitor, cleans expired logs, and loads apps.json.
    /// </summary>
    public void Initialize()
    {
        int removedLogs = _logger.CleanupOldLogs(_settings.LogRetentionDays);
        if (removedLogs > 0)
        {
            _logger.Info("Logs", $"Автоочистка старых журналов: удалено {removedLogs}.");
        }

        RefreshAll(showToast: false, reloadIcons: false);
    }

    /// <summary>
    /// Reloads drive info, apps.json, availability flags, and native EXE icons.
    /// </summary>
    public void RefreshAll(bool showToast, bool reloadIcons)
    {
        RefreshDriveStatus(checkAvailabilityOnReconnect: false);

        if (reloadIcons)
        {
            _iconExtractor.ClearCache();
        }

        ConfigLoadResult loadResult = _configService.Load();
        ConfigWarningText = loadResult.WarningMessage ?? string.Empty;

        _allApps.Clear();
        foreach (AppEntry entry in loadResult.Config.Applications)
        {
            _allApps.Add(new AppCardViewModel(entry, _paths));
        }

        RecalculateCategoryCounts();
        ApplyFilterAndSort();
        StartLoadingIcons(_allApps);

        SessionErrorCount = _logger.SessionErrorCount;

        if (showToast)
        {
            string info = MissingCount > 0
                ? $"Список обновлён: {TotalCount} прогр. (отсутствует: {MissingCount})"
                : $"Список программ обновлён ({TotalCount})";
            ShowToast(info, MissingCount > 0 ? "#F59E0B" : "#10B981");
        }
    }

    /// <summary>
    /// Refreshes USB availability and free space metrics. Called by periodic timer and WM_DEVICECHANGE.
    /// </summary>
    public void RefreshDriveStatus(bool checkAvailabilityOnReconnect = true)
    {
        bool wasAvailable = IsDriveAvailable;
        DriveStatusInfo info = _driveMonitor.GetStatus(includeDetails: false);

        IsDriveAvailable = info.IsAvailable;
        DriveStatusText = info.StatusText;
        IsLowSpace = info.IsLowSpace;
        IsCriticalSpace = info.IsCriticalSpace;

        if (info.IsAvailable)
        {
            string freeStr = ByteSizeFormatter.Format(info.FreeBytes);
            string totalStr = ByteSizeFormatter.Format(info.TotalBytes);
            string usedStr = ByteSizeFormatter.Format(info.UsedBytes);

            FreeSpaceText = $"{freeStr} / {totalStr}";
            FreeSpaceDetailText = string.Format(
                CultureInfo.GetCultureInfo("ru-RU"),
                "Свободно {0} ({1:0.#}%) • Занято {2}",
                freeStr,
                info.FreePercent,
                usedStr);

            UsedSpacePercent = info.UsedPercent;
            DriveVolumeTooltip = $"{info.DriveTypeLabel}: {info.DriveRoot} [{info.VolumeLabel}]\nФайловая система: {info.FileSystem}\n{FreeSpaceDetailText}\nНажмите для подробностей о Ventoy USB";
            DriveWarningBannerText = string.Empty;

            TrayTooltipUpdated?.Invoke(this, $"HASBERD TOOLKIT {AppVersion} • {info.StatusText} • Свободно {freeStr}");

            if (checkAvailabilityOnReconnect && !wasAvailable)
            {
                _logger.Info("USB", $"Накопитель {info.DriveRoot} снова доступен.");
                RevalidateAppFiles();
                ShowToast($"Накопитель {info.DriveRoot} подключён", "#10B981");
            }
        }
        else
        {
            FreeSpaceText = "Нет доступа";
            FreeSpaceDetailText = info.ErrorMessage ?? "Накопитель недоступен";
            UsedSpacePercent = 100;
            DriveVolumeTooltip = $"Накопитель {info.DriveRoot} недоступен.\n{info.ErrorMessage}";
            DriveWarningBannerText = $"Накопитель {info.DriveRoot} недоступен. {info.ErrorMessage}";

            TrayTooltipUpdated?.Invoke(this, $"HASBERD TOOLKIT {AppVersion} • USB недоступен");

            if (wasAvailable)
            {
                _logger.Warn("USB", DriveWarningBannerText);
                RevalidateAppFiles();
            }
        }
    }

    public void SaveWindowBounds(double width, double height, double left, double top, bool isMaximized)
    {
        _settings.WindowMaximized = isMaximized;
        if (!isMaximized && width >= 600 && height >= 400 && double.IsFinite(left) && double.IsFinite(top))
        {
            _settings.WindowWidth = Math.Round(width);
            _settings.WindowHeight = Math.Round(height);
            _settings.WindowLeft = Math.Round(left);
            _settings.WindowTop = Math.Round(top);
        }

        PersistSettingsQuietly();
    }

    public void OpenLogsFromExternal() => OpenLogs();
    public void OpenProgramsFolderFromExternal() => OpenQuickFolder(_paths.ProgramsDirectory, "Programs");
    public void OpenDriversFolderFromExternal() => OpenQuickFolder(_paths.DriversDirectory, "Drivers");

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _toastTimer.Stop();
        _logger.EntryLogged -= OnLogEntryLogged;
        _iconLoadCts?.Cancel();
        _iconLoadCts?.Dispose();
    }

    private void SelectCategory(CategoryItemViewModel? item)
    {
        if (item is not null)
        {
            SelectedCategory = item;
        }
    }

    private void ToggleSort()
    {
        SortAscending = !SortAscending;
        _settings.SortAscending = SortAscending;
        PersistSettingsQuietly();
        ApplyFilterAndSort();
    }

    private void SetViewMode(CatalogViewMode mode)
    {
        bool cards = mode == CatalogViewMode.Cards;
        if (IsCardsView == cards)
        {
            return;
        }

        IsCardsView = cards;
        _settings.ViewMode = mode.ToString();
        PersistSettingsQuietly();
    }

    private void ResetFilters()
    {
        _searchQuery = string.Empty;
        OnPropertyChanged(nameof(SearchQuery));
        OnPropertyChanged(nameof(HasSearchQuery));

        _onlyMissingFilter = false;
        OnPropertyChanged(nameof(OnlyMissingFilter));

        SelectedCategory = Categories[0];
        ApplyFilterAndSort();
    }

    private void LaunchApp(AppCardViewModel? card, bool forceAdmin)
    {
        if (card is null)
        {
            return;
        }

        // Re-check file availability immediately before starting.
        card.RefreshAvailability(_paths);
        if (card.IsMissing)
        {
            RecalculateCategoryCounts();
            _logger.Warn("Launcher", $"Попытка запуска отсутствующего файла «{card.Name}»: {card.RelativePath}");
            _dialogs.ShowMessage(
                "Файл программы не найден",
                $"Не удалось запустить «{card.Name}», так как исполняемый файл отсутствует на накопителе.",
                $"Относительный путь: {card.RelativePath}\nОжидаемый путь: {card.ResolvedPath ?? "—"}\n\nПроверьте содержимое папки Programs или измените путь через «Редактировать».",
                DialogTone.Warning);
            return;
        }

        LaunchResult result = _launcherService.Launch(card.Entry, forceRunAsAdmin: forceAdmin);
        SessionErrorCount = _logger.SessionErrorCount;

        switch (result.Status)
        {
            case LaunchStatus.Success:
                ShowToast(result.Message, "#8B5CF6");
                if (_settings.MinimizeToTrayOnLaunch)
                {
                    RequestMinimizeToTray?.Invoke(this, EventArgs.Empty);
                }
                break;

            case LaunchStatus.CancelledByUser:
                ShowToast(result.Message, "#F59E0B");
                break;

            case LaunchStatus.FileNotFound:
                card.RefreshAvailability(_paths);
                RecalculateCategoryCounts();
                _dialogs.ShowMessage("Файл не найден", result.Message, result.ResolvedPath, DialogTone.Warning);
                break;

            case LaunchStatus.DriveUnavailable:
                RefreshDriveStatus(checkAvailabilityOnReconnect: false);
                _dialogs.ShowMessage("Накопитель недоступен", result.Message, result.ResolvedPath, DialogTone.Error);
                break;

            default:
                _dialogs.ShowMessage(
                    "Ошибка запуска программы",
                    result.Message,
                    result.ResolvedPath is not null ? $"Путь: {result.ResolvedPath}\nПодробности записаны в Data/Logs." : null,
                    DialogTone.Error);
                break;
        }
    }

    private void AddProgram()
    {
        string defaultCat = SelectedCategory.IsAll ? "Other" : SelectedCategory.Key;
        AppEntry? newEntry = _dialogs.ShowAppEditor(existingEntry: null, defaultCategoryKey: defaultCat);
        if (newEntry is null)
        {
            return;
        }

        var card = new AppCardViewModel(newEntry, _paths);
        _allApps.Add(card);

        if (!SaveCatalog(out string? error))
        {
            _allApps.Remove(card);
            _dialogs.ShowMessage(
                "Ошибка сохранения",
                "Не удалось сохранить изменения в apps.json.",
                error,
                DialogTone.Error);
            return;
        }

        _logger.Info("Catalog", $"Добавлена программа «{newEntry.Name}» ({newEntry.Category}): {newEntry.Path}");
        RecalculateCategoryCounts();
        ApplyFilterAndSort();
        StartLoadingSingleIcon(card);
        ShowToast($"Программа «{newEntry.Name}» добавлена", "#10B981");
    }

    private void EditProgram(AppCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        AppEntry snapshot = card.Entry.Clone();
        AppEntry? updated = _dialogs.ShowAppEditor(card.Entry);
        if (updated is null)
        {
            return;
        }

        card.ApplyUpdatedEntry(updated, _paths);

        if (!SaveCatalog(out string? error))
        {
            card.ApplyUpdatedEntry(snapshot, _paths);
            _dialogs.ShowMessage(
                "Ошибка сохранения",
                "Не удалось сохранить изменения в apps.json.",
                error,
                DialogTone.Error);
            return;
        }

        _logger.Info("Catalog", $"Обновлена программа «{updated.Name}» ({updated.Category}): {updated.Path}");
        RecalculateCategoryCounts();
        ApplyFilterAndSort();
        StartLoadingSingleIcon(card);
        ShowToast($"Изменения для «{updated.Name}» сохранены", "#3B82F6");
    }

    private void DeleteProgram(AppCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        if (_settings.ConfirmBeforeDelete)
        {
            bool confirmed = _dialogs.ShowConfirm(
                "Удалить из каталога?",
                $"Убрать «{card.Name}» из списка HASBERD TOOLKIT?",
                $"Сам файл «{card.RelativePath}» на USB-накопителе НЕ будет удалён — изменяется только запись в apps.json.",
                confirmText: "Удалить из списка",
                cancelText: "Отмена",
                isDanger: true);

            if (!confirmed)
            {
                return;
            }
        }

        int index = _allApps.IndexOf(card);
        if (index < 0)
        {
            return;
        }

        _allApps.RemoveAt(index);

        if (!SaveCatalog(out string? error))
        {
            _allApps.Insert(index, card);
            _dialogs.ShowMessage(
                "Ошибка сохранения",
                "Не удалось обновить файл apps.json.",
                error,
                DialogTone.Error);
            return;
        }

        _logger.Info("Catalog", $"Удалена из каталога (файл сохранён): «{card.Name}» ({card.RelativePath})");
        RecalculateCategoryCounts();
        ApplyFilterAndSort();
        ShowToast($"«{card.Name}» удалена из каталога (файл не тронут)", "#06B6D4");
    }

    private void OpenProgramFolder(AppCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        string folder = card.WorkingDirectory;
        string? selectFile = card.IsAvailable ? card.ResolvedPath : null;

        if (!_launcherService.OpenFolderInExplorer(folder, selectFile, out string? error))
        {
            ShowToast(error ?? "Папка программы не найдена на накопителе", "#F59E0B");
        }
    }

    private void CopyRelativePath(AppCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        try
        {
            Clipboard.SetText(card.RelativePath);
            ShowToast($"Скопирован путь: {card.RelativePath}", "#06B6D4");
        }
        catch (Exception ex)
        {
            ShowToast($"Не удалось скопировать: {ex.Message}", "#EF4444");
        }
    }

    private void ScanPrograms()
    {
        var existing = _allApps.Select(a => a.Entry).ToArray();
        IReadOnlyList<AppEntry>? imported = _dialogs.ShowScanPrograms(existing);
        if (imported is null || imported.Count == 0)
        {
            return;
        }

        var addedCards = new List<AppCardViewModel>(imported.Count);
        foreach (AppEntry entry in imported)
        {
            var card = new AppCardViewModel(entry, _paths);
            _allApps.Add(card);
            addedCards.Add(card);
        }

        if (!SaveCatalog(out string? error))
        {
            foreach (var card in addedCards)
            {
                _allApps.Remove(card);
            }

            _dialogs.ShowMessage("Ошибка сохранения", "Не удалось записать импортированные программы в apps.json.", error, DialogTone.Error);
            return;
        }

        _logger.Info("Scanner", $"Добавлено программ из папки Programs: {addedCards.Count}.");
        RecalculateCategoryCounts();
        ApplyFilterAndSort();
        foreach (var card in addedCards)
        {
            StartLoadingSingleIcon(card);
        }

        ShowToast($"Добавлено программ: {addedCards.Count}", "#10B981");
    }

    private void OpenSettings()
    {
        LauncherSettings? updated = _dialogs.ShowSettings(_settings);
        if (updated is null)
        {
            return;
        }

        int oldInterval = _settings.UsbRefreshIntervalSeconds;
        updated.SelectedCategory = _settings.SelectedCategory;
        updated.SortAscending = _settings.SortAscending;
        updated.WindowWidth = _settings.WindowWidth;
        updated.WindowHeight = _settings.WindowHeight;
        updated.WindowLeft = _settings.WindowLeft;
        updated.WindowTop = _settings.WindowTop;
        updated.WindowMaximized = _settings.WindowMaximized;

        _settings = updated;
        IsCardsView = !string.Equals(_settings.ViewMode, nameof(CatalogViewMode.List), StringComparison.OrdinalIgnoreCase);

        if (!_settingsService.Save(_settings, out string? error))
        {
            _dialogs.ShowMessage(
                "Ошибка сохранения настроек",
                "Не удалось записать Data/Settings.json (возможно, накопитель защищён от записи).",
                error,
                DialogTone.Warning);
        }
        else
        {
            ShowToast("Настройки сохранены в Data/Settings.json", "#10B981");
        }

        if (oldInterval != _settings.UsbRefreshIntervalSeconds)
        {
            RefreshIntervalChanged?.Invoke(this, _settings.UsbRefreshIntervalSeconds);
        }

        ApplyFilterAndSort();
    }

    private void OpenLogs()
    {
        _dialogs.ShowLogs();
        SessionErrorCount = _logger.SessionErrorCount;
    }

    private void OpenUsbInfo()
    {
        _dialogs.ShowUsbInfo(onFoldersCreated: () =>
        {
            RefreshDriveStatus(checkAvailabilityOnReconnect: false);
            ShowToast("Структура каталогов USB обновлена", "#10B981");
        });
        RefreshDriveStatus(checkAvailabilityOnReconnect: false);
    }

    private void OpenQuickFolder(string folderPath, string label)
    {
        if (!Directory.Exists(folderPath))
        {
            bool create = _dialogs.ShowConfirm(
                $"Папка {label} не найдена",
                $"Каталог «{label}» отсутствует рядом с PortableLauncher.",
                $"Путь: {folderPath}\n\nСоздать стандартную структуру папок USB (Programs/ и Drivers/)?",
                confirmText: "Создать папки",
                cancelText: "Отмена");

            if (!create)
            {
                return;
            }

            _driveMonitor.EnsureUsbFolderStructure(out string? createError);
            if (createError is not null)
            {
                _dialogs.ShowMessage("Ошибка", $"Не удалось создать папки: {createError}", null, DialogTone.Error);
                return;
            }
        }

        if (!_launcherService.OpenFolderInExplorer(folderPath, null, out string? error))
        {
            ShowToast(error ?? $"Не удалось открыть папку {label}", "#F59E0B");
        }
    }

    private void RevalidateAppFiles()
    {
        foreach (var card in _allApps)
        {
            card.RefreshAvailability(_paths);
        }

        RecalculateCategoryCounts();
        ApplyFilterAndSort();
        StartLoadingIcons(_allApps);
    }

    private void RecalculateCategoryCounts()
    {
        TotalCount = _allApps.Count;
        MissingCount = _allApps.Count(a => a.IsMissing);

        if (MissingCount == 0 && OnlyMissingFilter)
        {
            _onlyMissingFilter = false;
            OnPropertyChanged(nameof(OnlyMissingFilter));
            OnPropertyChanged(nameof(ActiveCategoryTitle));
        }

        int activeCats = 0;
        foreach (var cat in Categories)
        {
            if (cat.IsAll)
            {
                cat.Count = TotalCount;
                cat.MissingCount = MissingCount;
            }
            else
            {
                int count = _allApps.Count(a => string.Equals(a.CategoryKey, cat.Key, StringComparison.OrdinalIgnoreCase));
                int missing = _allApps.Count(a => string.Equals(a.CategoryKey, cat.Key, StringComparison.OrdinalIgnoreCase) && a.IsMissing);
                cat.Count = count;
                cat.MissingCount = missing;
                if (count > 0)
                {
                    activeCats++;
                }
            }
        }

        ActiveCategoriesCount = activeCats;
    }

    private void ApplyFilterAndSort()
    {
        string query = SearchQuery.Trim();
        IEnumerable<AppCardViewModel> filtered = _allApps;

        if (!SelectedCategory.IsAll)
        {
            string key = SelectedCategory.Key;
            filtered = filtered.Where(a => string.Equals(a.CategoryKey, key, StringComparison.OrdinalIgnoreCase));
        }

        if (OnlyMissingFilter)
        {
            filtered = filtered.Where(a => a.IsMissing);
        }
        else if (!_settings.ShowMissingApplications)
        {
            filtered = filtered.Where(a => a.IsAvailable);
        }

        if (query.Length > 0)
        {
            filtered = filtered.Where(a =>
                a.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                a.Description.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                a.CategoryDisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase));
        }

        filtered = SortAscending
            ? filtered.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            : filtered.OrderByDescending(a => a.Name, StringComparer.CurrentCultureIgnoreCase);

        VisibleApps.Clear();
        foreach (var item in filtered)
        {
            VisibleApps.Add(item);
        }

        FoundCount = VisibleApps.Count;
        UpdateEmptyState();
    }

    private void UpdateEmptyState()
    {
        IsEmptyState = VisibleApps.Count == 0;
        if (!IsEmptyState)
        {
            return;
        }

        if (TotalCount == 0)
        {
            EmptyStateTitle = "Каталог программ пока пуст";
            EmptyStateSubtitle = "Нажмите «Добавить программу», чтобы выбрать EXE-файл с флешки, или выполните сканирование папки Programs.";
            CanResetFilters = false;
        }
        else if (HasSearchQuery || OnlyMissingFilter)
        {
            EmptyStateTitle = "Ничего не найдено";
            EmptyStateSubtitle = HasSearchQuery
                ? $"По запросу «{SearchQuery.Trim()}» в выбранной категории программ нет."
                : "Отсутствующих файлов в выбранной категории нет.";
            CanResetFilters = true;
        }
        else if (!_settings.ShowMissingApplications && SelectedCategory.MissingCount > 0)
        {
            EmptyStateTitle = "Все программы категории отсутствуют на диске";
            EmptyStateSubtitle = $"Скрыто отсутствующих записей: {SelectedCategory.MissingCount}. Включите отображение отсутствующих файлов в настройках.";
            CanResetFilters = !SelectedCategory.IsAll;
        }
        else
        {
            EmptyStateTitle = $"В категории «{SelectedCategory.DisplayName}» пока нет программ";
            EmptyStateSubtitle = "Добавьте новую программу или переключитесь на «Все программы».";
            CanResetFilters = !SelectedCategory.IsAll;
        }
    }

    private bool SaveCatalog(out string? errorMessage)
    {
        var config = new AppsConfig
        {
            Applications = _allApps.Select(a => a.Entry).ToList()
        };

        return _configService.Save(config, out errorMessage);
    }

    private void PersistSettingsQuietly() => _settingsService.Save(_settings, out _);

    private void StartLoadingIcons(IReadOnlyList<AppCardViewModel> cards)
    {
        _iconLoadCts?.Cancel();
        _iconLoadCts?.Dispose();
        _iconLoadCts = new CancellationTokenSource();
        CancellationToken token = _iconLoadCts.Token;

        foreach (var card in cards)
        {
            if (card.IsAvailable)
            {
                _ = card.LoadIconAsync(_iconExtractor, token);
            }
        }
    }

    private void StartLoadingSingleIcon(AppCardViewModel card)
    {
        if (!card.IsAvailable)
        {
            return;
        }

        CancellationToken token = _iconLoadCts?.Token ?? CancellationToken.None;
        _ = card.LoadIconAsync(_iconExtractor, token);
    }

    private void ShowToast(string message, string accentHex)
    {
        ToastMessage = message;
        ToastAccentHex = accentHex;
        IsToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void OnLogEntryLogged(object? sender, LogEntry entry)
    {
        if (entry.Level != LogLevel.Error || _disposed)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            return;
        }

        dispatcher.BeginInvoke(() => SessionErrorCount = _logger.SessionErrorCount);
    }
}

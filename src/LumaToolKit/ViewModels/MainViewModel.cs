using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;
using LumaToolKit.Services.Tweaker;

namespace LumaToolKit.ViewModels;

/// <summary>
/// Central application ViewModel orchestrating all Luma-ToolKit views:
/// - Live Basic / Advanced profile switching with single-instance Shared programs
/// - Separate per-profile persisted UI and selection state
/// - Overview dashboard, Catalog, Browsers + Search Engines, Install Center, Queue, History
/// - Sources manager (Official -> SoftPortal opt-in -> Local) with HEAD probe + download + SHA-256/Authenticode verification
/// - Visual C++ Runtimes All-in-One BAT inspector & safe runner
/// - Drivers & Scripts browser, Catalog Management, Settings, Logs, USB/Ventoy monitor
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IPathService _paths;
    private readonly ILoggerService _logger;
    private readonly IAppsConfigService _configService;
    private readonly IProfilesService _profilesService;
    private readonly ISourcesService _sourcesService;
    private readonly IAppAvailabilityService _availability;
    private readonly IFileVerificationService _verification;
    private readonly IDownloadService _downloader;
    private readonly ISettingsService _settingsService;
    private readonly IDriveMonitorService _driveMonitor;
    private readonly IProgramLauncherService _launcher;
    private readonly IInstallationQueueService _installQueue;
    private readonly IVcRuntimesService _vcRuntimes;
    private readonly IScriptCatalogService _scriptCatalog;
    private readonly IIconExtractorService _iconExtractor;
    private readonly IDialogService _dialogs;

    private readonly DispatcherTimer _toastTimer;
    private readonly List<AppCardViewModel> _allCards = [];
    private ProfilesConfig _profilesConfig;
    private SourcesConfig _sourcesConfig = new();
    private AppsConfig _appsConfig = new();
    private LauncherSettings _settings;
    private CancellationTokenSource? _iconLoadCts;
    private CancellationTokenSource? _downloadCts;
    private bool _suppressSelectionPersist;
    private bool _wasDriveAvailable = true;
    private bool _disposed;

    // Navigation & Profile state
    private AppSection _activeSection = AppSection.Overview;
    private string _activeProfileKey = ProfileKeys.All;
    private string _selectedCategoryKey = "All";
    private string _selectedTypeFilter = "All";
    private string _searchQuery = string.Empty;
    private bool _sortAscending = true;
    private CatalogViewMode _viewMode = CatalogViewMode.Cards;
    private string _manageProfileFilter = "All";
    private string _manageSearchQuery = string.Empty;
    private string _sourcesSearchQuery = string.Empty;
    private string _historyFilterText = string.Empty;

    // Browser search target
    private BrowserLaunchTarget? _selectedSearchBrowser;

    // Install Center & Queue state
    private bool _includeSelectedBrowsersInInstall = true;
    private bool _includeVcRuntimesInInstall = true;
    private bool _preferSilentInstall;
    private bool _isQueueRunning;
    private bool _isQueueStopRequested;
    private double _queueProgressPercent;
    private string _queueStatusHeadline = "Очередь готова к настройке";
    private string _queueCurrentOperation = "Выберите программы в Центре установки или добавьте из раздела Браузеры.";
    private int _queueSucceededCount;
    private int _queueFailedCount;
    private int _queueSkippedCount;

    // Visual C++ Runtimes state
    private RuntimePackageStatus? _vcRuntimeStatus;
    private bool _vcRunAsAdmin = true;
    private bool _vcIsRunning;
    private string _vcOutputLog = string.Empty;
    private string _vcLastResultSummary = string.Empty;
    private string? _vcLastSavedLogPath;

    // Tweaker
    private const string TweakerScriptFileName = "Win10Tweaker.cmd";
    private readonly Services.Tweaker.TweakerService _tweakerService;
    private readonly ObservableCollection<TweakerItemViewModel> _tweakerPrivacyItems = new();
    private readonly ObservableCollection<TweakerItemViewModel> _tweakerSystemItems = new();
    private readonly ObservableCollection<TweakerItemViewModel> _tweakerContextItems = new();
    private readonly ObservableCollection<TweakerItemViewModel> _tweakerAppearanceItems = new();
    private readonly ObservableCollection<TweakerItemViewModel> _tweakerDangerousItems = new();
    private string _tweakerScriptPath = string.Empty;
    private string _tweakerScriptRelativePath = "../Scripts/" + TweakerScriptFileName;
    private bool _tweakerScriptExists;
    private string _tweakerScriptSizeText = "—";
    private string _tweakerScriptPreview = string.Empty;
    private string _tweakerStatusBadgeText = "Не найден";
    private string _tweakerStatusAccentHex = "#F59E0B";
    private string _tweakerStatusSummary = "Скрипт Win10Tweaker.cmd не найден в папке Scripts/.";
    private string _tweakerLastResultSummary = string.Empty;
    private bool _isTweakerBusy;
    private bool _isTweakerDangerZoneVisible = true;
    private string _tweakerDiagnosticsOutput = "Диагностика ещё не запускалась.";
    private string _tweakerOperationSummary = string.Empty;
    private string _tweakerBackupCountText = "Резервная копия: нет";

    // Dashboard / USB status
    private bool _isDriveAvailable = true;
    private string _driveBadgeText = "USB";
    private string _driveHeaderText = "Проверка накопителя...";
    private string _driveFileSystem = "—";
    private string _driveVolumeLabel = "—";
    private string _driveFreeText = "—";
    private string _driveTotalText = "—";
    private string _driveSpaceText = "—";
    private double _driveUsedPercent;
    private bool _isLowSpace;
    private bool _isCriticalSpace;
    private bool _isVentoyDetected;
    private string _ventoyStatusText = "Проверка...";
    private int _isoCount;
    private int _scriptFilesCount;
    private bool _isRefreshing;
    private readonly UnsignedFileApprovalStore _unsignedApprovals;
    private readonly HashSet<string> _activeLaunchKeys = new(StringComparer.OrdinalIgnoreCase);

    // Counts for active profile
    private int _profileTotalCount;
    private int _profileAvailableCount;
    private int _profilePortableCount;
    private int _profileInstallerCount;
    private int _profilePackageCount;
    private int _profileInstalledCount;
    private int _profileMissingCount;
    private int _profileSharedCount;
    private int _selectedBrowsersCount;
    private int _selectedInstallCount;

    // Banners & Toast
    private string _warningBanner = string.Empty;
    private string _toastMessage = string.Empty;
    private string _toastSourceMessage = string.Empty;
    private string _toastAccentHex = "#8B5CF6";
    private bool _isToastVisible;
    private int _sessionErrorCount;

    public MainViewModel(
        IPathService paths,
        ILoggerService logger,
        IAppsConfigService configService,
        IProfilesService profilesService,
        ISourcesService sourcesService,
        IAppAvailabilityService availability,
        IFileVerificationService verification,
        IDownloadService downloader,
        ISettingsService settingsService,
        IDriveMonitorService driveMonitor,
        IProgramsStructureService programsStructure,
        IOnlineAppSearchService onlineSearch,
        IMissingAppsDownloadService missingDownloader,
        IProgramLauncherService launcher,
        IInstallationQueueService installQueue,
        IVcRuntimesService vcRuntimes,
        IScriptCatalogService scriptCatalog,
        IIconExtractorService iconExtractor,
        IDialogService dialogs,
        LauncherSettings initialSettings,
        UnsignedFileApprovalStore? unsignedApprovals = null)
    {
        _unsignedApprovals = unsignedApprovals ?? new UnsignedFileApprovalStore();
        _paths = paths;
        _logger = logger;
        _configService = configService;
        _profilesService = profilesService;
        _sourcesService = sourcesService;
        _availability = availability;
        _verification = verification;
        _downloader = downloader;
        _settingsService = settingsService;
        _driveMonitor = driveMonitor;
        _programsStructure = programsStructure;
        _onlineSearch = onlineSearch;
        _missingDownloader = missingDownloader;
        _launcher = launcher;
        _installQueue = installQueue;
        _vcRuntimes = vcRuntimes;
        _scriptCatalog = scriptCatalog;
        _iconExtractor = iconExtractor;
        _dialogs = dialogs;
        _tweakerService = new Services.Tweaker.TweakerService(_paths, _logger);

        BuildTweakerItems();

        _settings = initialSettings.Clone();
        _settings.Normalize();
        _paths.ApplyFolderOverrides(_settings.FolderPaths);

        _activeProfileKey = ProfileKeys.NormalizeFilter(_settings.ActiveProfile);
        _preferSilentInstall = _settings.PreferSilentInstall;
        _profilesConfig = _profilesService.CreateDefaultConfig();

        Version? asmVer = Assembly.GetExecutingAssembly().GetName().Version;
        AppVersion = asmVer is not null ? $"v{asmVer.Major}.{asmVer.Minor}.{Math.Max(0, asmVer.Build)}" : "v2.2.0";

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            IsToastVisible = false;
        };

        _logger.EntryLogged += OnLoggerEntryLogged;
        LocalizationService.LanguageChanged += OnLanguageChanged;

        Categories.Add(new CategoryItemViewModel(CategoryCatalog.GetDefinition("All")));

        SearchEngines = SearchEngineCatalog.DefaultEngines;

        // Navigation & Profile commands
        NavigateCommand = new RelayCommand<string>(NavigateToSectionKey);
        SwitchProfileCommand = new RelayCommand<string>(SwitchProfile);
        SelectCategoryCommand = new RelayCommand<CategoryItemViewModel>(SelectCategory);
        SetTypeFilterCommand = new RelayCommand<string>(key =>
        {
            SelectedTypeFilter = string.IsNullOrWhiteSpace(key) ? "All" : key;
            ApplyCatalogFilter();
        });
        SetManageProfileFilterCommand = new RelayCommand<string>(key =>
        {
            ManageProfileFilter = string.IsNullOrWhiteSpace(key) ? "All" : key;
            ApplyManageFilter();
        });
        ManageProfilesCommand = new RelayCommand(ManageProfiles);

        // Search, sort, view
        ClearSearchCommand = new RelayCommand(() => SearchQuery = string.Empty, () => HasSearchQuery);
        ToggleSortCommand = new RelayCommand(ToggleSort);
        SetViewModeCommand = new RelayCommand<string>(SetViewMode);

        // App CRUD & launch commands
        LaunchAppCommand = new AsyncRelayCommand<AppCardViewModel>(card => LaunchCardAsync(card, forceAdmin: false));
        LaunchAppAsAdminCommand = new AsyncRelayCommand<AppCardViewModel>(card => LaunchCardAsync(card, forceAdmin: true));
        LaunchPackageExecutableCommand = new AsyncRelayCommand<AppCardViewModel>(LaunchSelectedPackageExecutableAsync);
        SetPackageMainExecutableCommand = new RelayCommand<AppCardViewModel>(SetSelectedPackageMainExecutable);
        OpenAppFolderCommand = new RelayCommand<AppCardViewModel>(OpenAppFolder);
        CopyRelativePathCommand = new RelayCommand<AppCardViewModel>(CopyRelativePath);
        AddAppCommand = new RelayCommand(AddApplication);
        EditAppCommand = new RelayCommand<AppCardViewModel>(EditApplication);
        DeleteAppCommand = new RelayCommand<AppCardViewModel>(DeleteApplication);
        ScanProgramsCommand = new RelayCommand(ScanForPrograms);
        VerifyAppFileCommand = new AsyncRelayCommand<AppCardViewModel>(VerifyAppCardAsync);
        BackupConfigCommand = new RelayCommand(CreateManualBackup);
        QueueSingleAppCommand = new RelayCommand<AppCardViewModel>(AddSingleCardToQueue);

        // Browsers & Search Engines
        SelectAllBrowsersCommand = new RelayCommand(() => SetAllBrowsersSelected(true));
        ClearBrowsersSelectionCommand = new RelayCommand(() => SetAllBrowsersSelected(false));
        QueueSelectedBrowsersCommand = new RelayCommand(AddSelectedBrowsersToQueue, () => SelectedBrowsersCount > 0);
        OpenSearchEngineCommand = new RelayCommand<SearchEngineEntry>(OpenSearchEngine);

        // Install Center & Queue
        SelectRecommendedForInstallCommand = new RelayCommand(SelectRecommendedAppsForInstall);
        SelectAvailableForInstallCommand = new RelayCommand(SelectAvailableAppsForInstall);
        SelectAllForInstallCommand = new RelayCommand(() => SetAllInstallSelection(true));
        ClearInstallSelectionCommand = new RelayCommand(() => SetAllInstallSelection(false));
        BuildQueueFromSelectionCommand = new RelayCommand(BuildQueueFromSelection);
        StartQueueCommand = new AsyncRelayCommand(StartQueueWithConfirmationAsync, () => QueueItems.Count > 0 && !IsQueueRunning);
        StopQueueCommand = new RelayCommand(RequestStopQueue, () => IsQueueRunning && !IsQueueStopRequested);
        RemoveQueueItemCommand = new RelayCommand<InstallQueueItemViewModel>(RemoveQueueItem, item => item is not null && !IsQueueRunning);
        MoveQueueItemUpCommand = new RelayCommand<InstallQueueItemViewModel>(MoveQueueItemUp, item => item is not null && !IsQueueRunning);
        MoveQueueItemDownCommand = new RelayCommand<InstallQueueItemViewModel>(MoveQueueItemDown, item => item is not null && !IsQueueRunning);
        RetryQueueItemCommand = new RelayCommand<InstallQueueItemViewModel>(RetryQueueItem, item => item is not null && !IsQueueRunning && item.CanRetry);
        RetryAllFailedCommand = new RelayCommand(RetryAllFailedItems, () => !IsQueueRunning && QueueItems.Any(i => i.CanRetry));
        ClearCompletedQueueCommand = new RelayCommand(ClearCompletedQueueItems, () => !IsQueueRunning && QueueItems.Any(i => i.Status != InstallItemStatus.Queued));
        ClearAllQueueCommand = new RelayCommand(ClearAllQueueItems, () => !IsQueueRunning && QueueItems.Count > 0);

        // History
        RefreshHistoryCommand = new RelayCommand(RefreshHistory);
        ClearHistoryCommand = new RelayCommand(ClearHistory);

        // Sources
        AddSourceCommand = new RelayCommand(AddSource);
        EditSourceCommand = new RelayCommand<SourceItemViewModel>(EditSource);
        DeleteSourceCommand = new RelayCommand<SourceItemViewModel>(DeleteSource);
        OpenSourceWebsiteCommand = new RelayCommand<SourceItemViewModel>(OpenSourceWebsite);
        OpenAlternativeSourceCommand = new RelayCommand<SourceItemViewModel>(OpenAlternativeSource);
        DownloadFromSourceCommand = new AsyncRelayCommand<SourceItemViewModel>(DownloadFromSourceAsync);
        CancelDownloadCommand = new RelayCommand(() => _downloadCts?.Cancel(), () => _downloadCts is not null);
        VerifySourceLocalFileCommand = new AsyncRelayCommand<SourceItemViewModel>(VerifySourceLocalFileAsync);

        // Visual C++ Runtimes
        RefreshVcRuntimesCommand = new RelayCommand(RefreshVcRuntimes);
        RunVcRuntimesCommand = new AsyncRelayCommand(RunVcRuntimesWithConfirmationAsync, () => !VcIsRunning && VcIsReady);
        OpenVcRuntimesFolderCommand = new RelayCommand(() => OpenFolderOrCreate(_paths.VcRuntimesDirectory, "Visual C++ Runtimes"));
        OpenVcLastLogCommand = new RelayCommand(OpenVcLastLog, () => !string.IsNullOrEmpty(VcLastSavedLogPath) && File.Exists(VcLastSavedLogPath));

        // Drivers & Scripts
        RefreshScriptsCommand = new RelayCommand(RefreshScripts);
        OpenScriptItemFolderCommand = new RelayCommand<ScriptFileInfo>(OpenScriptItemFolder);
        OpenScriptsFolderCommand = new RelayCommand(() => OpenFolderOrCreate(_paths.ScriptsDirectory, "Scripts"));

        // Tweaker
        RefreshTweakerCommand = new RelayCommand(RefreshTweaker);
        RunTweakerCommand = new RelayCommand(RunTweaker);
        OpenTweakerScriptCommand = new RelayCommand(OpenTweakerScript);
        OpenTweakerScriptFolderCommand = new RelayCommand(OpenTweakerScriptFolder);
        DeployTweakerScriptCommand = new RelayCommand(DeployTweakerScript);
        ApplyRecommendedTweaksCommand = new AsyncRelayCommand(ApplyRecommendedTweaksAsync, () => !IsTweakerBusy);
        ApplyAllSafeTweaksCommand = new AsyncRelayCommand(ApplyAllSafeTweaksAsync, () => !IsTweakerBusy);
        RestoreAllTweaksCommand = new AsyncRelayCommand(RestoreAllTweaksAsync, () => !IsTweakerBusy);
        RunTweakerDiagnosticsCommand = new AsyncRelayCommand(() => RunTweakerDiagnosticsAsync(false), () => !IsTweakerBusy);
        RunTweakerDiagnosticsDeepCommand = new AsyncRelayCommand(() => RunTweakerDiagnosticsAsync(true), () => !IsTweakerBusy);
        CreateTweakerRestorePointCommand = new AsyncRelayCommand(CreateTweakerRestorePointAsync, () => !IsTweakerBusy);
        EnableFirewallCommand = new AsyncRelayCommand(EnableFirewallAsync, () => !IsTweakerBusy);
        RunTweakerNetworkCheckCommand = new AsyncRelayCommand(RunTweakerNetworkCheckAsync, () => !IsTweakerBusy);
        OpenTweakerQuickSettingCommand = new RelayCommand<object>(OpenTweakerQuickSetting);
        RevealTweakerDangerZoneCommand = new RelayCommand(RevealTweakerDangerZone);
        HideTweakerDangerZoneCommand = new RelayCommand(() => IsTweakerDangerZoneVisible = false);

        // System / Utilities / Dialogs
        RefreshCommand = new RelayCommand(() => RefreshAll(showToast: true, reloadIcons: true));
        OpenSettingsCommand = new RelayCommand(OpenSettings);
        OpenLogsCommand = new RelayCommand(OpenLogs);
        OpenUsbInfoCommand = new RelayCommand(OpenUsbInfo);
        OpenProgramsFolderCommand = new RelayCommand(() => OpenFolderOrCreate(_paths.ProgramsDirectory, "Programs"));
        OpenLauncherFolderCommand = new RelayCommand(() => OpenFolderOrCreate(_paths.BaseDirectory, "PortableLauncher"));
        EnsureUsbFoldersCommand = new RelayCommand(EnsureUsbFolders);
        MinimizeToTrayCommand = new RelayCommand(() => RequestMinimizeToTray?.Invoke(this, EventArgs.Empty));
        DismissWarningCommand = new RelayCommand(() => WarningBanner = string.Empty);
        DismissToastCommand = new RelayCommand(() =>
        {
            _toastTimer.Stop();
            IsToastVisible = false;
        });

        InitDrivesAndOnlineCommands();
        InitBatchDownloadCommands();
    }

    public event EventHandler? RequestMinimizeToTray;
    public event EventHandler<int>? RefreshIntervalChanged;
    public event EventHandler<string>? TrayTooltipUpdated;

    public string AppVersion { get; }
    public LauncherSettings CurrentSettings => _settings;

    // Observable Collections
    public ObservableCollection<CategoryItemViewModel> Categories { get; } = [];
    public ObservableCollection<AppCardViewModel> FilteredApps { get; } = [];
    public ObservableCollection<CatalogCategoryGroup> FilteredCategoryGroups { get; } = [];
    public ObservableCollection<ProfileFilterOption> CatalogProfileFilters { get; } = [];
    public ObservableCollection<ProfileFilterOption> ManageProfileFilterOptions { get; } = [];
    public ObservableCollection<AppCardViewModel> RecommendedApps { get; } = [];
    public ObservableCollection<AppCardViewModel> SelectableBrowsers { get; } = [];
    public ObservableCollection<AppCardViewModel> SystemBrowsers { get; } = [];
    public ObservableCollection<BrowserLaunchTarget> BrowserLaunchTargets { get; } = [];
    public IReadOnlyList<SearchEngineEntry> SearchEngines { get; }

    public ObservableCollection<AppCardViewModel> InstallableApps { get; } = [];
    public ObservableCollection<InstallQueueItemViewModel> QueueItems { get; } = [];
    public ObservableCollection<InstallHistoryRecord> HistoryRecords { get; } = [];
    public ObservableCollection<InstallHistoryRecord> FilteredHistoryRecords { get; } = [];

    public ObservableCollection<SourceItemViewModel> Sources { get; } = [];
    public ObservableCollection<SourceItemViewModel> FilteredSources { get; } = [];
    public ObservableCollection<AppCardViewModel> ManageApps { get; } = [];

    public ObservableCollection<ScriptFileInfo> ScriptFiles { get; } = [];

    // Navigation properties
    public AppSection ActiveSection
    {
        get => _activeSection;
        set
        {
            if (SetProperty(ref _activeSection, value))
            {
                OnPropertyChanged(nameof(ActiveSectionTitle));
                OnPropertyChanged(nameof(ActiveSectionSubtitle));
                OnPropertyChanged(nameof(IsCatalogSection));
            }
        }
    }

    public bool IsCatalogSection => ActiveSection == AppSection.Catalog;

    public string ActiveSectionTitle => LocalizationService.Translate(ActiveSection switch
    {
        AppSection.Overview => "Обзор и состояние USB",
        AppSection.Catalog => CategoryCatalog.GetDefinition(SelectedCategoryKey).DisplayName,
        AppSection.Browsers => "Браузеры и поисковые системы",
        AppSection.InstallCenter => "Центр установки программ",
        AppSection.InstallQueue => "Очередь установки",
        AppSection.InstallHistory => "История установок",
        AppSection.Sources => "Источники загрузки и проверка",
        AppSection.ManageApps => "Управление каталогом apps.json",
        AppSection.Scripts => "Скрипты",
        AppSection.VcRuntimes => "Visual C++ Runtimes All-in-One",
        AppSection.Tweaker => "WindowsTweaker",
        _ => "Luma-ToolKit"
    });

    public string ActiveSectionSubtitle => LocalizationService.Translate(ActiveSection switch
    {
        AppSection.Overview => $"Профиль: {ActiveProfileDisplayName} · {ActiveProfileDescription}",
        AppSection.Catalog => $"Показано {FilteredApps.Count} из {ProfileTotalCount} программ профиля {ActiveProfileShortLabel}",
        AppSection.Browsers => "Выбирайте нужные браузеры вручную — массовая автоустановка всех браузеров отключена",
        AppSection.InstallCenter => $"Отметьте программы профиля {ActiveProfileShortLabel} и сформируйте последовательную очередь",
        AppSection.InstallQueue => "Последовательное выполнение без принудительного закрытия запущенных установщиков",
        AppSection.InstallHistory => "Журнал всех запусков установщиков и Visual C++ Runtimes (Data/Logs/install-history.json)",
        AppSection.Sources => "Приоритет: Официальный сайт → SoftPortal (только вручную) → Локальный файл USB",
        AppSection.ManageApps => $"Полный каталог: {_allCards.Count} записей (Shared, Basic, Advanced) · относительные пути",
        AppSection.Scripts => $"Папка ../Scripts/ ({ScriptFilesCount} файлов)",
        AppSection.VcRuntimes => "Инспекция и безопасный запуск Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025/install_all.bat",
        AppSection.Tweaker => "Win10Tweaker.cmd — интерактивный твикер с резервным копированием и откатом",
        _ => string.Empty
    });

    // Active Profile properties
    public string ActiveProfileKey
    {
        get => _activeProfileKey;
        private set
        {
            string normalized = ProfileKeys.NormalizeFilter(value);
            if (SetProperty(ref _activeProfileKey, normalized))
            {
                OnPropertyChanged(nameof(IsBasicProfile));
                OnPropertyChanged(nameof(IsAdvancedProfile));
                OnPropertyChanged(nameof(IsAllProfile));
                OnPropertyChanged(nameof(ActiveProfileDisplayName));
                OnPropertyChanged(nameof(ActiveProfileShortLabel));
                OnPropertyChanged(nameof(ActiveProfileDescription));
                OnPropertyChanged(nameof(ActiveProfileAccentHex));
                OnPropertyChanged(nameof(ActiveSectionSubtitle));
                SyncProfileFilterSelections();
            }
        }
    }

    public bool IsBasicProfile => string.Equals(ActiveProfileKey, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase);
    public bool IsAdvancedProfile => string.Equals(ActiveProfileKey, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase);
    public bool IsAllProfile => string.Equals(ActiveProfileKey, ProfileKeys.All, StringComparison.OrdinalIgnoreCase);

    public UserProfileDefinition? ActiveProfileDefinition =>
        _profilesConfig.Profiles.FirstOrDefault(p => string.Equals(p.Key, ActiveProfileKey, StringComparison.OrdinalIgnoreCase));

    public string ActiveProfileDisplayName => LocalizationService.Translate(ActiveProfileDefinition?.DisplayName ?? "Все программы");
    public string ActiveProfileShortLabel => LocalizationService.Translate(ActiveProfileDefinition?.ShortLabel ?? "ALL");
    public string ActiveProfileDescription => LocalizationService.Translate(ActiveProfileDefinition?.Description ?? "Единый каталог: можно фильтровать по тегам Basic / Advanced.");
    public string ActiveProfileAccentHex => ActiveProfileDefinition?.AccentHex ?? "#8B5CF6";

    // Catalog filter & search properties
    public string SelectedCategoryKey
    {
        get => _selectedCategoryKey;
        private set
        {
            if (SetProperty(ref _selectedCategoryKey, value))
            {
                OnPropertyChanged(nameof(ActiveSectionTitle));
                OnPropertyChanged(nameof(ActiveSectionSubtitle));
            }
        }
    }

    public string SelectedTypeFilter
    {
        get => _selectedTypeFilter;
        set => SetProperty(ref _selectedTypeFilter, value);
    }

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
            {
                OnPropertyChanged(nameof(HasSearchQuery));
                ApplyCatalogFilter();
                if (ActiveSection == AppSection.Overview && !string.IsNullOrWhiteSpace(value))
                {
                    ActiveSection = AppSection.Catalog;
                }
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
            }
        }
    }

    public string SortLabel => SortAscending ? "А–Я" : "Я–А";

    public CatalogViewMode ViewMode
    {
        get => _viewMode;
        private set
        {
            if (SetProperty(ref _viewMode, value))
            {
                OnPropertyChanged(nameof(IsCardsView));
                OnPropertyChanged(nameof(IsListView));
            }
        }
    }

    public bool IsCardsView => ViewMode == CatalogViewMode.Cards;
    public bool IsListView => ViewMode == CatalogViewMode.List;
    public bool IsCatalogEmpty => FilteredApps.Count == 0;

    public string ManageProfileFilter
    {
        get => _manageProfileFilter;
        set
        {
            if (SetProperty(ref _manageProfileFilter, value))
            {
                SyncProfileFilterSelections();
            }
        }
    }

    public string ManageSearchQuery
    {
        get => _manageSearchQuery;
        set
        {
            if (SetProperty(ref _manageSearchQuery, value))
            {
                ApplyManageFilter();
            }
        }
    }

    public string SourcesSearchQuery
    {
        get => _sourcesSearchQuery;
        set
        {
            if (SetProperty(ref _sourcesSearchQuery, value))
            {
                ApplySourcesFilter();
            }
        }
    }

    public bool AllowAlternativeSources
    {
        get => _settings.AllowAlternativeSources;
        set
        {
            if (_settings.AllowAlternativeSources != value)
            {
                _settings.AllowAlternativeSources = value;
                OnPropertyChanged();
                SyncSourcesLinkedCards();
                PersistSettingsSafely();
                ShowToast(
                    value ? "Альтернативные источники (SoftPortal) включены вручную." : "Используются только официальные и локальные источники.",
                    value ? "#F59E0B" : "#10B981");
            }
        }
    }


    public string HistoryFilterText
    {
        get => _historyFilterText;
        set
        {
            if (SetProperty(ref _historyFilterText, value))
            {
                ApplyHistoryFilter();
            }
        }
    }

    public BrowserLaunchTarget? SelectedSearchBrowser
    {
        get => _selectedSearchBrowser;
        set
        {
            if (SetProperty(ref _selectedSearchBrowser, value) && value is not null && !_suppressSelectionPersist)
            {
                var st = _settings.GetOrCreateProfileState(ActiveProfileKey);
                st.PreferredSearchBrowserId = value.Id;
                PersistSettingsSafely();
            }
        }
    }

    // Install Center & Queue properties
    public bool IncludeSelectedBrowsersInInstall
    {
        get => _includeSelectedBrowsersInInstall;
        set
        {
            if (SetProperty(ref _includeSelectedBrowsersInInstall, value))
            {
                OnPropertyChanged(nameof(InstallPreviewSummary));
            }
        }
    }

    public bool IncludeVcRuntimesInInstall
    {
        get => _includeVcRuntimesInInstall;
        set
        {
            if (SetProperty(ref _includeVcRuntimesInInstall, value))
            {
                if (!_suppressSelectionPersist)
                {
                    _settings.GetOrCreateProfileState(ActiveProfileKey).IncludeVcRuntimesInInstall = value;
                    PersistSettingsSafely();
                }
                OnPropertyChanged(nameof(InstallPreviewSummary));
            }
        }
    }

    public bool PreferSilentInstall
    {
        get => _preferSilentInstall;
        set
        {
            if (SetProperty(ref _preferSilentInstall, value))
            {
                _settings.PreferSilentInstall = value;
                if (!_suppressSelectionPersist)
                {
                    PersistSettingsSafely();
                }
            }
        }
    }

    public int SelectedBrowsersCount
    {
        get => _selectedBrowsersCount;
        private set
        {
            if (SetProperty(ref _selectedBrowsersCount, value))
            {
                OnPropertyChanged(nameof(InstallPreviewSummary));
            }
        }
    }

    public int SelectedInstallCount
    {
        get => _selectedInstallCount;
        private set
        {
            if (SetProperty(ref _selectedInstallCount, value))
            {
                OnPropertyChanged(nameof(InstallPreviewSummary));
            }
        }
    }

    public string InstallPreviewSummary
    {
        get
        {
            int apps = SelectedInstallCount;
            int browsers = IncludeSelectedBrowsersInInstall ? SelectedBrowsersCount : 0;
            int rt = IncludeVcRuntimesInInstall && !InstallableApps.Any(a => a.IsRuntime && a.IsInstallSelected) ? 1 : 0;
            int total = apps + browsers + rt;
            return $"Выбрано: программ {apps} · браузеров {browsers}{(rt > 0 ? " · +VC++ Runtimes" : "")} (всего {total})";
        }
    }

    public int QueueCount => QueueItems.Count;
    public bool HasQueueItems => QueueItems.Count > 0;
    public bool IsQueueEmpty => QueueItems.Count == 0;

    public bool IsQueueRunning
    {
        get => _isQueueRunning;
        private set
        {
            if (SetProperty(ref _isQueueRunning, value))
            {
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsQueueStopRequested
    {
        get => _isQueueStopRequested;
        private set
        {
            if (SetProperty(ref _isQueueStopRequested, value))
            {
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public double QueueProgressPercent
    {
        get => _queueProgressPercent;
        private set => SetProperty(ref _queueProgressPercent, value);
    }

    public string QueueStatusHeadline
    {
        get => LocalizationService.Translate(_queueStatusHeadline);
        private set => SetProperty(ref _queueStatusHeadline, value);
    }

    public string QueueCurrentOperation
    {
        get => LocalizationService.Translate(_queueCurrentOperation);
        private set => SetProperty(ref _queueCurrentOperation, value);
    }

    public int QueueSucceededCount
    {
        get => _queueSucceededCount;
        private set => SetProperty(ref _queueSucceededCount, value);
    }

    public int QueueFailedCount
    {
        get => _queueFailedCount;
        private set => SetProperty(ref _queueFailedCount, value);
    }

    public int QueueSkippedCount
    {
        get => _queueSkippedCount;
        private set => SetProperty(ref _queueSkippedCount, value);
    }

    public bool IsHistoryEmpty => FilteredHistoryRecords.Count == 0;
    public bool IsSourcesEmpty => FilteredSources.Count == 0;
    private bool _hasScriptCatalogWarnings;
    public bool HasScriptCatalogWarnings
    {
        get => _hasScriptCatalogWarnings;
        private set => SetProperty(ref _hasScriptCatalogWarnings, value);
    }
    public ObservableCollection<string> ScriptCatalogWarnings { get; } = [];
    public bool IsScriptsEmpty => ScriptFiles.Count == 0 && !HasScriptCatalogWarnings;

    // Visual C++ Runtimes properties
    public RuntimePackageStatus? VcRuntimeStatus
    {
        get => _vcRuntimeStatus;
        private set
        {
            if (SetProperty(ref _vcRuntimeStatus, value))
            {
                OnPropertyChanged(nameof(VcIsReady));
                OnPropertyChanged(nameof(VcStatusBadgeText));
                OnPropertyChanged(nameof(VcStatusAccentHex));
                OnPropertyChanged(nameof(VcHasBatPreview));
                OnPropertyChanged(nameof(VcHasWarnings));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool VcIsReady => VcRuntimeStatus?.IsReady ?? false;
    public string VcStatusBadgeText => VcRuntimeStatus switch
    {
        { IsReady: true } => "Готов к запуску",
        { InstallBatExists: true } => "Проверка не пройдена",
        _ => "Не найден"
    };
    public string VcStatusAccentHex => VcRuntimeStatus switch
    {
        { IsReady: true } => "#34D399",
        { InstallBatExists: true } => "#FBBF24",
        _ => "#F87171"
    };
    public bool VcHasBatPreview => !string.IsNullOrWhiteSpace(VcRuntimeStatus?.BatScriptContent);
    public bool VcHasWarnings => (VcRuntimeStatus?.Warnings.Count ?? 0) > 0;

    public bool VcRunAsAdmin
    {
        get => _vcRunAsAdmin;
        set => SetProperty(ref _vcRunAsAdmin, value);
    }

    public bool VcIsRunning
    {
        get => _vcIsRunning;
        private set
        {
            if (SetProperty(ref _vcIsRunning, value))
            {
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string VcOutputLog
    {
        get => _vcOutputLog;
        private set => SetProperty(ref _vcOutputLog, value);
    }

    public string VcLastResultSummary
    {
        get => _vcLastResultSummary;
        private set
        {
            if (SetProperty(ref _vcLastResultSummary, value))
            {
                OnPropertyChanged(nameof(HasVcLastResult));
            }
        }
    }

    public bool HasVcLastResult => !string.IsNullOrWhiteSpace(VcLastResultSummary);

    public string? VcLastSavedLogPath
    {
        get => _vcLastSavedLogPath;
        private set
        {
            if (SetProperty(ref _vcLastSavedLogPath, value))
            {
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    // Tweaker
    public string TweakerScriptPath
    {
        get => _tweakerScriptPath;
        private set => SetProperty(ref _tweakerScriptPath, value);
    }

    public string TweakerScriptRelativePath
    {
        get => _tweakerScriptRelativePath;
        private set => SetProperty(ref _tweakerScriptRelativePath, value);
    }

    public bool TweakerScriptExists
    {
        get => _tweakerScriptExists;
        private set => SetProperty(ref _tweakerScriptExists, value);
    }

    public string TweakerScriptSizeText
    {
        get => _tweakerScriptSizeText;
        private set => SetProperty(ref _tweakerScriptSizeText, value);
    }

    public string TweakerScriptPreview
    {
        get => _tweakerScriptPreview;
        private set => SetProperty(ref _tweakerScriptPreview, value);
    }

    public string TweakerStatusBadgeText
    {
        get => _tweakerStatusBadgeText;
        private set => SetProperty(ref _tweakerStatusBadgeText, value);
    }

    public string TweakerStatusAccentHex
    {
        get => _tweakerStatusAccentHex;
        private set => SetProperty(ref _tweakerStatusAccentHex, value);
    }

    public string TweakerStatusSummary
    {
        get => _tweakerStatusSummary;
        private set => SetProperty(ref _tweakerStatusSummary, value);
    }

    public string TweakerLastResultSummary
    {
        get => _tweakerLastResultSummary;
        private set
        {
            if (SetProperty(ref _tweakerLastResultSummary, value))
            {
                OnPropertyChanged(nameof(HasTweakerLastResult));
            }
        }
    }

    public bool HasTweakerLastResult => !string.IsNullOrWhiteSpace(TweakerLastResultSummary);

    public bool IsTweakerBusy
    {
        get => _isTweakerBusy;
        private set
        {
            if (SetProperty(ref _isTweakerBusy, value))
            {
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsTweakerDangerZoneVisible
    {
        get => _isTweakerDangerZoneVisible;
        private set => SetProperty(ref _isTweakerDangerZoneVisible, value);
    }

    public string TweakerDiagnosticsOutput
    {
        get => _tweakerDiagnosticsOutput;
        private set => SetProperty(ref _tweakerDiagnosticsOutput, value);
    }

    public string TweakerOperationSummary
    {
        get => _tweakerOperationSummary;
        private set => SetProperty(ref _tweakerOperationSummary, value);
    }

    public string TweakerBackupCountText
    {
        get => _tweakerBackupCountText;
        private set => SetProperty(ref _tweakerBackupCountText, value);
    }

    public ObservableCollection<TweakerItemViewModel> TweakerPrivacyItems => _tweakerPrivacyItems;
    public ObservableCollection<TweakerItemViewModel> TweakerSystemItems => _tweakerSystemItems;
    public ObservableCollection<TweakerItemViewModel> TweakerContextItems => _tweakerContextItems;
    public ObservableCollection<TweakerItemViewModel> TweakerAppearanceItems => _tweakerAppearanceItems;
    public ObservableCollection<TweakerItemViewModel> TweakerDangerousItems => _tweakerDangerousItems;

    public IReadOnlyList<Services.Tweaker.TweakerService.TweakerQuickSetting> TweakerQuickSettings => Services.Tweaker.TweakerService.QuickSettingsPages;

    // Dashboard / Profile statistics
    public int TotalCatalogCount => _allCards.Count;

    public int ProfileTotalCount
    {
        get => _profileTotalCount;
        private set => SetProperty(ref _profileTotalCount, value);
    }

    public int ProfileAvailableCount
    {
        get => _profileAvailableCount;
        private set => SetProperty(ref _profileAvailableCount, value);
    }

    public int ProfilePortableCount
    {
        get => _profilePortableCount;
        private set => SetProperty(ref _profilePortableCount, value);
    }

    public int ProfileInstallerCount
    {
        get => _profileInstallerCount;
        private set => SetProperty(ref _profileInstallerCount, value);
    }

    public int ProfilePackageCount
    {
        get => _profilePackageCount;
        private set => SetProperty(ref _profilePackageCount, value);
    }

    public int ProfileInstalledCount
    {
        get => _profileInstalledCount;
        private set => SetProperty(ref _profileInstalledCount, value);
    }

    public int ProfileMissingCount
    {
        get => _profileMissingCount;
        private set => SetProperty(ref _profileMissingCount, value);
    }

    public int ProfileSharedCount
    {
        get => _profileSharedCount;
        private set => SetProperty(ref _profileSharedCount, value);
    }

    public bool IsRefreshing
    {
        get => _isRefreshing;
        private set => SetProperty(ref _isRefreshing, value);
    }

    // USB Drive properties
    public bool IsDriveAvailable
    {
        get => _isDriveAvailable;
        private set => SetProperty(ref _isDriveAvailable, value);
    }

    public string DriveBadgeText
    {
        get => _driveBadgeText;
        private set => SetProperty(ref _driveBadgeText, value);
    }

    public string DriveHeaderText
    {
        get => _driveHeaderText;
        private set => SetProperty(ref _driveHeaderText, value);
    }

    public string DriveFileSystem
    {
        get => _driveFileSystem;
        private set => SetProperty(ref _driveFileSystem, value);
    }

    public string DriveVolumeLabel
    {
        get => _driveVolumeLabel;
        private set => SetProperty(ref _driveVolumeLabel, value);
    }

    public string DriveFreeText
    {
        get => _driveFreeText;
        private set => SetProperty(ref _driveFreeText, value);
    }

    public string DriveTotalText
    {
        get => _driveTotalText;
        private set => SetProperty(ref _driveTotalText, value);
    }

    public string DriveSpaceText
    {
        get => _driveSpaceText;
        private set => SetProperty(ref _driveSpaceText, value);
    }

    public double DriveUsedPercent
    {
        get => _driveUsedPercent;
        private set => SetProperty(ref _driveUsedPercent, value);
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

    public bool IsVentoyDetected
    {
        get => _isVentoyDetected;
        private set => SetProperty(ref _isVentoyDetected, value);
    }

    public string VentoyStatusText
    {
        get => _ventoyStatusText;
        private set => SetProperty(ref _ventoyStatusText, value);
    }

    public int IsoCount
    {
        get => _isoCount;
        private set => SetProperty(ref _isoCount, value);
    }



    public int ScriptFilesCount
    {
        get => _scriptFilesCount;
        private set => SetProperty(ref _scriptFilesCount, value);
    }

    public string ProgramsDirectory => _paths.ProgramsDirectory;
    public string ScriptsDirectory => _paths.ScriptsDirectory;
    public string BaseDirectory => _paths.BaseDirectory;

    // Banners & Toast
    public string WarningBanner
    {
        get => _warningBanner;
        private set
        {
            if (SetProperty(ref _warningBanner, value))
            {
                OnPropertyChanged(nameof(HasWarningBanner));
            }
        }
    }

    public bool HasWarningBanner => !string.IsNullOrWhiteSpace(WarningBanner);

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

    public int SessionErrorCount
    {
        get => _sessionErrorCount;
        private set => SetProperty(ref _sessionErrorCount, value);
    }

    // Commands
    public ICommand NavigateCommand { get; }
    public ICommand SwitchProfileCommand { get; }
    public ICommand SelectCategoryCommand { get; }
    public ICommand SetTypeFilterCommand { get; }
    public ICommand SetManageProfileFilterCommand { get; }
    public ICommand ManageProfilesCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand ToggleSortCommand { get; }
    public ICommand SetViewModeCommand { get; }

    public ICommand LaunchAppCommand { get; }
    public ICommand LaunchAppAsAdminCommand { get; }
    public ICommand LaunchPackageExecutableCommand { get; }
    public ICommand SetPackageMainExecutableCommand { get; }
    public ICommand OpenAppFolderCommand { get; }
    public ICommand CopyRelativePathCommand { get; }
    public ICommand AddAppCommand { get; }
    public ICommand EditAppCommand { get; }
    public ICommand DeleteAppCommand { get; }
    public ICommand ScanProgramsCommand { get; }
    public ICommand VerifyAppFileCommand { get; }
    public ICommand BackupConfigCommand { get; }
    public ICommand QueueSingleAppCommand { get; }

    public ICommand SelectAllBrowsersCommand { get; }
    public ICommand ClearBrowsersSelectionCommand { get; }
    public ICommand QueueSelectedBrowsersCommand { get; }
    public ICommand OpenSearchEngineCommand { get; }

    public ICommand SelectRecommendedForInstallCommand { get; }
    public ICommand SelectAvailableForInstallCommand { get; }
    public ICommand SelectAllForInstallCommand { get; }
    public ICommand ClearInstallSelectionCommand { get; }
    public ICommand BuildQueueFromSelectionCommand { get; }
    public ICommand StartQueueCommand { get; }
    public ICommand StopQueueCommand { get; }
    public ICommand RemoveQueueItemCommand { get; }
    public ICommand MoveQueueItemUpCommand { get; }
    public ICommand MoveQueueItemDownCommand { get; }
    public ICommand RetryQueueItemCommand { get; }
    public ICommand RetryAllFailedCommand { get; }
    public ICommand ClearCompletedQueueCommand { get; }
    public ICommand ClearAllQueueCommand { get; }

    public ICommand RefreshHistoryCommand { get; }
    public ICommand ClearHistoryCommand { get; }

    public ICommand AddSourceCommand { get; }
    public ICommand EditSourceCommand { get; }
    public ICommand DeleteSourceCommand { get; }
    public ICommand OpenSourceWebsiteCommand { get; }
    public ICommand OpenAlternativeSourceCommand { get; }
    public ICommand DownloadFromSourceCommand { get; }
    public ICommand CancelDownloadCommand { get; }
    public ICommand VerifySourceLocalFileCommand { get; }

    public ICommand RefreshVcRuntimesCommand { get; }
    public ICommand RunVcRuntimesCommand { get; }
    public ICommand OpenVcRuntimesFolderCommand { get; }
    public ICommand OpenVcLastLogCommand { get; }

    public ICommand RefreshScriptsCommand { get; }
    public ICommand OpenScriptItemFolderCommand { get; }
    public ICommand OpenScriptsFolderCommand { get; }

    public ICommand RefreshTweakerCommand { get; }
    public ICommand RunTweakerCommand { get; }
    public ICommand OpenTweakerScriptCommand { get; }
    public ICommand OpenTweakerScriptFolderCommand { get; }
    public ICommand DeployTweakerScriptCommand { get; }
    public ICommand ApplyRecommendedTweaksCommand { get; }
    public ICommand ApplyAllSafeTweaksCommand { get; }
    public ICommand RestoreAllTweaksCommand { get; }
    public ICommand RunTweakerDiagnosticsCommand { get; }
    public ICommand RunTweakerDiagnosticsDeepCommand { get; }
    public ICommand CreateTweakerRestorePointCommand { get; }
    public ICommand EnableFirewallCommand { get; }
    public ICommand RunTweakerNetworkCheckCommand { get; }
    public ICommand OpenTweakerQuickSettingCommand { get; }
    public ICommand RevealTweakerDangerZoneCommand { get; }
    public ICommand HideTweakerDangerZoneCommand { get; }

    public ICommand RefreshCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand OpenLogsCommand { get; }
    public ICommand OpenUsbInfoCommand { get; }
    public ICommand OpenProgramsFolderCommand { get; }
    public ICommand OpenLauncherFolderCommand { get; }
    public ICommand EnsureUsbFoldersCommand { get; }
    public ICommand MinimizeToTrayCommand { get; }
    public ICommand DismissWarningCommand { get; }
    public ICommand DismissToastCommand { get; }

    /// <summary>
    /// Initial load executed right after MainWindow loads.
    /// </summary>
    public void Initialize()
    {
        _ = _logger.CleanupOldLogs(_settings.LogRetentionDays);
        RefreshAll(showToast: false, reloadIcons: true);

        if (UsbStructureAutomationPolicy.ShouldAuditDrivesAtStartup(_settings))
        {
            RunMultiDriveProgramsAudit(
                autoCreate: UsbStructureAutomationPolicy.ShouldCreateMissingFoldersDuringAudit(_settings),
                showToast: false);
        }
    }

    public void RefreshAll(bool showToast, bool reloadIcons)
    {
        if (IsRefreshing) return;
        IsRefreshing = true;

        try
        {
            _profilesConfig = _profilesService.Load();

            ConfigLoadResult loadResult = _configService.Load();
            _appsConfig = loadResult.Config;
            string? sourcesWarn;
            _sourcesConfig = _sourcesService.Load(out sourcesWarn);

            var warnings = new List<string>();
            if (!string.IsNullOrWhiteSpace(loadResult.WarningMessage))
            {
                warnings.Add(loadResult.WarningMessage);
            }

            if (!string.IsNullOrWhiteSpace(sourcesWarn))
            {
                warnings.Add(sourcesWarn);
            }

            WarningBanner = warnings.Count > 0 ? string.Join(" ", warnings) : string.Empty;

            if (reloadIcons)
            {
                _iconExtractor.ClearCache();
            }

            _allCards.Clear();
            foreach (AppEntry entry in loadResult.Config.Applications)
            {
                _allCards.Add(CreateCard(entry));
            }
            RefreshFolderCatalogEntries();

            Sources.Clear();
            foreach (SourceEntry source in _sourcesConfig.Sources)
            {
                Sources.Add(new SourceItemViewModel(source, _settings.AllowAlternativeSources));
            }

            ApplyActiveProfileState();
            SyncSourcesLinkedCards();
            ApplySourcesFilter();
            ApplyManageFilter();
            RefreshHistory();
            RefreshVcRuntimes();
            RefreshScripts();
            RefreshTweaker();
            RefreshDriveStatus(checkAvailabilityOnReconnect: false);
            OnPropertyChanged(nameof(TotalCatalogCount));

            StartAsyncIconLoading();

            if (showToast)
            {
                ShowToast($"Обновлено: {ProfileAvailableCount} из {ProfileTotalCount} доступно ({ActiveProfileShortLabel}).", "#10B981");
            }
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    public void RefreshDriveStatus(bool checkAvailabilityOnReconnect) =>
        RefreshDriveStatusFromInfo(_driveMonitor.GetStatus(includeDetails: false), checkAvailabilityOnReconnect);

    private void RefreshDriveStatusFromInfo(DriveStatusInfo info, bool checkAvailabilityOnReconnect = false)
    {
        bool reconnected = !_wasDriveAvailable && info.IsAvailable;
        _wasDriveAvailable = info.IsAvailable;

        IsDriveAvailable = info.IsAvailable;
        DriveFileSystem = info.FileSystem;
        DriveVolumeLabel = info.VolumeLabel;
        DriveUsedPercent = info.UsedPercent;
        IsLowSpace = info.IsLowSpace;
        IsCriticalSpace = info.IsCriticalSpace;
        IsVentoyDetected = info.IsVentoyDetected;
        VentoyStatusText = info.VentoyStatusText;
        IsoCount = info.IsoImages.Count;
        ScriptFilesCount = info.ScriptFilesCount;

        if (info.IsAvailable)
        {
            string shortRoot = info.DriveRoot.TrimEnd('\\', '/');
            DriveBadgeText = $"{shortRoot} · {info.FileSystem}";
            DriveHeaderText = info.StatusText;
            DriveFreeText = ByteSizeFormatter.Format(info.FreeBytes);
            DriveTotalText = ByteSizeFormatter.Format(info.TotalBytes);
            DriveSpaceText = string.Format(
                CultureInfo.GetCultureInfo("ru-RU"),
                "Свободно {0} из {1}",
                DriveFreeText,
                DriveTotalText);

            TrayTooltipUpdated?.Invoke(
                this,
                $"Luma-ToolKit {AppVersion} ({ActiveProfileShortLabel}) — {shortRoot} ({DriveFreeText} свободно)");
        }
        else
        {
            DriveBadgeText = "Накопитель недоступен";
            DriveHeaderText = "Накопитель недоступен";
            DriveFreeText = "—";
            DriveTotalText = "—";
            DriveSpaceText = info.ErrorMessage ?? "Накопитель временно недоступен или извлечён.";
            TrayTooltipUpdated?.Invoke(this, $"Luma-ToolKit {AppVersion} — накопитель недоступен");
        }

        if (checkAvailabilityOnReconnect && reconnected)
        {
            _logger.Info("USB", $"Накопитель {info.DriveRoot} снова доступен — обновление статусов.");
            ReinspectAllCards(reloadIcons: true);
            RefreshVcRuntimes();
            RefreshScripts();
            ShowToast("Накопитель снова доступен — статусы программ обновлены.", "#10B981");
        }
    }

    public void SaveWindowBounds(double width, double height, double left, double top, bool maximized)
    {
        _settings.WindowWidth = width;
        _settings.WindowHeight = height;
        _settings.WindowLeft = left;
        _settings.WindowTop = top;
        _settings.WindowMaximized = maximized;
        _settings.Normalize();
        PersistSettingsSafely();
    }

    public void OpenProgramsFolderFromExternal() => OpenFolderOrCreate(_paths.ProgramsDirectory, "Programs");
    public void OpenLogsFromExternal() => OpenLogs();

    private void NavigateToSectionKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        if (Enum.TryParse<AppSection>(key.Trim(), ignoreCase: true, out var section))
        {
            ActiveSection = section;
            if (section == AppSection.InstallHistory) RefreshHistory();
            else if (section == AppSection.VcRuntimes) RefreshVcRuntimes();
            else if (section == AppSection.Scripts) RefreshScripts();
            else if (section == AppSection.Tweaker) RefreshTweaker();
            else if (section == AppSection.Sources) { SyncSourcesLinkedCards(); ApplySourcesFilter(); }
            else if (section == AppSection.ManageApps) ApplyManageFilter();
        }
    }

    private void SwitchProfile(string? profileKey)
    {
        string target = ProfileKeys.NormalizeFilter(profileKey);
        if (string.Equals(target, ActiveProfileKey, StringComparison.OrdinalIgnoreCase))
        {
            SyncProfileFilterSelections();
            return;
        }

        SaveCurrentProfileStateToSettings();
        ActiveProfileKey = target;
        _settings.ActiveProfile = target;
        ApplyActiveProfileState();
        PersistSettingsSafely();
        SyncProfileFilterSelections();

        _logger.Info("Profile", $"Переключён фильтр профиля: {ActiveProfileDisplayName} ({target}).");
        ShowToast($"Фильтр: {ActiveProfileDisplayName}", ActiveProfileAccentHex);
    }

    private void ManageProfiles()
    {
        ProfilesConfig? updated = _dialogs.ShowProfileManager(_profilesConfig);
        if (updated is null) return;

        try
        {
            if (!_profilesService.Save(updated, out string? saveErr))
            {
                _dialogs.ShowMessage("Профили", "Не удалось сохранить profiles.json.", saveErr, DialogTone.Error);
                return;
            }
            _profilesConfig = _profilesService.Load();

            string current = ActiveProfileKey;
            bool stillExists = string.Equals(current, ProfileKeys.All, StringComparison.OrdinalIgnoreCase) ||
                               _profilesConfig.Profiles.Any(p => string.Equals(p.Key, current, StringComparison.OrdinalIgnoreCase));
            if (!stillExists)
            {
                SaveCurrentProfileStateToSettings();
                // Fall back to "All" so the full catalog remains visible.
                ActiveProfileKey = ProfileKeys.All;
                _settings.ActiveProfile = ActiveProfileKey;
                ApplyActiveProfileState();
            }

            RebuildProfileViews();
            ApplyCatalogFilter();
            ApplyManageFilter();
            PersistSettingsSafely();
            _logger.Info("Profiles", $"Профили обновлены. Количество профилей: {_profilesConfig.Profiles.Count}.");
            ShowToast("Профили обновлены. Общий каталог Programs не изменялся.", ActiveProfileAccentHex);
        }
        catch (Exception ex)
        {
            _logger.Error("Profiles", "Не удалось сохранить профили.", ex);
            _dialogs.ShowMessage("Профили", "Не удалось сохранить профили.", ex.Message, DialogTone.Error);
        }
    }

    private void SaveCurrentProfileStateToSettings()
    {
        var st = _settings.GetOrCreateProfileState(ActiveProfileKey);
        st.SelectedCategory = SelectedCategoryKey;
        st.SortAscending = SortAscending;
        st.ViewMode = ViewMode.ToString();
        st.IncludeVcRuntimesInInstall = IncludeVcRuntimesInInstall;
        st.SelectedBrowserIds = SelectableBrowsers.Where(b => b.IsBrowserSelected).Select(b => b.Id).ToList();
        st.SelectedInstallAppIds = InstallableApps.Where(a => a.IsInstallSelected).Select(a => a.Id).ToList();
        if (SelectedSearchBrowser is not null)
        {
            st.PreferredSearchBrowserId = SelectedSearchBrowser.Id;
        }
        st.Normalize();
    }

    private void ApplyActiveProfileState()
    {
        _suppressSelectionPersist = true;
        try
        {
            ProfileUiState st = _settings.GetOrCreateProfileState(ActiveProfileKey);
            SelectedCategoryKey = CategoryCatalog.NormalizeFilterKey(st.SelectedCategory);
            if (!Categories.Any(category => string.Equals(category.Key, SelectedCategoryKey, StringComparison.OrdinalIgnoreCase)))
            {
                SelectedCategoryKey = "All";
            }
            SortAscending = st.SortAscending;
            ViewMode = string.Equals(st.ViewMode, nameof(CatalogViewMode.List), StringComparison.OrdinalIgnoreCase)
                ? CatalogViewMode.List
                : CatalogViewMode.Cards;
            IncludeVcRuntimesInInstall = st.IncludeVcRuntimesInInstall;

            var selectedBrowsers = new HashSet<string>(st.SelectedBrowserIds, StringComparer.OrdinalIgnoreCase);
            var selectedInstalls = new HashSet<string>(st.SelectedInstallAppIds, StringComparer.OrdinalIgnoreCase);

            foreach (var card in _allCards)
            {
                card.SetBrowserSelectedSilent(card.IsSelectableBrowser && selectedBrowsers.Contains(card.Id));
                card.SetInstallSelectedSilent(card.Entry.BelongsToProfile(ActiveProfileKey) && selectedInstalls.Contains(card.Id));
            }

            RebuildProfileViews(st.PreferredSearchBrowserId);
        }
        finally
        {
            _suppressSelectionPersist = false;
        }
    }

    private bool _suppressProfileFilterSync;

    private void RebuildProfileFilterOptions()
    {
        _suppressProfileFilterSync = true;
        try
        {
            CatalogProfileFilters.Clear();
            CatalogProfileFilters.Add(new ProfileFilterOption(ProfileKeys.All, "Все", isAll: true));
            foreach (var p in _profilesConfig.Profiles)
            {
                CatalogProfileFilters.Add(new ProfileFilterOption(p.Key, p.DisplayName));
            }

            ManageProfileFilterOptions.Clear();
            ManageProfileFilterOptions.Add(new ProfileFilterOption("All", "Все", isAll: true));
            ManageProfileFilterOptions.Add(new ProfileFilterOption(ProfileKeys.Shared, "Shared"));
            foreach (var p in _profilesConfig.Profiles)
            {
                ManageProfileFilterOptions.Add(new ProfileFilterOption(p.Key, p.DisplayName));
            }

            WireProfileFilterOptionHandlers(CatalogProfileFilters, isManage: false);
            WireProfileFilterOptionHandlers(ManageProfileFilterOptions, isManage: true);
            SyncProfileFilterSelections();
        }
        finally
        {
            _suppressProfileFilterSync = false;
        }
    }

    private void WireProfileFilterOptionHandlers(IEnumerable<ProfileFilterOption> options, bool isManage)
    {
        foreach (var opt in options)
        {
            var captured = opt;
            captured.PropertyChanged += (_, e) =>
            {
                if (_suppressProfileFilterSync) return;
                if (e.PropertyName != nameof(ProfileFilterOption.IsSelected)) return;
                if (!captured.IsSelected) return;

                if (isManage)
                {
                    SetManageProfileFilter(captured.Key);
                }
                else
                {
                    SwitchProfile(captured.Key);
                }
            };
        }
    }

    private void SyncProfileFilterSelections()
    {
        _suppressProfileFilterSync = true;
        try
        {
            foreach (var opt in CatalogProfileFilters)
            {
                opt.IsSelected = string.Equals(opt.Key, ActiveProfileKey, StringComparison.OrdinalIgnoreCase);
            }

            foreach (var opt in ManageProfileFilterOptions)
            {
                opt.IsSelected = string.Equals(opt.Key, ManageProfileFilter, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            _suppressProfileFilterSync = false;
        }
    }

    private void RebuildProfileViews(string? preferredSearchBrowserId = null)
    {
        RebuildProfileFilterOptions();
        var profileCards = _allCards.Where(c => c.Entry.BelongsToProfile(ActiveProfileKey)).ToList();

        // Update Dashboard statistics
        ProfileTotalCount = profileCards.Count;
        ProfileAvailableCount = profileCards.Count(c => c.IsAvailable);
        ProfilePortableCount = profileCards.Count(c => c.ProgramType == ProgramType.Portable && (c.HasPortable || c.IsAvailable));
        ProfileInstallerCount = profileCards.Count(c => c.HasInstaller);
        ProfilePackageCount = profileCards.Count(c => c.ProgramType == ProgramType.Package);
        ProfileInstalledCount = profileCards.Count(c => c.IsInstalledOnWindows);
        ProfileMissingCount = profileCards.Count(c => c.IsMissing);
        ProfileSharedCount = profileCards.Count(c => c.IsShared);

        // Update Sidebar category counts for the ACTIVE profile
        foreach (var catVm in Categories)
        {
            catVm.Count = catVm.IsAll
                ? profileCards.Count
                : profileCards.Count(c => string.Equals(c.CategoryKey, catVm.Key, StringComparison.OrdinalIgnoreCase));
            catVm.IsSelected = string.Equals(catVm.Key, SelectedCategoryKey, StringComparison.OrdinalIgnoreCase);
        }

        // Recommended apps for Overview page
        var recIds = new HashSet<string>(
            ActiveProfileDefinition?.RecommendedAppIds
            ?? _profilesConfig.Profiles.SelectMany(p => p.RecommendedAppIds),
            StringComparer.OrdinalIgnoreCase);
        RecommendedApps.Clear();
        foreach (var card in profileCards
            .Where(c => c.IsRecommended || recIds.Contains(c.Id))
            .OrderByDescending(c => c.IsAvailable)
            .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(10))
        {
            RecommendedApps.Add(card);
        }

        // Browsers section (Shared across profiles — selectable multi-select cards + Edge System)
        SelectableBrowsers.Clear();
        SystemBrowsers.Clear();
        foreach (var browser in _allCards
            .Where(c => c.IsBrowser)
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            if (browser.IsSystemApp)
            {
                SystemBrowsers.Add(browser);
            }
            else
            {
                SelectableBrowsers.Add(browser);
            }
        }

        RebuildBrowserLaunchTargets(preferredSearchBrowserId ?? _settings.GetOrCreateProfileState(ActiveProfileKey).PreferredSearchBrowserId);
        SelectedBrowsersCount = SelectableBrowsers.Count(b => b.IsBrowserSelected);

        // Install Center checklist for active profile (exclude browsers shown separately and System apps)
        InstallableApps.Clear();
        foreach (var card in profileCards
            .Where(c => !c.IsBrowser && !c.IsSystemApp)
            .OrderByDescending(c => c.HasInstaller || c.IsAvailable)
            .ThenBy(c => c.CategoryDisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            InstallableApps.Add(card);
        }

        SelectedInstallCount = InstallableApps.Count(a => a.IsInstallSelected);

        ApplyCatalogFilter();
        OnPropertyChanged(nameof(ActiveSectionSubtitle));
        OnPropertyChanged(nameof(InstallPreviewSummary));
    }

    private void RebuildBrowserLaunchTargets(string preferredId)
    {
        BrowserLaunchTargets.Clear();
        BrowserLaunchTargets.Add(new BrowserLaunchTarget(
            "system-default",
            "Браузер по умолчанию Windows",
            null,
            IsSystemDefault: true));

        foreach (var b in _allCards.Where(c => c.IsBrowser))
        {
            string? exe = b.InstalledExecutablePath ?? b.PortableExecutablePath;
            if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe))
            {
                string tag = b.IsSystemApp ? "Windows" : (b.IsInstalledOnWindows ? "установлен" : "Portable");
                BrowserLaunchTargets.Add(new BrowserLaunchTarget(
                    b.Id,
                    $"{b.Name} ({tag})",
                    exe,
                    IsSystemDefault: false));
            }
        }

        SelectedSearchBrowser = BrowserLaunchTargets.FirstOrDefault(t =>
            string.Equals(t.Id, preferredId, StringComparison.OrdinalIgnoreCase)) ?? BrowserLaunchTargets[0];
    }

    private void ApplyCatalogFilter()
    {
        IEnumerable<AppCardViewModel> query = _allCards.Where(c => c.Entry.BelongsToProfile(ActiveProfileKey));

        if (!string.Equals(SelectedCategoryKey, "All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(card => string.Equals(
                card.CategoryKey,
                SelectedCategoryKey,
                StringComparison.OrdinalIgnoreCase));
        }

        if (!string.Equals(SelectedTypeFilter, "All", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(SelectedTypeFilter, "Available", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(c => c.IsAvailable);
            }
            else if (string.Equals(SelectedTypeFilter, "Missing", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(c => c.IsMissing);
            }
            else if (Enum.TryParse<ProgramType>(SelectedTypeFilter, ignoreCase: true, out var pt))
            {
                query = query.Where(c => c.ProgramType == pt);
            }
        }

        if (!_settings.ShowMissingApplications)
        {
            query = query.Where(c => c.IsAvailable);
        }

        if (!string.IsNullOrWhiteSpace(SearchQuery))
        {
            string term = SearchQuery.Trim();
            query = query.Where(c =>
                c.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
                c.Description.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
                c.CategoryDisplayName.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
                c.ProgramTypeLabel.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                c.RelativePath.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        query = SortAscending
            ? query.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            : query.OrderByDescending(c => c.Name, StringComparer.CurrentCultureIgnoreCase);

        var filtered = query.ToList();

        FilteredApps.Clear();
        foreach (var item in filtered)
        {
            FilteredApps.Add(item);
        }

        // Build grouped sections (all visible at once).
        FilteredCategoryGroups.Clear();
        foreach (var def in CategoryCatalog.AssignableCategories)
        {
            var items = filtered.Where(c => string.Equals(c.CategoryKey, def.Key, StringComparison.OrdinalIgnoreCase)).ToList();
            if (items.Count == 0) continue;

            var group = new CatalogCategoryGroup(def.Key, def.DisplayName, def.IconKey, def.AccentHex);
            foreach (var item in items)
            {
                group.Apps.Add(item);
            }
            FilteredCategoryGroups.Add(group);
        }

        OnPropertyChanged(nameof(IsCatalogEmpty));
        OnPropertyChanged(nameof(ActiveSectionSubtitle));
    }

    private void SetManageProfileFilter(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            key = "All";
        }

        if (string.Equals(ManageProfileFilter, key, StringComparison.OrdinalIgnoreCase))
        {
            ApplyManageFilter();
            return;
        }

        ManageProfileFilter = key; // setter syncs selections
        ApplyManageFilter();
    }

    private void ApplyManageFilter()
    {
        IEnumerable<AppCardViewModel> query = _allCards;

        if (string.Equals(ManageProfileFilter, ProfileKeys.Shared, StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(c => c.IsShared);
        }
        else if (!string.IsNullOrWhiteSpace(ManageProfileFilter) &&
                 !string.Equals(ManageProfileFilter, "All", StringComparison.OrdinalIgnoreCase))
        {
            // Specific profile: show apps explicitly tagged for that profile (excluding "shared to all").
            query = query.Where(c => !c.IsShared && c.Entry.BelongsToProfile(ManageProfileFilter));
        }

        if (!string.IsNullOrWhiteSpace(ManageSearchQuery))
        {
            string term = ManageSearchQuery.Trim();
            query = query.Where(c =>
                c.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
                c.Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                c.CategoryDisplayName.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
                c.RelativePath.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        ManageApps.Clear();
        foreach (var card in query.OrderBy(c => c.ProfileScopeLabel).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            ManageApps.Add(card);
        }
    }

    private void SyncSourcesLinkedCards()
    {
        var bySourceId = _allCards
            .GroupBy(c => c.Entry.EffectiveSourceId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var src in Sources)
        {
            bySourceId.TryGetValue(src.Id, out var linked);
            src.UpdateLinkedCard(linked, _settings.AllowAlternativeSources);
        }
    }

    private void ApplySourcesFilter()
    {
        IEnumerable<SourceItemViewModel> query = Sources;
        if (!string.IsNullOrWhiteSpace(SourcesSearchQuery))
        {
            string term = SourcesSearchQuery.Trim();
            query = query.Where(s =>
                s.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
                s.Publisher.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
                s.OfficialWebsite.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.Notes.Contains(term, StringComparison.CurrentCultureIgnoreCase));
        }

        FilteredSources.Clear();
        foreach (var s in query.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            FilteredSources.Add(s);
        }

        OnPropertyChanged(nameof(IsSourcesEmpty));
    }

    private void SelectCategory(CategoryItemViewModel? item)
    {
        if (item is null) return;
        SelectedCategoryKey = item.Key;
        foreach (var cat in Categories)
        {
            cat.IsSelected = ReferenceEquals(cat, item);
        }

        _settings.GetOrCreateProfileState(ActiveProfileKey).SelectedCategory = item.Key;
        _settings.SelectedCategory = item.Key;
        PersistSettingsSafely();
        ActiveSection = AppSection.Catalog;
        ApplyCatalogFilter();
    }

    private void ToggleSort()
    {
        SortAscending = !SortAscending;
        _settings.GetOrCreateProfileState(ActiveProfileKey).SortAscending = SortAscending;
        _settings.SortAscending = SortAscending;
        PersistSettingsSafely();
        ApplyCatalogFilter();
    }

    private void SetViewMode(string? mode)
    {
        CatalogViewMode parsed = string.Equals(mode, nameof(CatalogViewMode.List), StringComparison.OrdinalIgnoreCase)
            ? CatalogViewMode.List
            : CatalogViewMode.Cards;
        if (ViewMode == parsed) return;

        ViewMode = parsed;
        _settings.GetOrCreateProfileState(ActiveProfileKey).ViewMode = parsed.ToString();
        _settings.ViewMode = parsed.ToString();
        PersistSettingsSafely();
    }

    private async Task LaunchCardAsync(AppCardViewModel? card, bool forceAdmin)
    {
        if (card is null) return;

        if (VcRuntimesService.IsDedicatedRuntime(card.Entry))
        {
            ActiveSection = AppSection.VcRuntimes;
            RefreshVcRuntimes();
            return;
        }

        // For unknown/non-portable installers, launch strictly on explicit user click;
        // if BAT/CMD script, show preview notice if not the dedicated VC++ Runtimes page.
        string? targetExe = card.SelectedPackageExecutable;
        if (!card.IsPackageApp)
        {
            targetExe = null;
        }

        bool useInstalledBrowser = card.IsBrowser && card.IsInstalledOnWindows &&
                                   !forceAdmin && !string.IsNullOrEmpty(card.InstalledExecutablePath);
        if (useInstalledBrowser)
        {
            targetExe = card.InstalledExecutablePath;
        }

        string launchKey = $"app:{card.Entry.Id}:{targetExe ?? string.Empty}";
        if (!_activeLaunchKeys.Add(launchKey))
        {
            ShowToast($"Запуск «{card.Entry.Name}» уже выполняется...", "#F59E0B");
            return;
        }

        try
        {
            string? resolvedToVerify = ResolveLocalExecutableForSecurityGate(card.Entry, targetExe);
            if (!string.IsNullOrWhiteSpace(resolvedToVerify))
            {
                SourceEntry? src = FindSourceById(card.Entry.EffectiveSourceId);
                string? expectedSha = !string.IsNullOrWhiteSpace(card.Entry.Sha256) ? card.Entry.Sha256 : src?.Sha256;
                if (!await AuthorizeExecutableLaunchAsync(card.Entry.Name, resolvedToVerify, expectedSha, src?.Publisher))
                {
                    return;
                }
            }

            string? workingDirectoryOverride = null;
            bool deployPortable = card.ProgramType == ProgramType.Portable && targetExe is null && !useInstalledBrowser;
            if (deployPortable && !string.IsNullOrWhiteSpace(resolvedToVerify) && File.Exists(resolvedToVerify))
            {
                string sourceDirectory = FindPortableSourceDirectory(resolvedToVerify);
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrWhiteSpace(desktop))
                {
                    desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop");
                }

                ShowToast(LocalizationService.Translate("Копирование Portable-папки на рабочий стол..."), "#22D3EE");
                PortableDeploymentResult deployment = await Task.Run(() =>
                    PortableDeploymentService.DeployExecutable(sourceDirectory, resolvedToVerify, desktop, card.Entry.Name));
                if (!deployment.IsSuccess || string.IsNullOrWhiteSpace(deployment.DeployedExecutablePath))
                {
                    _dialogs.ShowMessage(
                        "Не удалось подготовить Portable-копию",
                        $"Не удалось скопировать Portable-папку: {deployment.Message}",
                        $"Программа: {card.Entry.Name}\nИсходный файл: {resolvedToVerify}",
                        DialogTone.Error);
                    return;
                }

                targetExe = deployment.DeployedExecutablePath;
                workingDirectoryOverride = Path.GetDirectoryName(deployment.DeployedExecutablePath);
            }

            LaunchResult result = _launcher.Launch(
                card.Entry,
                forceRunAsAdmin: forceAdmin,
                overrideExecutablePath: targetExe,
                workingDirectoryOverride: workingDirectoryOverride);
            if (result.IsSuccess)
            {
                ShowToast(result.Message, "#10B981");
                if (_settings.MinimizeToTrayOnLaunch)
                {
                    RequestMinimizeToTray?.Invoke(this, EventArgs.Empty);
                }
            }
            else if (result.Status == LaunchStatus.CancelledByUser)
            {
                ShowToast(result.Message, "#F59E0B");
            }
            else
            {
                _dialogs.ShowMessage(
                    "Не удалось запустить программу",
                    result.Message,
                    $"Путь: {card.RelativePath}\nПоместите файл на USB в папку {card.FolderRelativePath} или проверьте раздел «Источники».",
                    result.Status == LaunchStatus.FileNotFound ? DialogTone.Warning : DialogTone.Error);
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Launcher", $"Непредвиденная ошибка запуска «{card.Entry.Name}»: {ex.Message}", ex);
            _dialogs.ShowMessage(
                "Ошибка запуска",
                $"Не удалось запустить «{card.Entry.Name}».",
                ex.ToString(),
                DialogTone.Error);
        }
        finally
        {
            _activeLaunchKeys.Remove(launchKey);
        }
    }

    private static string FindPortableSourceDirectory(string executablePath)
    {
        string executableDirectory = Path.GetDirectoryName(Path.GetFullPath(executablePath))
                                     ?? throw new InvalidOperationException("Executable folder is unavailable.");
        string candidate = executableDirectory;
        for (int depth = 0; depth < 8 && !string.IsNullOrWhiteSpace(candidate); depth++)
        {
            if (string.Equals(Path.GetFileName(candidate), "Portable", StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }

            string? parent = Path.GetDirectoryName(candidate);
            if (string.IsNullOrWhiteSpace(parent) || string.Equals(parent, candidate,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            {
                break;
            }
            candidate = parent;
        }

        // Some legacy Portable entries live in an Installer directory or directly in the app folder.
        // Copy the folder containing the selected executable rather than the whole Programs tree.
        return executableDirectory;
    }

    private async Task LaunchSelectedPackageExecutableAsync(AppCardViewModel? card)
    {
        if (card is null) return;
        if (VcRuntimesService.IsDedicatedRuntime(card.Entry))
        {
            ActiveSection = AppSection.VcRuntimes;
            RefreshVcRuntimes();
            return;
        }
        if (string.IsNullOrWhiteSpace(card.SelectedPackageExecutable)) return;

        string launchKey = $"pkg:{card.Entry.Id}:{card.SelectedPackageExecutable}";
        if (!_activeLaunchKeys.Add(launchKey))
        {
            ShowToast($"Запуск «{Path.GetFileName(card.SelectedPackageExecutable)}» уже выполняется...", "#F59E0B");
            return;
        }

        try
        {
            string? resolvedToVerify = ResolveLocalExecutableForSecurityGate(card.Entry, card.SelectedPackageExecutable);
            if (!string.IsNullOrWhiteSpace(resolvedToVerify))
            {
                SourceEntry? src = FindSourceById(card.Entry.EffectiveSourceId);
                if (!await AuthorizeExecutableLaunchAsync(Path.GetFileName(resolvedToVerify), resolvedToVerify, expectedSha256: null, src?.Publisher))
                {
                    return;
                }
            }

            LaunchResult result = _launcher.Launch(card.Entry, forceRunAsAdmin: false, overrideExecutablePath: card.SelectedPackageExecutable);
            if (result.IsSuccess)
            {
                ShowToast($"Запуск {Path.GetFileName(card.SelectedPackageExecutable)}...", "#10B981");
            }
            else
            {
                _dialogs.ShowMessage("Ошибка запуска файла пакета", result.Message, card.SelectedPackageExecutable, DialogTone.Warning);
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Launcher", $"Непредвиденная ошибка запуска файла пакета «{card.Entry.Name}»: {ex.Message}", ex);
            _dialogs.ShowMessage("Ошибка запуска файла пакета", ex.Message, ex.ToString(), DialogTone.Error);
        }
        finally
        {
            _activeLaunchKeys.Remove(launchKey);
        }
    }

    private string? ResolveLocalExecutableForSecurityGate(AppEntry entry, string? overrideExecutablePath)
    {
        if (entry.ParsedProgramType == ProgramType.System && string.IsNullOrWhiteSpace(overrideExecutablePath))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(overrideExecutablePath))
        {
            if (Path.IsPathRooted(overrideExecutablePath) && File.Exists(overrideExecutablePath))
            {
                return overrideExecutablePath;
            }
            string? resolvedOverride = _paths.TryResolvePath(overrideExecutablePath);
            if (!string.IsNullOrWhiteSpace(resolvedOverride) && File.Exists(resolvedOverride))
            {
                return resolvedOverride;
            }
        }

        var inspected = _availability.Inspect(entry);
        return !string.IsNullOrWhiteSpace(inspected.ResolvedPrimaryExecutable) && File.Exists(inspected.ResolvedPrimaryExecutable)
            ? inspected.ResolvedPrimaryExecutable
            : null;
    }

    private async Task<bool> AuthorizeExecutableLaunchAsync(
        string displayName,
        string fullPath,
        string? expectedSha256,
        string? expectedPublisher)
    {
        FileVerificationResult verify;
        try
        {
            verify = await _verification.VerifyFileAsync(
                fullPath,
                string.IsNullOrWhiteSpace(expectedSha256) ? null : expectedSha256,
                expectedPublisher);
        }
        catch (Exception ex)
        {
            _logger.Error("SecurityGate", $"Ошибка проверки файла «{displayName}» ({fullPath}): {ex.Message}", ex);
            _dialogs.ShowMessage(
                "Запуск заблокирован — ошибка проверки",
                $"Не удалось выполнить проверку SHA-256 / цифровой подписи для «{displayName}».",
                $"Файл: {fullPath}\nОшибка: {ex.Message}\nАвтоматический запуск при ошибке проверки запрещён.",
                DialogTone.Error);
            return false;
        }

        FileSecurityAssessment assessment = SecurityGatePolicy.Evaluate(
            verify,
            requirePublisherMatch: !string.IsNullOrWhiteSpace(expectedPublisher));
        if (assessment.IsHardBlocked)
        {
            _logger.Error("SecurityGate", $"ЗАБЛОКИРОВАН запуск «{displayName}» ({fullPath}): {assessment.UserReason} | {verify.Summary}");
            _dialogs.ShowMessage(
                "Запуск заблокирован проверкой безопасности",
                assessment.UserReason,
                assessment.Detail,
                DialogTone.Error);
            return false;
        }

        if (assessment.RequiresExplicitConfirmation)
        {
            if (_unsignedApprovals.IsApproved(fullPath, verify.ActualSha256))
            {
                return true;
            }

            bool approved = _dialogs.ShowConfirm(
                "Неподписанный файл — требуется подтверждение",
                $"Файл «{Path.GetFileName(fullPath)}» ({displayName}) не имеет цифровой подписи Windows.",
                assessment.UserReason + "\n\n" + assessment.Detail +
                "\n\nПодтверждение действует ТОЛЬКО для этого конкретного файла (и его текущего SHA-256) в рамках текущей сессии и НЕ разрешает запуск других неподписанных файлов.",
                "Запустить этот файл",
                "Отмена");

            if (!approved)
            {
                _logger.Warn("SecurityGate", $"Пользователь отменил запуск неподписанного файла «{displayName}» ({fullPath}).");
                ShowToast($"Запуск неподписанного файла «{displayName}» отменён.", "#F59E0B");
                return false;
            }

            if (!string.IsNullOrWhiteSpace(verify.ActualSha256))
            {
                _unsignedApprovals.RecordApproval(fullPath, verify.ActualSha256);
                _logger.Warn("SecurityGate", $"Пользователь подтвердил запуск неподписанного файла «{displayName}» ({Path.GetFileName(fullPath)}, SHA-256: {verify.ActualSha256}).");
            }
        }

        return true;
    }

    private void SetSelectedPackageMainExecutable(AppCardViewModel? card)
    {
        if (card is null || string.IsNullOrWhiteSpace(card.SelectedPackageExecutable)) return;
        card.Entry.MainExecutable = card.SelectedPackageExecutable;
        card.RefreshAvailability(_availability);
        if (SaveAppsConfig(out string? err))
        {
            ShowToast($"Главный EXE для «{card.Name}» сохранён: {Path.GetFileName(card.SelectedPackageExecutable)}", "#10B981");
        }
        else
        {
            _dialogs.ShowMessage("Ошибка сохранения", $"Не удалось обновить apps.json: {err}", null, DialogTone.Error);
        }
    }

    private void OpenAppFolder(AppCardViewModel? card)
    {
        if (card is null) return;
        string? selectFile = card.ResolvedPath is not null && File.Exists(card.ResolvedPath) ? card.ResolvedPath : null;
        string? folder = selectFile is not null
            ? Path.GetDirectoryName(selectFile)
            : card.ResolvedProgramFolder;

        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            if (!string.IsNullOrWhiteSpace(folder) &&
                _dialogs.ShowConfirm(
                    "Папка программы отсутствует",
                    $"Папка для «{card.Name}» ещё не создана на USB.",
                    $"Создать папку:\n{folder}\n(с подпапками Installer / Portable / Package)?",
                    "Создать папку",
                    "Отмена"))
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    string sub = card.ProgramType switch
                    {
                        ProgramType.Installer => "Installer",
                        ProgramType.Package => "Package",
                        _ => "Portable"
                    };
                    Directory.CreateDirectory(Path.Combine(folder, sub));
                    _launcher.OpenFolderInExplorer(folder, null, out _);
                    ShowToast($"Создана папка для «{card.Name}».", "#10B981");
                }
                catch (Exception ex)
                {
                    _dialogs.ShowMessage("Ошибка", $"Не удалось создать папку: {ex.Message}", null, DialogTone.Error);
                }
            }

            return;
        }

        if (!_launcher.OpenFolderInExplorer(folder, selectFile, out string? error))
        {
            ShowToast(error ?? "Не удалось открыть папку.", "#EF4444");
        }
    }

    private void CopyRelativePath(AppCardViewModel? card)
    {
        if (card is null) return;
        try
        {
            Clipboard.SetText(card.RelativePath);
            ShowToast($"Скопировано: {card.RelativePath}", "#06B6D4");
        }
        catch (Exception ex)
        {
            _logger.Warn("Clipboard", $"Не удалось скопировать путь: {ex.Message}");
        }
    }

    private void AddApplication()
    {
        string? defaultCat = string.Equals(SelectedCategoryKey, "All", StringComparison.OrdinalIgnoreCase)
            ? null
            : SelectedCategoryKey;

        AppEntry? created = _dialogs.ShowAppEditor(null, defaultCat, ActiveProfileKey);
        if (created is null) return;

        var usedIds = new HashSet<string>(_allCards.Select(c => c.Id), StringComparer.OrdinalIgnoreCase);
        created.Id = IdGenerator.EnsureUnique(created.Id, created.Name, usedIds);
        if (string.IsNullOrWhiteSpace(created.SourceId)) created.SourceId = created.Id;

        _programsStructure.EnsureAppFolder(created, out _, out _);

        var card = CreateCard(created);
        _allCards.Add(card);

        if (SaveAppsConfig(out string? err))
        {
            _logger.Info("Catalog", $"Добавлена программа «{created.Name}» ({created.ProgramType}): {created.EffectiveExecutablePath}");
            RebuildProfileViews();
            ApplyManageFilter();
            SyncSourcesLinkedCards();
            _ = card.LoadIconAsync(_iconExtractor, CancellationToken.None);
            ShowToast($"Добавлено: {created.Name}", "#10B981");
        }
        else
        {
            _allCards.Remove(card);
            _dialogs.ShowMessage("Ошибка сохранения", $"Не удалось сохранить apps.json: {err}", null, DialogTone.Error);
        }
    }

    private void EditApplication(AppCardViewModel? card)
    {
        if (card is null) return;
        AppEntry snapshot = card.Entry.Clone();
        AppEntry? updated = _dialogs.ShowAppEditor(snapshot);
        if (updated is null) return;

        _programsStructure.EnsureAppFolder(updated, out _, out _);
        card.ApplyUpdatedEntry(updated, _paths, _availability);

        if (SaveAppsConfig(out string? err))
        {
            _logger.Info("Catalog", $"Обновлена карточка «{updated.Name}» ({updated.ProgramType}).");
            RebuildProfileViews();
            ApplyManageFilter();
            SyncSourcesLinkedCards();
            _ = card.LoadIconAsync(_iconExtractor, CancellationToken.None);
            ShowToast($"Сохранено: {updated.Name}", "#10B981");
        }
        else
        {
            card.ApplyUpdatedEntry(snapshot, _paths, _availability);
            _dialogs.ShowMessage("Ошибка сохранения", $"Не удалось сохранить apps.json: {err}", null, DialogTone.Error);
        }
    }

    private void DeleteApplication(AppCardViewModel? card)
    {
        if (card is null) return;
        if (_settings.ConfirmBeforeDelete)
        {
            bool confirmed = _dialogs.ShowConfirm(
                "Удалить карточку из каталога?",
                $"Удалить запись «{card.Name}» из apps.json?",
                "Файлы программы на USB-накопителе НЕ будут удалены или изменены.",
                "Удалить карточку",
                "Отмена",
                isDanger: true);

            if (!confirmed) return;
        }

        int idx = _allCards.IndexOf(card);
        if (idx < 0) return;

        _allCards.RemoveAt(idx);
        if (SaveAppsConfig(out string? err))
        {
            _logger.Info("Catalog", $"Удалена карточка «{card.Name}» из apps.json (файлы на USB сохранены).");
            RebuildProfileViews();
            ApplyManageFilter();
            SyncSourcesLinkedCards();
            ShowToast($"Удалено из каталога: {card.Name} (файлы сохранены)", "#F59E0B");
        }
        else
        {
            _allCards.Insert(idx, card);
            _dialogs.ShowMessage("Ошибка сохранения", $"Не удалось обновить apps.json: {err}", null, DialogTone.Error);
        }
    }

    private void ScanForPrograms()
    {
        var existing = _allCards.Select(c => c.Entry).ToArray();
        IReadOnlyList<AppEntry>? selected = _dialogs.ShowScanPrograms(existing);
        if (selected is null || selected.Count == 0) return;

        var usedIds = new HashSet<string>(_allCards.Select(c => c.Id), StringComparer.OrdinalIgnoreCase);
        var addedCards = new List<AppCardViewModel>();
        foreach (var entry in selected)
        {
            entry.Id = IdGenerator.EnsureUnique(entry.Id, entry.Name, usedIds);
            if (string.IsNullOrWhiteSpace(entry.SourceId)) entry.SourceId = entry.Id;
            var card = CreateCard(entry);
            _allCards.Add(card);
            addedCards.Add(card);
        }

        if (SaveAppsConfig(out string? err))
        {
            _logger.Info("Scanner", $"Импортировано программ из Programs/: {addedCards.Count}.");
            RebuildProfileViews();
            ApplyManageFilter();
            SyncSourcesLinkedCards();
            StartAsyncIconLoading();
            ShowToast($"Добавлено программ: {addedCards.Count}", "#10B981");
        }
        else
        {
            foreach (var c in addedCards) _allCards.Remove(c);
            _dialogs.ShowMessage("Ошибка сохранения", $"Не удалось сохранить apps.json: {err}", null, DialogTone.Error);
        }
    }

    private async Task VerifyAppCardAsync(AppCardViewModel? card)
    {
        if (card is null) return;
        string? file = card.InstallerExecutablePath ?? card.ResolvedPath;
        if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
        {
            _dialogs.ShowMessage("Файл не найден", $"Для «{card.Name}» нет локального файла на USB для проверки.", card.RelativePath, DialogTone.Warning);
            return;
        }

        card.IsVerifying = true;
        try
        {
            SourceEntry? src = _sourcesService.FindById(_sourcesConfig, card.Entry.EffectiveSourceId);
            string? expectedHash = !string.IsNullOrWhiteSpace(card.Entry.Sha256) ? card.Entry.Sha256 : src?.Sha256;
            string? expectedPub = src?.Publisher;

            FileVerificationResult res = await _verification.VerifyFileAsync(file, expectedHash, expectedPub);
            card.VerificationSummary = res.Summary;
            _logger.Info("Verify", $"Проверка «{card.Name}» ({Path.GetFileName(file)}): {res.Summary} | SHA-256: {res.ActualSha256}");

            var detail = new StringBuilder();
            detail.AppendLine($"Файл: {file}");
            detail.AppendLine($"Размер: {ByteSizeFormatter.Format(res.FileSizeBytes)}");
            detail.AppendLine($"SHA-256: {res.ActualSha256}");
            if (!string.IsNullOrWhiteSpace(res.ExpectedSha256))
            {
                detail.AppendLine($"Эталон:  {res.ExpectedSha256} ({(res.HashMatches == true ? "СОВПАДАЕТ" : "НЕ СОВПАДАЕТ!")})");
            }
            if (!string.IsNullOrWhiteSpace(res.SignerSubject))
            {
                detail.AppendLine($"Издатель: {res.SignerSubject}");
            }

            DialogTone tone = res.HashMatches == false || res.SignatureStatus == SignatureStatus.UntrustedOrInvalid
                ? DialogTone.Error
                : res.SignatureStatus == SignatureStatus.ValidTrusted && res.HashMatches != false
                    ? DialogTone.Success
                    : DialogTone.Info;

            _dialogs.ShowMessage($"Проверка «{card.Name}»", res.Summary, detail.ToString().TrimEnd(), tone);
        }
        finally
        {
            card.IsVerifying = false;
        }
    }

    private void CreateManualBackup()
    {
        try
        {
            Directory.CreateDirectory(_paths.BackupsDirectory);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            int copied = 0;

            if (File.Exists(_paths.AppsConfigPath))
            {
                File.Copy(_paths.AppsConfigPath, Path.Combine(_paths.BackupsDirectory, $"apps.manual-{stamp}.json"), true);
                copied++;
            }
            if (File.Exists(_paths.ProfilesConfigPath))
            {
                File.Copy(_paths.ProfilesConfigPath, Path.Combine(_paths.BackupsDirectory, $"profiles.manual-{stamp}.json"), true);
                copied++;
            }
            if (File.Exists(_paths.SourcesConfigPath))
            {
                File.Copy(_paths.SourcesConfigPath, Path.Combine(_paths.BackupsDirectory, $"sources.manual-{stamp}.json"), true);
                copied++;
            }

            _logger.Info("Backup", $"Создана ручная резервная копия ({copied} файлов) в {_paths.BackupsDirectory}.");
            ShowToast($"Резервная копия создана ({copied} файла) в Data/Backups.", "#10B981");
        }
        catch (Exception ex)
        {
            _dialogs.ShowMessage("Ошибка резервного копирования", ex.Message, _paths.BackupsDirectory, DialogTone.Error);
        }
    }

    // --- Browsers & Search Engines ---

    private void OnCardBrowserSelectionChanged(AppCardViewModel card)
    {
        if (_suppressSelectionPersist) return;
        SelectedBrowsersCount = SelectableBrowsers.Count(b => b.IsBrowserSelected);
        _settings.GetOrCreateProfileState(ActiveProfileKey).SelectedBrowserIds =
            SelectableBrowsers.Where(b => b.IsBrowserSelected).Select(b => b.Id).ToList();
        PersistSettingsSafely();
        RelayCommand.RaiseCanExecuteChanged();
    }

    private void OnCardInstallSelectionChanged(AppCardViewModel card)
    {
        if (_suppressSelectionPersist) return;
        SelectedInstallCount = InstallableApps.Count(a => a.IsInstallSelected);
        _settings.GetOrCreateProfileState(ActiveProfileKey).SelectedInstallAppIds =
            InstallableApps.Where(a => a.IsInstallSelected).Select(a => a.Id).ToList();
        PersistSettingsSafely();
    }

    private void SetAllBrowsersSelected(bool selected)
    {
        _suppressSelectionPersist = true;
        foreach (var b in SelectableBrowsers)
        {
            b.SetBrowserSelectedSilent(selected);
        }
        _suppressSelectionPersist = false;
        SelectedBrowsersCount = SelectableBrowsers.Count(b => b.IsBrowserSelected);
        _settings.GetOrCreateProfileState(ActiveProfileKey).SelectedBrowserIds =
            SelectableBrowsers.Where(b => b.IsBrowserSelected).Select(b => b.Id).ToList();
        PersistSettingsSafely();
        RelayCommand.RaiseCanExecuteChanged();
    }

    private void AddSelectedBrowsersToQueue()
    {
        var chosen = SelectableBrowsers.Where(b => b.IsBrowserSelected).ToList();
        if (chosen.Count == 0)
        {
            ShowToast("Отметьте хотя бы один браузер для добавления в очередь.", "#F59E0B");
            return;
        }

        int added = 0;
        foreach (var b in chosen)
        {
            if (EnqueueCardIfNotQueued(b)) added++;
        }

        NotifyQueueChanged();
        ActiveSection = AppSection.InstallQueue;
        ShowToast(added > 0
            ? $"Добавлено браузеров в очередь: {added}. Проверьте список и подтвердите запуск."
            : "Выбранные браузеры уже находятся в очереди.", "#06B6D4");
    }

    private void OpenSearchEngine(SearchEngineEntry? engine)
    {
        if (engine is null) return;
        string? exe = SelectedSearchBrowser is { IsSystemDefault: false } ? SelectedSearchBrowser.ExecutablePath : null;
        if (_launcher.OpenUrl(engine.Url, exe, out string? error))
        {
            string browserName = SelectedSearchBrowser?.DisplayName ?? "браузере по умолчанию";
            ShowToast($"Открыт {engine.Name} ({browserName})", engine.AccentHex);
        }
        else
        {
            _dialogs.ShowMessage("Не удалось открыть поисковую систему", error ?? "Неизвестная ошибка", engine.Url, DialogTone.Warning);
        }
    }

    // --- Install Center & Queue ---

    private void SelectRecommendedAppsForInstall()
    {
        var recIds = new HashSet<string>(
            ActiveProfileDefinition?.RecommendedAppIds
            ?? _profilesConfig.Profiles.SelectMany(p => p.RecommendedAppIds),
            StringComparer.OrdinalIgnoreCase);
        _suppressSelectionPersist = true;
        foreach (var card in InstallableApps)
        {
            card.SetInstallSelectedSilent(card.IsRecommended || recIds.Contains(card.Id));
        }
        _suppressSelectionPersist = false;
        OnCardInstallSelectionChanged(InstallableApps.FirstOrDefault()!);
        ShowToast($"Отмечены рекомендуемые программы ({SelectedInstallCount}).", ActiveProfileAccentHex);
    }

    private void SelectAvailableAppsForInstall()
    {
        _suppressSelectionPersist = true;
        foreach (var card in InstallableApps)
        {
            card.SetInstallSelectedSilent(card.HasInstaller || card.HasPortable ||
                (card.IsAvailable && card.ProgramType != ProgramType.Portable));
        }
        _suppressSelectionPersist = false;
        SelectedInstallCount = InstallableApps.Count(a => a.IsInstallSelected);
        _settings.GetOrCreateProfileState(ActiveProfileKey).SelectedInstallAppIds =
            InstallableApps.Where(a => a.IsInstallSelected).Select(a => a.Id).ToList();
        PersistSettingsSafely();
        ShowToast($"Отмечены программы с найденными файлами ({SelectedInstallCount}).", "#10B981");
    }

    private void SetAllInstallSelection(bool selected)
    {
        _suppressSelectionPersist = true;
        foreach (var card in InstallableApps)
        {
            card.SetInstallSelectedSilent(selected);
        }
        _suppressSelectionPersist = false;
        SelectedInstallCount = InstallableApps.Count(a => a.IsInstallSelected);
        _settings.GetOrCreateProfileState(ActiveProfileKey).SelectedInstallAppIds =
            InstallableApps.Where(a => a.IsInstallSelected).Select(a => a.Id).ToList();
        PersistSettingsSafely();
    }

    private void AddSingleCardToQueue(AppCardViewModel? card)
    {
        if (card is null) return;
        if (card.IsSystemApp)
        {
            ShowToast($"«{card.Name}» — системное приложение Windows, установка не требуется.", "#64748B");
            return;
        }

        bool added = EnqueueCardIfNotQueued(card);
        NotifyQueueChanged();
        ShowToast(added
            ? $"Добавлено в очередь: {card.Name}"
            : $"«{card.Name}» уже находится в очереди.", "#8B5CF6");
    }

    private void BuildQueueFromSelection()
    {
        int added = 0;

        foreach (var card in InstallableApps.Where(a => a.IsInstallSelected))
        {
            if (EnqueueCardIfNotQueued(card)) added++;
        }

        if (IncludeSelectedBrowsersInInstall)
        {
            foreach (var browser in SelectableBrowsers.Where(b => b.IsBrowserSelected))
            {
                if (EnqueueCardIfNotQueued(browser)) added++;
            }
        }

        if (IncludeVcRuntimesInInstall)
        {
            AppCardViewModel? vcCard = _allCards.FirstOrDefault(c => c.IsRuntime);
            if (vcCard is not null && EnqueueCardIfNotQueued(vcCard))
            {
                added++;
            }
        }

        NotifyQueueChanged();
        if (QueueItems.Count == 0)
        {
            ShowToast("Выберите хотя бы одну программу или браузер для создания очереди.", "#F59E0B");
            return;
        }

        ActiveSection = AppSection.InstallQueue;
        ShowToast(added > 0
            ? $"Очередь сформирована: добавлено {added} (всего {QueueItems.Count}). Для запуска нажмите «Запустить очередь»."
            : $"Все выбранные элементы уже в очереди ({QueueItems.Count}).", "#10B981");
    }

    private bool EnqueueCardIfNotQueued(AppCardViewModel card)
    {
        if (QueueItems.Any(q => string.Equals(q.Model.Entry.Id, card.Id, StringComparison.OrdinalIgnoreCase) &&
                                q.Status is InstallItemStatus.Queued or InstallItemStatus.Running))
        {
            return false;
        }

        var item = new InstallQueueItem
        {
            Entry = card.Entry.Clone(),
            ProfileKey = ActiveProfileKey,
            OverrideExecutableRelativePath = card.IsPackageApp ? card.SelectedPackageExecutable : card.InstallerRelativePath,
            UseSilentMode = PreferSilentInstall && card.SupportsSilentInstall,
            RunAsAdmin = card.RunAsAdmin
        };

        QueueItems.Add(new InstallQueueItemViewModel(item));
        return true;
    }

    private async Task StartQueueWithConfirmationAsync()
    {
        if (IsQueueRunning || QueueItems.Count == 0) return;

        int pending = QueueItems.Count(i => i.Status is not InstallItemStatus.Succeeded and not InstallItemStatus.SucceededRebootRequired);
        if (pending == 0)
        {
            ShowToast("Все элементы очереди уже успешно выполнены.", "#10B981");
            return;
        }

        var preview = new StringBuilder();
        preview.AppendLine($"Профиль: {ActiveProfileDisplayName} ({ActiveProfileShortLabel})");
        preview.AppendLine($"Тихий режим (только с проверенными ключами): {(PreferSilentInstall ? "Да" : "Нет (интерактивно)")}");
        preview.AppendLine($"Докачка отсутствующих с оф. сайтов: {(DownloadMissingBeforeInstall ? "Да (при ошибке сервера — пропуск к следующему)" : "Нет (пропустить отсутствующие)")}");
        preview.AppendLine("Элементы для выполнения:");
        foreach (var q in QueueItems.Where(i => i.Status is not InstallItemStatus.Succeeded and not InstallItemStatus.SucceededRebootRequired).Take(12))
        {
            string mode = (PreferSilentInstall || q.UseSilentMode) && q.SupportsSilent
                ? $"Silent: {q.Model.Entry.SilentArguments}"
                : "Interactive";
            preview.AppendLine($"• {q.Name} [{mode}]");
        }
        if (pending > 12) preview.AppendLine($"... и ещё {pending - 12}");
        preview.AppendLine();
        preview.Append(DownloadMissingBeforeInstall
            ? "Если файла нет на флешке, он будет скачан с проверенного официального сайта (GitHub / winget-pkgs / оф. URL). При недоступности сервера или для пользовательских файлов элемент пропускается и очередь идёт дальше."
            : "Отсутствующие файлы будут безопасно пропущены. Остановка очереди не прерывает уже запущенный установщик.");

        bool confirmed = _dialogs.ShowConfirm(
            "Подтвердите запуск очереди установки",
            $"Запустить последовательное выполнение {pending} элемент(ов)?",
            preview.ToString(),
            "Запустить очередь",
            "Отмена");

        if (!confirmed) return;

        // Reset previously stopped/failed items if user presses Start after retry
        IsQueueRunning = true;
        IsQueueStopRequested = false;
        QueueProgressPercent = 0;
        QueueSucceededCount = 0;
        QueueFailedCount = 0;
        QueueSkippedCount = 0;
        QueueStatusHeadline = $"Выполняется очередь ({QueueItems.Count})...";

        var map = QueueItems.ToDictionary(vm => vm.QueueItemId, vm => vm);
        var models = QueueItems.Select(vm => vm.Model).ToArray();
        var options = new InstallExecutionOptions(
            PreferSilentWhenSupported: PreferSilentInstall,
            SkipMissingInstallers: true,
            DownloadMissingFromOfficialSources: DownloadMissingBeforeInstall,
            AutoExtractPortableZips: true);

        var dispatcher = Application.Current?.Dispatcher;
        var progress = new Progress<InstallQueueProgress>(p =>
        {
            QueueProgressPercent = p.Percent;
            QueueSucceededCount = p.SucceededCount;
            QueueFailedCount = p.FailedCount;
            QueueSkippedCount = p.SkippedCount;
            IsQueueStopRequested = p.StopRequested;

            if (p.IsRunning && p.ActiveItem is not null)
            {
                QueueStatusHeadline = p.StopRequested
                    ? $"Остановка после «{p.ActiveItem.Entry.Name}»..."
                    : $"Выполнение: {p.CurrentIndex} / {p.TotalCount} — {p.ActiveItem.Entry.Name}";
                QueueCurrentOperation = p.ActiveItem.StatusMessage;
            }
            else if (!p.IsRunning)
            {
                QueueStatusHeadline = p.StopRequested
                    ? "Очередь остановлена после текущего установщика"
                    : "Выполнение очереди завершено";
                QueueCurrentOperation = $"Успешно: {p.SucceededCount} · Ошибок: {p.FailedCount} · Пропущено/остановлено: {p.SkippedCount}";
            }
        });

        try
        {
            var final = await _installQueue.ExecuteQueueAsync(
                models,
                options,
                progress,
                updatedModel =>
                {
                    if (map.TryGetValue(updatedModel.QueueItemId, out var vm))
                    {
                        dispatcher?.InvokeAsync(vm.NotifyAll);
                    }
                });

            ReinspectAllCards(reloadIcons: false);
            RefreshHistory();
            ShowToast(
                $"Очередь завершена: успешно {final.SucceededCount}, ошибок {final.FailedCount}, пропущено {final.SkippedCount}.",
                final.FailedCount > 0 ? "#F59E0B" : "#10B981");
        }
        finally
        {
            IsQueueRunning = false;
            IsQueueStopRequested = false;
            NotifyQueueChanged();
        }
    }

    private void RequestStopQueue()
    {
        if (!IsQueueRunning) return;
        _installQueue.RequestStopAfterCurrent();
        IsQueueStopRequested = true;
        QueueStatusHeadline = "Остановка после завершения текущего установщика...";
        ShowToast("Очередь остановится после текущего установщика (активный процесс не прерывается).", "#F59E0B");
    }

    private void RemoveQueueItem(InstallQueueItemViewModel? item)
    {
        if (item is null || IsQueueRunning) return;
        QueueItems.Remove(item);
        NotifyQueueChanged();
    }

    private void MoveQueueItemUp(InstallQueueItemViewModel? item)
    {
        if (item is null || IsQueueRunning) return;
        int idx = QueueItems.IndexOf(item);
        if (idx > 0)
        {
            QueueItems.Move(idx, idx - 1);
        }
    }

    private void MoveQueueItemDown(InstallQueueItemViewModel? item)
    {
        if (item is null || IsQueueRunning) return;
        int idx = QueueItems.IndexOf(item);
        if (idx >= 0 && idx < QueueItems.Count - 1)
        {
            QueueItems.Move(idx, idx + 1);
        }
    }

    private void RetryQueueItem(InstallQueueItemViewModel? item)
    {
        if (item is null || IsQueueRunning) return;
        item.ResetToQueued();
        ShowToast($"«{item.Name}» возвращена в очередь для повтора.", "#06B6D4");
        RelayCommand.RaiseCanExecuteChanged();
    }

    private void RetryAllFailedItems()
    {
        if (IsQueueRunning) return;
        int count = 0;
        foreach (var item in QueueItems.Where(i => i.CanRetry))
        {
            item.ResetToQueued();
            count++;
        }
        if (count > 0) ShowToast($"Сброшено для повтора: {count}. Нажмите «Запустить очередь».", "#06B6D4");
        RelayCommand.RaiseCanExecuteChanged();
    }

    private void ClearCompletedQueueItems()
    {
        if (IsQueueRunning) return;
        for (int i = QueueItems.Count - 1; i >= 0; i--)
        {
            if (QueueItems[i].Status != InstallItemStatus.Queued)
            {
                QueueItems.RemoveAt(i);
            }
        }
        NotifyQueueChanged();
    }

    private void ClearAllQueueItems()
    {
        if (IsQueueRunning) return;
        QueueItems.Clear();
        QueueProgressPercent = 0;
        QueueSucceededCount = 0;
        QueueFailedCount = 0;
        QueueSkippedCount = 0;
        QueueStatusHeadline = "Очередь очищена";
        QueueCurrentOperation = "Добавьте программы из Центра установки или раздела Браузеры.";
        NotifyQueueChanged();
    }

    private void NotifyQueueChanged()
    {
        OnPropertyChanged(nameof(QueueCount));
        OnPropertyChanged(nameof(HasQueueItems));
        OnPropertyChanged(nameof(IsQueueEmpty));
        RelayCommand.RaiseCanExecuteChanged();
    }

    // --- History ---

    private void RefreshHistory()
    {
        HistoryRecords.Clear();
        foreach (var rec in _installQueue.LoadHistory())
        {
            HistoryRecords.Add(rec);
        }
        ApplyHistoryFilter();
    }

    private void ApplyHistoryFilter()
    {
        IEnumerable<InstallHistoryRecord> query = HistoryRecords;
        if (!string.IsNullOrWhiteSpace(HistoryFilterText))
        {
            string term = HistoryFilterText.Trim();
            query = query.Where(r =>
                r.AppName.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
                r.Status.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                r.Profile.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                r.Message.Contains(term, StringComparison.CurrentCultureIgnoreCase));
        }

        FilteredHistoryRecords.Clear();
        foreach (var r in query) FilteredHistoryRecords.Add(r);
        OnPropertyChanged(nameof(IsHistoryEmpty));
    }

    private void ClearHistory()
    {
        if (!_dialogs.ShowConfirm(
            "Очистить историю установок?",
            "Удалить все записи из install-history.json?",
            "Ежедневные текстовые логи в Data/Logs останутся нетронутыми.",
            "Очистить",
            "Отмена",
            isDanger: true))
        {
            return;
        }

        if (_installQueue.ClearHistory(out string? err))
        {
            RefreshHistory();
            ShowToast("История установок очищена.", "#F59E0B");
        }
        else
        {
            _dialogs.ShowMessage("Ошибка", $"Не удалось очистить историю: {err}", null, DialogTone.Error);
        }
    }

    // --- Sources & Manual Download ---

    private void AddSource()
    {
        SourceEntry? created = _dialogs.ShowSourceEditor(null);
        if (created is null) return;

        var usedIds = new HashSet<string>(Sources.Select(s => s.Id), StringComparer.OrdinalIgnoreCase);
        created.Id = IdGenerator.EnsureUnique(created.Id, created.Name, usedIds);
        var vm = new SourceItemViewModel(created, _settings.AllowAlternativeSources);
        Sources.Add(vm);

        if (SaveSourcesConfig(out string? err))
        {
            SyncSourcesLinkedCards();
            ApplySourcesFilter();
            ShowToast($"Источник «{created.Name}» добавлен.", "#10B981");
        }
        else
        {
            Sources.Remove(vm);
            _dialogs.ShowMessage("Ошибка сохранения", $"Не удалось сохранить sources.json: {err}", null, DialogTone.Error);
        }
    }

    private void EditSource(SourceItemViewModel? item)
    {
        if (item is null) return;
        SourceEntry snapshot = item.Entry.Clone();
        SourceEntry? updated = _dialogs.ShowSourceEditor(snapshot);
        if (updated is null) return;

        item.ApplyUpdatedEntry(updated);
        if (SaveSourcesConfig(out string? err))
        {
            SyncSourcesLinkedCards();
            ApplySourcesFilter();
            ShowToast($"Источник «{updated.Name}» обновлён.", "#10B981");
        }
        else
        {
            item.ApplyUpdatedEntry(snapshot);
            _dialogs.ShowMessage("Ошибка сохранения", $"Не удалось сохранить sources.json: {err}", null, DialogTone.Error);
        }
    }

    private void DeleteSource(SourceItemViewModel? item)
    {
        if (item is null) return;
        if (!_dialogs.ShowConfirm(
            "Удалить источник?",
            $"Удалить запись «{item.Name}» из sources.json?",
            "Локальные файлы на USB и карточка в apps.json не будут удалены.",
            "Удалить",
            "Отмена",
            isDanger: true))
        {
            return;
        }

        int idx = Sources.IndexOf(item);
        Sources.Remove(item);
        if (SaveSourcesConfig(out string? err))
        {
            ApplySourcesFilter();
            ShowToast($"Источник «{item.Name}» удалён.", "#F59E0B");
        }
        else
        {
            Sources.Insert(idx, item);
            _dialogs.ShowMessage("Ошибка сохранения", $"Не удалось сохранить sources.json: {err}", null, DialogTone.Error);
        }
    }

    private void OpenSourceWebsite(SourceItemViewModel? item)
    {
        if (item is null || !item.HasOfficialWebsite) return;
        if (_launcher.OpenUrl(item.OfficialWebsite, null, out string? err))
        {
            ShowToast($"Открыт официальный сайт: {item.Name}", "#3B82F6");
        }
        else
        {
            _dialogs.ShowMessage("Ошибка", err ?? "Не удалось открыть ссылку.", item.OfficialWebsite, DialogTone.Warning);
        }
    }

    private void OpenAlternativeSource(SourceItemViewModel? item)
    {
        if (item is null || !item.HasAlternativeSource) return;
        if (!_settings.AllowAlternativeSources)
        {
            _dialogs.ShowMessage(
                "Альтернативные источники отключены",
                "Для открытия SoftPortal включите переключатель «Разрешить альтернативные источники (SoftPortal)» вверху раздела или в Настройках.",
                item.AlternativeSource,
                DialogTone.Info);
            return;
        }

        if (_dialogs.ShowConfirm(
            $"Открыть альтернативный источник ({item.AlternativeSourceName})?",
            $"Вы переходите на стороннюю страницу для «{item.Name}».",
            $"URL: {item.AlternativeSource}\nРекомендуется всегда проверять цифровую подпись и SHA-256 после ручной загрузки.",
            "Открыть в браузере",
            "Отмена"))
        {
            _launcher.OpenUrl(item.AlternativeSource, null, out _);
        }
    }

    private async Task DownloadFromSourceAsync(SourceItemViewModel? item)
    {
        if (item is null) return;
        if (!item.HasDirectDownloadUrl)
        {
            _dialogs.ShowMessage(
                "Прямая ссылка не указана",
                $"Для «{item.Name}» в sources.json не указана прямая ссылка загрузки (фиктивные URL запрещены).",
                "Откройте официальный сайт разработчика кнопкой «Сайт», скачайте установщик вручную в папку Installer/ на USB, или укажите проверенную прямую ссылку через «Редактировать».",
                DialogTone.Info);
            return;
        }

        item.IsBusy = true;
        item.StatusMessage = "Проверка источника и размера файла (HTTP HEAD)...";
        using var probeCts = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        RemoteFileProbeResult probe = await _downloader.ProbeAsync(item.DirectDownloadUrl, probeCts.Token);
        if (!probe.Success)
        {
            item.IsBusy = false;
            item.StatusMessage = probe.ErrorMessage ?? "Не удалось проверить ссылку.";
            _dialogs.ShowMessage("Проверка источника не удалась", item.StatusMessage, item.DirectDownloadUrl, DialogTone.Warning);
            return;
        }

        AppCardViewModel? linked = _allCards.FirstOrDefault(c =>
            string.Equals(c.Entry.EffectiveSourceId, item.Id, StringComparison.OrdinalIgnoreCase));

        string targetFolder = linked?.ResolvedProgramFolder is not null
            ? Path.Combine(linked.ResolvedProgramFolder, linked.ProgramType == ProgramType.Portable ? "Portable" : "Installer")
            : Path.Combine(_paths.ProgramsDirectory, UsbHierarchyCatalog.ResolveCategoryFolder(linked?.Entry.Category),
                UsbHierarchyCatalog.SanitizeFolderSegment(item.Name), "Installer");

        string destPath = Path.Combine(targetFolder, probe.SuggestedFileName);
        string sizeDisplay = probe.ContentLengthBytes.HasValue
            ? ByteSizeFormatter.Format(probe.ContentLengthBytes.Value)
            : "неизвестен (сервер не передал Content-Length)";

        bool confirmed = _dialogs.ShowConfirm(
            "Подтверждение загрузки на USB",
            $"Скачать файл для «{item.Name}»?",
            $"Хост: {probe.Host}\nURL: {probe.Url}\nФайл: {probe.SuggestedFileName}\nРазмер: {sizeDisplay}\nИздатель: {item.Publisher}\nСохранить в: {destPath}\n\nПосле загрузки файл НЕ запускается автоматически и проверяется по SHA-256 / подписи Windows.",
            "Скачать",
            "Отмена");

        if (!confirmed)
        {
            item.IsBusy = false;
            item.StatusMessage = "Загрузка отменена до начала.";
            return;
        }

        using var sourceDownload = new CancellationTokenSource();
        _downloadCts = sourceDownload;
        CancellationToken cancellationToken = sourceDownload.Token;
        RelayCommand.RaiseCanExecuteChanged();

        var prog = new Progress<DownloadProgressInfo>(p =>
        {
            item.DownloadPercent = p.Percent ?? 0;
            item.StatusMessage = p.TotalBytes.HasValue
                ? $"Загрузка: {ByteSizeFormatter.Format(p.BytesReceived)} / {ByteSizeFormatter.Format(p.TotalBytes.Value)} ({p.Percent:0.#}%)"
                : $"Загрузка: {ByteSizeFormatter.Format(p.BytesReceived)}...";
        });

        try
        {
            using var staging = new ZipInstallStaging(targetFolder, probe.SuggestedFileName);
            DownloadResult dl = await _downloader.DownloadFileAsync(probe.Url, staging.DownloadPath, prog, cancellationToken);
            if (!dl.Success || string.IsNullOrEmpty(dl.SavedFilePath))
            {
                item.StatusMessage = dl.ErrorMessage ?? "Ошибка загрузки.";
                ShowToast(item.StatusMessage, dl.Cancelled ? "#F59E0B" : "#EF4444");
                return;
            }

            item.StatusMessage = "Проверка SHA-256 и цифровой подписи Windows...";
            FileVerificationResult verify = await _verification.VerifyFileAsync(
                dl.SavedFilePath,
                item.HasExpectedSha256 ? item.Sha256 : linked?.Entry.Sha256,
                item.Publisher,
                cancellationToken);

            bool isArchive = FileVerificationService.IsArchiveContainer(dl.SavedFilePath);
            bool badHash = isArchive ? ZipInstallStaging.ArchiveHashRejected(verify)
                : verify.ExpectedHashMalformed || verify.HashMatches == false;
            FileSecurityAssessment? assessment = isArchive
                ? null
                : SecurityGatePolicy.Evaluate(verify, requirePublisherMatch: !string.IsNullOrWhiteSpace(item.Publisher));

            if (badHash || assessment?.IsHardBlocked == true)
            {
                try { if (File.Exists(dl.SavedFilePath)) File.Delete(dl.SavedFilePath); } catch { /* ignore */ }
                string blockReason = badHash
                    ? (verify.ExpectedHashMalformed
                        ? "Некорректный формат эталонного SHA-256 в конфигурации — загруженный файл удалён."
                        : "Контрольная сумма SHA-256 НЕ совпадает — повреждённый/подменённый файл немедленно удалён.")
                    : $"{assessment!.UserReason} Загруженный файл удалён.";

                item.StatusMessage = $"Заблокировано · {blockReason}";
                _logger.Error("Download", $"«{item.Name}»: {blockReason} | {verify.Summary}");
                ReinspectAllCards(reloadIcons: false);
                SyncSourcesLinkedCards();

                _dialogs.ShowMessage(
                    $"Загрузка «{item.Name}» заблокирована",
                    blockReason,
                    assessment?.Detail ?? $"Ожидаемый SHA-256: {verify.ExpectedSha256}\nФактический SHA-256: {verify.ActualSha256}\nФайл удалён и НЕ запускался.",
                    DialogTone.Error);
                return;
            }

            if (Path.GetExtension(dl.SavedFilePath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                ZipExtractResult extracted = await Task.Run(() => staging.Extract(_downloader), cancellationToken);
                if (!extracted.Success)
                    throw new IOException($"Повреждённый или небезопасный ZIP-архив: {extracted.ErrorMessage}");

                string? expectedName = Path.GetFileName(linked?.Entry.EffectiveExecutablePath);
                string? primaryPath = extracted.DiscoveredExecutables.FirstOrDefault(path =>
                    string.Equals(Path.GetFileName(path), expectedName, StringComparison.OrdinalIgnoreCase))
                    ?? extracted.DiscoveredExecutables.FirstOrDefault();
                var (_, rejected) = await staging.VerifyPayloadAsync(_verification, primaryPath, item.Publisher, cancellationToken);
                if (rejected is not null)
                {
                    item.StatusMessage = $"Заблокировано · {Path.GetFileName(rejected.Verification.FilePath)}: {rejected.UserReason}";
                    _logger.Error("Download", $"«{item.Name}»: {item.StatusMessage}");
                    _dialogs.ShowMessage("Архив заблокирован", item.StatusMessage, rejected.Detail, DialogTone.Error);
                    return;
                }
            }

            // Sources downloads the file only, even when ZIP inspection needed temporary extraction.
            await Task.Run(() => staging.Commit(overwriteExisting: true, cancellationToken, includePayload: false), cancellationToken);

            item.StatusMessage = verify.SignatureStatus == SignatureStatus.Unsigned && !isArchive
                ? $"Загружено (без подписи) · {verify.Summary}"
                : $"Загружено · {verify.Summary}";
            ReinspectAllCards(reloadIcons: false);
            SyncSourcesLinkedCards();

            string extraNote = verify.SignatureStatus == SignatureStatus.Unsigned && !isArchive
                ? "\nФайл не имеет цифровой подписи — перед его запуском будет запрошено отдельное подтверждение."
                : string.Empty;
            _dialogs.ShowMessage(
                $"Файл для «{item.Name}» загружен",
                verify.Summary,
                $"Путь: {staging.CommittedArchivePath}\nSHA-256: {verify.ActualSha256}{extraNote}\nФайл НЕ запускался автоматически.",
                verify.SignatureStatus == SignatureStatus.Unsigned && !isArchive
                    ? DialogTone.Warning
                    : DialogTone.Success);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            item.StatusMessage = "Загрузка отменена пользователем.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            item.StatusMessage = $"Не удалось сохранить «{item.Name}»: {ex.Message}";
            _logger.Error("Download", item.StatusMessage);
            _dialogs.ShowMessage("Ошибка сохранения", item.StatusMessage, destPath, DialogTone.Error);
        }
        finally
        {
            if (ReferenceEquals(_downloadCts, sourceDownload)) _downloadCts = null;
            item.IsBusy = false;
            RelayCommand.RaiseCanExecuteChanged();
        }
    }

    private async Task VerifySourceLocalFileAsync(SourceItemViewModel? item)
    {
        if (item is null) return;
        AppCardViewModel? linked = _allCards.FirstOrDefault(c =>
            string.Equals(c.Entry.EffectiveSourceId, item.Id, StringComparison.OrdinalIgnoreCase));

        if (linked is null)
        {
            _dialogs.ShowMessage("Нет связанной карточки", $"Источник «{item.Name}» не привязан к записи в apps.json.", null, DialogTone.Info);
            return;
        }

        await VerifyAppCardAsync(linked);
        if (!string.IsNullOrWhiteSpace(linked.VerificationSummary))
        {
            item.StatusMessage = linked.VerificationSummary;
        }
    }

    // --- Visual C++ Runtimes ---

    private int _vcInspectionGeneration;

    private async void RefreshVcRuntimes()
    {
        int generation = ++_vcInspectionGeneration;
        VcRuntimeStatus = null;
        try
        {
            RuntimePackageStatus status = await Task.Run(_vcRuntimes.InspectPackage);
            if (generation == _vcInspectionGeneration)
                VcRuntimeStatus = status;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("VcRuntimes", $"Проверка комплекта не завершена: {ex.Message}");
            if (generation == _vcInspectionGeneration && ActiveSection == AppSection.VcRuntimes)
                ShowToast($"Проверка комплекта не завершена: {ex.Message}", "#EF4444");
        }
    }

    private async Task RunVcRuntimesWithConfirmationAsync()
    {
        // The service stages and verifies every file again before it starts a process.
        if (VcRuntimeStatus is not { IsReady: true } status) return;

        VcIsRunning = true;
        VcLastResultSummary = string.Empty;
        VcOutputLog = $"[{DateTime.Now:HH:mm:ss}] Запуск {VcRuntimesService.ScriptFileName} из {status.FolderPath}...\n";

        var dispatcher = Application.Current?.Dispatcher;
        try
        {
            RuntimeRunResult result = await _vcRuntimes.RunInstallAllAsync(
                runAsAdmin: VcRunAsAdmin,
                activeProfileKey: ActiveProfileKey,
                onOutputLine: line =>
                {
                    dispatcher?.InvokeAsync(() => VcOutputLog += line + Environment.NewLine);
                });

            VcLastResultSummary = result.Summary;
            VcLastSavedLogPath = result.SavedOutputLogPath;
            if (result.VerificationBlocked)
                RefreshVcRuntimes();
            VcOutputLog += $"\n[{DateTime.Now:HH:mm:ss}] {result.Summary}\n";
            RefreshHistory();

            ShowToast(
                result.Summary,
                result.Succeeded ? "#10B981" : (result.CancelledByUser ? "#F59E0B" : "#EF4444"));
        }
        finally
        {
            VcIsRunning = false;
        }
    }

    private void OpenVcLastLog()
    {
        if (!string.IsNullOrEmpty(VcLastSavedLogPath))
        {
            _launcher.OpenTextFile(VcLastSavedLogPath, out _);
        }
    }

    // --- Tweaker ---

    private void BuildTweakerItems()
    {
        _tweakerPrivacyItems.Clear();
        _tweakerSystemItems.Clear();
        _tweakerContextItems.Clear();
        _tweakerAppearanceItems.Clear();
        _tweakerDangerousItems.Clear();

        foreach (TweakerDefinition def in TweakerCatalog.Tweaks)
        {
            var vm = new TweakerItemViewModel(def, ApplyTweakerItemAsync, RestoreTweakerItemAsync);
            switch (TweakerCatalog.DisplaySection(def))
            {
                case "privacy": _tweakerPrivacyItems.Add(vm); break;
                case "system": _tweakerSystemItems.Add(vm); break;
                case "context": _tweakerContextItems.Add(vm); break;
                case "appearance": _tweakerAppearanceItems.Add(vm); break;
                case "dangerous": _tweakerDangerousItems.Add(vm); break;
                default: _tweakerSystemItems.Add(vm); break;
            }
        }
    }

    private IEnumerable<TweakerItemViewModel> AllTweakerItems()
        => _tweakerPrivacyItems
            .Concat(_tweakerSystemItems)
            .Concat(_tweakerContextItems)
            .Concat(_tweakerAppearanceItems)
            .Concat(_tweakerDangerousItems);

    private void UpdateTweakerBackupInfo()
    {
        try
        {
            int count = _tweakerService.BackupCount;
            int adv = _tweakerService.AdvancedStateCount;
            TweakerBackupCountText = (count == 0 && adv == 0)
                ? "Резервная копия: нет сохранённых записей"
                : $"Резервная копия: {count} значений и служб, {adv} состояний питания";
            if (_tweakerService.HasLegacyBackup)
                TweakerBackupCountText += ". Старый непривязанный бэкап сохранён отдельно.";
        }
        catch
        {
            TweakerBackupCountText = "Резервная копия: не удалось прочитать";
        }
    }

    private string ResolveTweakerScriptPath()
    {
        string alternate = Path.Combine(_paths.ScriptsDirectory, BundledTweakerScript.AlternateName);
        return File.Exists(alternate) ? alternate : Path.Combine(_paths.ScriptsDirectory, TweakerScriptFileName);
    }

    private void RefreshTweaker()
    {
        string path = ResolveTweakerScriptPath();
        TweakerScriptPath = path;
        TweakerScriptRelativePath = _paths.ToPortablePath(path).Path;
        TweakerScriptExists = File.Exists(path);

        if (!TweakerScriptExists)
        {
            TweakerScriptSizeText = "—";
            TweakerScriptPreview = "Скрипт Win10Tweaker.cmd не найден." + Environment.NewLine + Environment.NewLine +
                "Ожидаемый путь: " + TweakerScriptRelativePath + Environment.NewLine + Environment.NewLine +
                "Кнопка запуска использует только встроенный шаблон. Развёрнутая копия в Scripts/ предназначена для просмотра или отдельного запуска.";
        }
        else
        {
            try
            {
                var fileInfo = new FileInfo(path);
                TweakerScriptSizeText = ByteSizeFormatter.Format(fileInfo.Length);
                string content = File.ReadAllText(path, Encoding.UTF8);
                const int maxPreviewChars = 60_000;
                TweakerScriptPreview = content.Length > maxPreviewChars
                    ? content[..maxPreviewChars] + Environment.NewLine + "... (предпросмотр обрезан)"
                    : content;
            }
            catch (Exception ex)
            {
                TweakerScriptSizeText = "—";
                TweakerScriptPreview = "Не удалось прочитать скрипт: " + ex.Message;
            }
        }

#pragma warning disable CS4014
        RefreshTweakerStatesAsync(); // fire-and-forget: UI will update when probing completes
#pragma warning restore CS4014
    }

    private async Task RefreshTweakerStatesAsync()
    {
        List<(TweakerItemViewModel item, TweakerState state)> results = new();
        try
        {
            var snapshot = AllTweakerItems().ToList();
            results = await Task.Run(() =>
            {
                try { _tweakerService.LoadStore(); } catch { }
                var list = new List<(TweakerItemViewModel item, TweakerState state)>(snapshot.Count);
                foreach (TweakerItemViewModel item in snapshot)
                {
                    TweakerState state = _tweakerService.GetState(item.Definition);
                    list.Add((item, state));
                }
                return list;
            });
        }
        catch (Exception ex)
        {
            _logger.Warn("Tweaker", $"Не удалось обновить состояния твиков: {ex.Message}");
            return;
        }

        void ApplyUi()
        {
            int applied = 0;
            int available = 0;
            int total = 0;
            foreach (var (item, state) in results)
            {
                total++;
                item.UpdateState(state);
                if (state.IsAvailable) available++;
                if (state.IsApplied == true) applied++;
            }

            TweakerStatusBadgeText = $"{applied} активных";
            TweakerStatusAccentHex = applied > 0 ? "#10B981" : "#64748B";
            TweakerStatusSummary =
                $"Нативные твики: {applied} из {total} активны (доступно для проверки: {available}). " +
                "Изменения применяются только по явному действию. Для отката используется резервная копия в Data/Tweaker/backup.json.";
            UpdateTweakerBackupInfo();
        }

        if (System.Windows.Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
        {
            _ = dispatcher.BeginInvoke(ApplyUi);
        }
        else
        {
            ApplyUi();
        }
    }

    private async Task ApplyTweakerItemAsync(TweakerItemViewModel item)
    {
        if (IsTweakerBusy) return;

        IsTweakerBusy = true;
        item.IsBusy = true;
        try
        {
            TweakerApplyResult result = await Task.Run(() => _tweakerService.Apply(item.Definition));
            string msg = FormatTweakerResult(item.Definition, result);
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            TweakerOperationSummary = msg;
            _logger.Info("Tweaker", msg);
            ShowToast(msg, result.Status switch
            {
                TweakerApplyResultStatus.Applied or TweakerApplyResultStatus.AlreadyApplied => "#10B981",
                TweakerApplyResultStatus.Error => "#EF4444",
                _ => "#F59E0B"
            });
        }
        catch (Exception ex)
        {
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] Ошибка применения {item.Name}: {ex.Message}";
            TweakerOperationSummary = TweakerLastResultSummary;
            _logger.Error("Tweaker", $"Ошибка применения {item.Id}: {ex.Message}", ex);
            ShowToast("Ошибка применения твика.", "#EF4444");
        }
        finally
        {
            item.IsBusy = false;
            await RefreshTweakerStatesAsync();
            IsTweakerBusy = false;
        }
    }

    private async Task RestoreTweakerItemAsync(TweakerItemViewModel item)
    {
        if (IsTweakerBusy) return;

        IsTweakerBusy = true;
        item.IsBusy = true;
        try
        {
            TweakerApplyResult result = await Task.Run(() => _tweakerService.Restore(item.Definition));
            string msg = FormatTweakerResult(item.Definition, result);
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            TweakerOperationSummary = msg;
            _logger.Info("Tweaker", msg);
            ShowToast(msg, result.Status switch
            {
                TweakerApplyResultStatus.Restored => "#10B981",
                TweakerApplyResultStatus.Error => "#EF4444",
                _ => "#F59E0B"
            });
        }
        catch (Exception ex)
        {
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] Ошибка отката {item.Name}: {ex.Message}";
            TweakerOperationSummary = TweakerLastResultSummary;
            _logger.Error("Tweaker", $"Ошибка отката {item.Id}: {ex.Message}", ex);
            ShowToast("Ошибка отката твика.", "#EF4444");
        }
        finally
        {
            item.IsBusy = false;
            await RefreshTweakerStatesAsync();
            IsTweakerBusy = false;
        }
    }

    private static string FormatTweakerResult(TweakerDefinition def, TweakerApplyResult result)
    {
        string action = result.Status switch
        {
            TweakerApplyResultStatus.Applied => "Применено",
            TweakerApplyResultStatus.Restored => "Восстановлено",
            TweakerApplyResultStatus.AlreadyApplied => "Уже применено",
            TweakerApplyResultStatus.AlreadyRestored => "Уже восстановлено",
            TweakerApplyResultStatus.NothingToRestore => "Нечего откатывать",
            TweakerApplyResultStatus.Unavailable => "Недоступно",
            _ => "Ошибка"
        };
        string restart = result.RequiresRestart ? " (требуется перезагрузка/выход из системы)" : string.Empty;
        return $"{action}: {def.Name}. {result.Message}{restart}";
    }

    private bool ConfirmTweakerAction(TweakerDefinition def, bool apply)
    {
        string action = apply ? "Применить" : "Восстановить";
        string title = apply ? "Применить твик?" : "Восстановить твик?";
        string subtitle = $"{action}: {def.Name}";

        var sb = new StringBuilder();
        sb.AppendLine(def.Hint);
        sb.AppendLine();
        sb.AppendLine($"Категория: {def.CategoryId}");
        sb.AppendLine($"Профиль: {(def.Scope == TweakerProfileScope.Common ? "Общий" : "Продвинутый")}");
        sb.AppendLine($"Опасность: {(def.DangerLevel == TweakerDangerLevel.Dangerous ? "ОПАСНО / влияет на защиту" : "Обычный")}");
        if (def.RequiresRestart) sb.AppendLine("Требуется перезагрузка / выход из системы.");
        sb.AppendLine();
        if (apply)
        {
            sb.AppendLine("Будет сделана резервная копия исходного значения (если ещё не сохранена).");
            if (def.DangerLevel == TweakerDangerLevel.Dangerous)
            {
                sb.AppendLine();
                sb.AppendLine("ВНИМАНИЕ: это изменение может снизить безопасность системы или стабильность. Применяйте только осознанно и при необходимости.");
            }
        }
        else
        {
            sb.AppendLine("Будет выполнена попытка восстановить исходное значение из резервной копии.");
        }

        return _dialogs.ShowConfirm(
            title,
            subtitle,
            sb.ToString().TrimEnd(),
            action,
            "Отмена");
    }

    private async Task ApplyRecommendedTweaksAsync()
    {
        if (IsTweakerBusy) return;

        IsTweakerBusy = true;
        try
        {
            var (applied, already, failed, skipped) = await Task.Run(() => _tweakerService.ApplyRecommendedProfile());
            await RefreshTweakerStatesAsync();
            string msg = $"Рекомендуемый профиль: применено {applied}, уже было {already}, ошибок {failed}, пропущено {skipped}.";
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            TweakerOperationSummary = msg;
            _logger.Info("Tweaker", msg);
            ShowToast(msg, failed > 0 ? "#F59E0B" : "#10B981");
        }
        catch (Exception ex)
        {
            _logger.Error("Tweaker", $"Ошибка применения рекомендуемого профиля: {ex.Message}", ex);
            _dialogs.ShowMessage("Ошибка", "Не удалось применить рекомендуемый профиль.", ex.Message, DialogTone.Error);
        }
        finally
        {
            IsTweakerBusy = false;
        }
    }

    private async Task ApplyAllSafeTweaksAsync()
    {
        if (IsTweakerBusy) return;

        IsTweakerBusy = true;
        try
        {
            var (applied, already, failed, skipped) = await Task.Run(() => _tweakerService.ApplyAllSafe());
            await RefreshTweakerStatesAsync();
            string msg = $"Безопасные твики: применено {applied}, уже было {already}, ошибок {failed}, пропущено {skipped}.";
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            TweakerOperationSummary = msg;
            _logger.Info("Tweaker", msg);
            ShowToast(msg, failed > 0 ? "#F59E0B" : "#10B981");
        }
        catch (Exception ex)
        {
            _logger.Error("Tweaker", $"Ошибка массового применения твиков: {ex.Message}", ex);
            _dialogs.ShowMessage("Ошибка", "Не удалось применить безопасные твики.", ex.Message, DialogTone.Error);
        }
        finally
        {
            IsTweakerBusy = false;
        }
    }

    private async Task RestoreAllTweaksAsync()
    {
        if (IsTweakerBusy) return;

        IsTweakerBusy = true;
        try
        {
            var (restored, failed) = await Task.Run(() => _tweakerService.RestoreAll());
            await RefreshTweakerStatesAsync();
            string msg = (restored, failed) switch
            {
                (0, 0) when _tweakerService.HasLegacyBackup => "Нечего откатывать: старый снимок не привязан к ПК и пользователю.",
                (0, 0) => "Нечего откатывать: нет снимков для этого ПК и пользователя.",
                _ => $"Откат: восстановлено твиков {restored}, ошибок {failed}."
            };
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            TweakerOperationSummary = msg;
            _logger.Info("Tweaker", msg);
            ShowToast(msg, failed > 0 ? "#F59E0B" : "#10B981");
        }
        catch (Exception ex)
        {
            _logger.Error("Tweaker", $"Ошибка отката твиков: {ex.Message}", ex);
            _dialogs.ShowMessage("Ошибка", "Не удалось выполнить откат.", ex.Message, DialogTone.Error);
        }
        finally
        {
            IsTweakerBusy = false;
        }
    }

    private async Task RunTweakerDiagnosticsAsync(bool deep)
    {
        if (IsTweakerBusy) return;

        // Deep diagnostics run directly (user requested no confirmations).

        IsTweakerBusy = true;
        TweakerDiagnosticsOutput = deep
            ? "Выполняется диагностика (включая DISM/SFC)... это может занять много времени."
            : "Выполняется диагностика...";

        try
        {
            List<Services.Tweaker.TweakerService.DiagnosticLine> lines = await Task.Run(() => _tweakerService.RunDiagnostics(deep));
            var sb = new StringBuilder();
            foreach (var line in lines)
            {
                sb.AppendLine(line.Text);
            }
            TweakerDiagnosticsOutput = sb.ToString().TrimEnd();
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] Диагностика завершена ({(deep ? "глубокая" : "быстрая")}).";
            _logger.Info("Tweaker", $"Diagnostics completed (deep={deep}).");
        }
        catch (Exception ex)
        {
            TweakerDiagnosticsOutput = "Ошибка диагностики: " + ex.Message;
            _logger.Error("Tweaker", $"Diagnostics error: {ex.Message}", ex);
        }
        finally
        {
            IsTweakerBusy = false;
        }
    }

    private async Task RunTweakerNetworkCheckAsync()
    {
        if (IsTweakerBusy) return;
        IsTweakerBusy = true;
        TweakerDiagnosticsOutput = "Выполняется сетевая диагностика...";
        try
        {
            List<Services.Tweaker.TweakerService.DiagnosticLine> lines = await Task.Run(() => _tweakerService.RunNetworkCheck());
            var sb = new StringBuilder();
            foreach (var line in lines) sb.AppendLine(line.Text);
            TweakerDiagnosticsOutput = sb.ToString().TrimEnd();
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] Сетевая диагностика завершена.";
        }
        catch (Exception ex)
        {
            TweakerDiagnosticsOutput = "Ошибка сетевой диагностики: " + ex.Message;
            _logger.Error("Tweaker", $"Network check error: {ex.Message}", ex);
        }
        finally
        {
            IsTweakerBusy = false;
        }
    }

    private async Task CreateTweakerRestorePointAsync()
    {
        if (IsTweakerBusy) return;

        IsTweakerBusy = true;
        try
        {
            var (ok, message) = await Task.Run(() => _tweakerService.CreateRestorePoint("Luma-ToolKit Tweaker restore point"));
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] Точка восстановления: {(ok ? "успешно" : "ошибка")} — {message}";
            _logger.Info("Tweaker", $"Restore point: ok={ok} msg={message}");
            if (ok) ShowToast("Точка восстановления создана.", "#10B981");
            else _dialogs.ShowMessage("Точка восстановления", "Не удалось создать точку восстановления.", message, DialogTone.Warning);
        }
        catch (Exception ex)
        {
            _logger.Error("Tweaker", $"Restore point error: {ex.Message}", ex);
            _dialogs.ShowMessage("Точка восстановления", "Ошибка при создании точки восстановления.", ex.Message, DialogTone.Error);
        }
        finally
        {
            IsTweakerBusy = false;
        }
    }

    private async Task EnableFirewallAsync()
    {
        if (IsTweakerBusy) return;

        IsTweakerBusy = true;
        try
        {
            var (ok, message) = await Task.Run(() => _tweakerService.EnableFirewallAllProfiles());
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] Брандмауэр: {(ok ? "включён" : "ошибка")} — {message}";
            _logger.Info("Tweaker", $"Firewall enable: ok={ok} msg={message}");
            if (ok) ShowToast("Брандмауэр включён.", "#10B981");
            else _dialogs.ShowMessage("Брандмауэр", "Не удалось включить брандмауэр.", message, DialogTone.Warning);
            await RefreshTweakerStatesAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("Tweaker", $"Firewall enable error: {ex.Message}", ex);
            _dialogs.ShowMessage("Брандмауэр", "Ошибка при включении брандмауэра.", ex.Message, DialogTone.Error);
        }
        finally
        {
            IsTweakerBusy = false;
        }
    }

    private void OpenTweakerQuickSetting(object? parameter)
    {
        string? target = parameter as string;
        if (string.IsNullOrWhiteSpace(target)) return;
        var (ok, message) = _tweakerService.OpenQuickSetting(target);
        if (ok)
        {
            _logger.Info("Tweaker", $"Opened quick setting: {target}");
        }
        else
        {
            _logger.Warn("Tweaker", $"Failed to open quick setting {target}: {message}");
            ShowToast("Не удалось открыть настройку.", "#F59E0B");
        }
    }

    private void RevealTweakerDangerZone()
    {
        IsTweakerDangerZoneVisible = !IsTweakerDangerZoneVisible;
    }
    private bool _bundledTweakerRunning;

    private async void RunTweaker()
    {
        if (_bundledTweakerRunning)
        {
            ShowToast("Резервный твикер уже запущен.", "#F59E0B");
            return;
        }

        _bundledTweakerRunning = true;
        try
        {
            int code = await BundledTweakerScript.RunAsync(() =>
            {
                TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] Запущен встроенный Win10Tweaker.";
                _logger.Info("Tweaker", "Запущен встроенный Win10Tweaker; файлы из Scripts/ не исполняются.");
                ShowToast("Встроенный Win10Tweaker запущен.", "#10B981");
            });

            if (code != 0)
            {
                TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] Win10Tweaker завершился с кодом {code}.";
                _logger.Warn("Tweaker", TweakerLastResultSummary);
            }
        }
        catch (Exception ex)
        {
            TweakerLastResultSummary = $"[{DateTime.Now:HH:mm:ss}] Ошибка запуска: {ex.Message}";
            _logger.Error("Tweaker", $"Не удалось запустить встроенный Win10Tweaker: {ex.Message}", ex);
            _dialogs.ShowMessage("Не удалось запустить твикер", "Встроенный скрипт не был успешно запущен.",
                ex.Message, DialogTone.Error);
        }
        finally
        {
            _bundledTweakerRunning = false;
        }
    }

    private void OpenTweakerScript()
    {
        string path = ResolveTweakerScriptPath();
        if (!File.Exists(path))
        {
            ShowToast("Скрипт Win10Tweaker.cmd не найден.", "#F59E0B");
            return;
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "notepad.exe",
                Arguments = "\"" + path + "\"",
                UseShellExecute = true
            };
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            _logger.Warn("Tweaker", $"Не удалось открыть скрипт в редакторе: {ex.Message}");
            _launcher.OpenFolderInExplorer(Path.GetDirectoryName(path) ?? _paths.ScriptsDirectory, path, out _);
        }
    }

    private void OpenTweakerScriptFolder()
    {
        string path = ResolveTweakerScriptPath();
        if (File.Exists(path))
        {
            _launcher.OpenFolderInExplorer(Path.GetDirectoryName(path) ?? _paths.ScriptsDirectory, path, out _);
            return;
        }

        OpenFolderOrCreate(_paths.ScriptsDirectory, "Scripts");
    }

    private void DeployTweakerScript()
    {
        try
        {
            string targetPath = BundledTweakerScript.Deploy(_paths.ScriptsDirectory, TweakerScriptFileName);
            _logger.Info("Tweaker", $"Встроенный скрипт доступен в {targetPath}; существующие файлы сохранены.");
            RefreshTweaker();
            RefreshScripts();
            ShowToast($"{Path.GetFileName(targetPath)} доступен в папке Scripts/.", "#10B981");
        }
        catch (Exception ex)
        {
            _logger.Error("Tweaker", $"Не удалось развернуть Win10Tweaker.cmd: {ex.Message}", ex);
            _dialogs.ShowMessage("Не удалось развернуть скрипт",
                "Ошибка при копировании Win10Tweaker.cmd в папку Scripts/.", ex.Message, DialogTone.Error);
        }
    }

    // --- Drivers & Scripts ---

    private void RefreshScripts()
    {
        var result = _scriptCatalog.ListScripts();
        ScriptFiles.Clear();
        foreach (var script in result.Files)
            ScriptFiles.Add(script);

        ScriptCatalogWarnings.Clear();
        foreach (string warning in result.Warnings)
            ScriptCatalogWarnings.Add(warning);

        HasScriptCatalogWarnings = ScriptCatalogWarnings.Count != 0;
        ScriptFilesCount = ScriptFiles.Count;
        OnPropertyChanged(nameof(IsScriptsEmpty));
        OnPropertyChanged(nameof(ActiveSectionSubtitle));
    }

    private void OpenScriptItemFolder(ScriptFileInfo? item)
    {
        if (item is null) return;
        _launcher.OpenFolderInExplorer(Path.GetDirectoryName(item.FullPath) ?? _paths.ScriptsDirectory, item.FullPath, out _);
    }

    // --- System dialogs ---

    private void OpenSettings()
    {
        SaveCurrentProfileStateToSettings();
        LauncherSettings? updated = _dialogs.ShowSettings(_settings);
        if (updated is null) return;

        int prevInterval = _settings.UsbRefreshIntervalSeconds;
        string previousStorageRoot = _paths.ActiveStorageRoot;
        bool folderOverridesChanged =
            !string.Equals(_settings.FolderPaths.Programs, updated.FolderPaths.Programs, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(_settings.FolderPaths.Runtimes, updated.FolderPaths.Runtimes, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(_settings.FolderPaths.VcRuntimesSubfolder, updated.FolderPaths.VcRuntimesSubfolder, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(_settings.FolderPaths.Scripts, updated.FolderPaths.Scripts, StringComparison.OrdinalIgnoreCase);

        _settings = updated;
        _settings.Normalize();
        OnPropertyChanged(nameof(CurrentSettings));
        _paths.ApplyFolderOverrides(_settings.FolderPaths);
        if (!string.IsNullOrWhiteSpace(_settings.SelectedStorageRoot) &&
            Directory.Exists(_settings.SelectedStorageRoot) &&
            Directory.Exists(Path.Combine(_settings.SelectedStorageRoot, _settings.FolderPaths.Programs)))
        {
            _paths.SetExternalStorageRoot(_settings.SelectedStorageRoot);
        }
        else
        {
            _settings.SelectedStorageRoot = _paths.ActiveStorageRoot;
        }
        bool storageRootChanged = !string.Equals(previousStorageRoot, _paths.ActiveStorageRoot,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        LocalizationService.SetLanguage(_settings.Language);
        LumaToolKit.Services.ThemeService.Apply(_settings.Theme);

        _suppressSelectionPersist = true;
        ActiveProfileKey = _settings.ActiveProfile;
        PreferSilentInstall = _settings.PreferSilentInstall;
        _suppressSelectionPersist = false;
        OnPropertyChanged(nameof(AllowAlternativeSources));

        if (PersistSettingsSafely())
        {
            ShowToast("Настройки сохранены в Data/Settings.json.", "#10B981");
        }
        else
        {
            ShowToast("Не удалось записать Data/Settings.json (возможно, диск только для чтения).", "#F59E0B");
        }

        if (prevInterval != _settings.UsbRefreshIntervalSeconds)
        {
            RefreshIntervalChanged?.Invoke(this, _settings.UsbRefreshIntervalSeconds);
        }

        UpdateActiveStorageIndicators();
        if (folderOverridesChanged || storageRootChanged)
        {
            OnPropertyChanged(nameof(ProgramsDirectory));
            OnPropertyChanged(nameof(ScriptsDirectory));
            _ = RefreshStorageContextAsync(reloadIcons: true);
        }
        else
        {
            ApplyActiveProfileState();
            SyncSourcesLinkedCards();
        }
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
            RefreshVcRuntimes();
            RefreshScripts();
            ShowToast($"Структура папок USB {AppVersionInfo.DisplayVersion} обновлена.", "#10B981");
        });
    }

    private void EnsureUsbFolders()
    {
        var result = _programsStructure.EnsureHierarchyAtRoot(
            _paths.ActiveStorageRoot,
            _allCards.Select(c => c.Entry),
            createProgramsIfMissing: true,
            autoCreateMissing: true,
            createGuideFile: true);

        if (result.ErrorMessage is not null)
        {
            _dialogs.ShowMessage("Ошибка", $"Не удалось создать папки: {result.ErrorMessage}", null, DialogTone.Error);
            return;
        }

        RunMultiDriveProgramsAudit(autoCreate: false, showToast: false);
        RefreshDriveStatus(checkAvailabilityOnReconnect: false);
        RefreshVcRuntimes();
        RefreshScripts();
        RefreshTweaker();
        ShowToast(result.CreatedCount > 0
            ? $"Создано недостающих папок ({UsbHierarchyCatalog.BuiltInProgramAppCount} программ + Runtimes/Scripts): {result.CreatedCount}."
            : $"Все стандартные папки ({result.ExpectedFolderCount}) уже существуют.", "#10B981");
    }

    private void OpenFolderOrCreate(string folderPath, string label)
    {
        if (Directory.Exists(folderPath))
        {
            if (!_launcher.OpenFolderInExplorer(folderPath, null, out string? error))
            {
                ShowToast(error ?? $"Не удалось открыть папку {label}.", "#EF4444");
            }
            return;
        }

        if (_dialogs.ShowConfirm(
            $"Папка {label} не найдена",
            $"Создать каталог {label} на накопителе?",
            folderPath,
            "Создать и открыть",
            "Отмена"))
        {
            try
            {
                Directory.CreateDirectory(folderPath);
                _launcher.OpenFolderInExplorer(folderPath, null, out _);
                RefreshDriveStatus(checkAvailabilityOnReconnect: false);
                RefreshVcRuntimes();
                RefreshScripts();
                RefreshTweaker();
            }
            catch (Exception ex)
            {
                _dialogs.ShowMessage("Ошибка", ex.Message, folderPath, DialogTone.Error);
            }
        }
    }

    // --- Helpers ---

    private AppCardViewModel CreateCard(AppEntry entry, AppAvailabilitySnapshot? snapshot = null) =>
        new(entry, _paths, _availability, OnCardBrowserSelectionChanged, OnCardInstallSelectionChanged, snapshot);

    private void RefreshCategorySidebar()
    {
        var categoryKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(_paths.ProgramsDirectory))
        {
            try
            {
                foreach (string directory in Directory.EnumerateDirectories(_paths.ProgramsDirectory))
                {
                    string folder = Path.GetFileName(directory) ?? string.Empty;
                    if (UsbHierarchyCatalog.KnownCategorySubfolders.Contains(folder, StringComparer.OrdinalIgnoreCase))
                    {
                        categoryKeys.Add(CategoryCatalog.NormalizeAssignableKey(folder));
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("Catalog", $"Не удалось прочитать категории Programs: {ex.Message}");
            }
        }

        Categories.Clear();
        Categories.Add(new CategoryItemViewModel(CategoryCatalog.GetDefinition("All")));
        foreach (string key in UsbHierarchyCatalog.KnownCategorySubfolders
                     .Select(CategoryCatalog.NormalizeAssignableKey)
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .Where(categoryKeys.Contains))
        {
            Categories.Add(new CategoryItemViewModel(CategoryCatalog.GetDefinition(key)));
        }

        if (!Categories.Any(category => string.Equals(category.Key, SelectedCategoryKey, StringComparison.OrdinalIgnoreCase)))
        {
            SelectedCategoryKey = "All";
        }
    }

    private async Task RefreshStorageContextAsync(bool reloadIcons)
    {
        if (IsStorageSwitching) return;
        IsStorageSwitching = true;
        try
        {
            UpdateActiveStorageIndicators();
            ShowToast(LocalizationService.Translate("Загрузка каталога выбранного диска…"), "#22D3EE");

            AppCardViewModel[] registeredCards = _allCards
                .Where(card => !card.Id.StartsWith("folder-", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            AppEntry[] registeredEntries = registeredCards.Select(card => card.Entry).ToArray();

            var result = await Task.Run(() =>
            {
                AllDrivesAuditSummary audit = _programsStructure.AuditAllDrives(
                    registeredEntries,
                    autoCreateMissingOnExistingPrograms: false,
                    includeLauncherRootEvenIfMissing: false,
                    createGuideFile: false);
                IReadOnlyList<AppEntry> folderEntries = ProgramsFolderCatalog.DiscoverUnregisteredFolders(
                    _paths.ProgramsDirectory,
                    registeredEntries,
                    _paths.TryResolvePath,
                    fullPath => _paths.ToPortablePath(fullPath).Path);
                var snapshots = registeredEntries.Concat(folderEntries)
                    .Select(entry => (Entry: entry, Snapshot: _availability.Inspect(entry)))
                    .ToArray();
                DriveStatusInfo driveStatus = _driveMonitor.GetStatus(includeDetails: false);
                return (Audit: audit, FolderEntries: folderEntries, Snapshots: snapshots, DriveStatus: driveStatus);
            });

            AuditedDrives.Clear();
            foreach (DriveProgramsAuditResult drive in result.Audit.Drives) AuditedDrives.Add(drive);
            DetectedProgramsDrivesCount = result.Audit.DrivesWithProgramsCount;
            LastAuditCreatedFoldersCount = result.Audit.TotalCreatedFolders;
            DriveAuditSummaryText = result.Audit.Summary;
            DriveAuditAccentHex = result.Audit.TotalFailedFolders > 0
                ? "#FBBF24"
                : result.Audit.DrivesWithProgramsCount > 0 ? "#34D399" : "#94A3B8";

            var snapshotByEntry = result.Snapshots.ToDictionary(item => item.Entry, item => item.Snapshot);
            _allCards.Clear();
            foreach (AppCardViewModel card in registeredCards)
            {
                if (snapshotByEntry.TryGetValue(card.Entry, out AppAvailabilitySnapshot? snapshot))
                {
                    card.ApplyAvailabilitySnapshot(snapshot);
                }
                _allCards.Add(card);
            }
            foreach (AppEntry entry in result.FolderEntries)
            {
                _allCards.Add(CreateCard(entry, snapshotByEntry[entry]));
            }

            RefreshCategorySidebar();
            RebuildProfileViews();
            ApplyManageFilter();
            SyncSourcesLinkedCards();
            RefreshDriveStatusFromInfo(result.DriveStatus);
            RefreshVcRuntimes();
            RefreshScripts();
            OnPropertyChanged(nameof(TotalCatalogCount));
            if (reloadIcons) StartAsyncIconLoading();
            PersistSettingsSafely();
        }
        catch (Exception ex)
        {
            _logger.Error("Storage", $"Не удалось переключить каталог хранилища {_paths.ActiveStorageRoot}.", ex);
            ShowToast($"Ошибка чтения выбранного диска: {ex.Message}", "#EF4444");
        }
        finally
        {
            IsStorageSwitching = false;
            UpdateActiveStorageIndicators();
        }
    }

    private void RefreshFolderCatalogEntries()
    {
        RefreshCategorySidebar();
        _allCards.RemoveAll(card => card.Id.StartsWith("folder-", StringComparison.OrdinalIgnoreCase));
        AppEntry[] registeredEntries = _allCards.Select(card => card.Entry).ToArray();
        IReadOnlyList<AppEntry> discovered = ProgramsFolderCatalog.DiscoverUnregisteredFolders(
            _paths.ProgramsDirectory,
            registeredEntries,
            _paths.TryResolvePath,
            fullPath => _paths.ToPortablePath(fullPath).Path);

        foreach (AppEntry entry in discovered)
        {
            _allCards.Add(CreateCard(entry));
        }

        if (discovered.Count > 0)
        {
            _logger.Info("Catalog", $"Из активной папки Programs добавлены новые каталожные папки: {discovered.Count}.");
        }

        OnPropertyChanged(nameof(TotalCatalogCount));
        ApplyCatalogFilter();
        ApplyManageFilter();
    }

    private void ReinspectAllCards(bool reloadIcons)
    {
        foreach (var card in _allCards)
        {
            card.RefreshAvailability(_availability);
        }

        RebuildProfileViews();
        ApplyManageFilter();
        SyncSourcesLinkedCards();
        if (reloadIcons)
        {
            StartAsyncIconLoading();
        }
    }

    private AppsConfig BuildAppsConfig(AppEntry? additionalEntry = null)
    {
        // Folder-derived cards are never serialized with paths tied to a drive.
        var applications = _allCards
            .Where(card => !card.Id.StartsWith("folder-", StringComparison.OrdinalIgnoreCase))
            .Select(card => card.Entry)
            .ToList();
        if (additionalEntry is not null) applications.Add(additionalEntry);

        return new AppsConfig
        {
            SchemaVersion = AppsConfig.CurrentSchemaVersion,
            Applications = applications,
            ExtensionData = _appsConfig.ExtensionData
        };
    }

    private bool SaveAppsConfig(out string? errorMessage)
    {
        var cfg = BuildAppsConfig();
        if (!_configService.Save(cfg, out errorMessage)) return false;
        _appsConfig = cfg;
        return true;
    }

    private bool SaveSourcesConfig(out string? errorMessage)
    {
        var cfg = new SourcesConfig
        {
            SchemaVersion = SourcesConfig.CurrentSchemaVersion,
            Sources = Sources.Select(s => s.Entry).ToList()
        };
        _sourcesConfig = cfg;
        return _sourcesService.Save(cfg, out errorMessage);
    }

    private bool PersistSettingsSafely() => _settingsService.Save(_settings, out _);

    private void StartAsyncIconLoading()
    {
        _iconLoadCts?.Cancel();
        _iconLoadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _iconLoadCts = cts;

        var snapshot = _allCards.ToArray();
        _ = Task.Run(async () =>
        {
            foreach (var card in snapshot)
            {
                if (cts.IsCancellationRequested) break;
                try
                {
                    await card.LoadIconAsync(_iconExtractor, cts.Token).ConfigureAwait(false);
                }
                catch
                {
                    // Ignore transient extraction failures.
                }
            }
        }, cts.Token);
    }

    private void ShowToast(string message, string accentHex = "#8B5CF6")
    {
        _toastSourceMessage = message;
        ToastMessage = LocalizationService.Translate(message);
        ToastAccentHex = accentHex;
        IsToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return;
        if (!dispatcher.CheckAccess())
        {
            dispatcher.InvokeAsync(() => OnLanguageChanged(sender, e));
            return;
        }

        OnPropertyChanged(nameof(ActiveSectionTitle));
        OnPropertyChanged(nameof(ActiveSectionSubtitle));
        OnPropertyChanged(nameof(ActiveProfileDisplayName));
        OnPropertyChanged(nameof(ActiveProfileShortLabel));
        OnPropertyChanged(nameof(ActiveProfileDescription));
        OnPropertyChanged(nameof(QueueStatusHeadline));
        OnPropertyChanged(nameof(QueueCurrentOperation));
        if (!string.IsNullOrEmpty(_toastSourceMessage)) ToastMessage = LocalizationService.Translate(_toastSourceMessage);
        foreach (CategoryItemViewModel category in Categories) category.RefreshLocalizedProperties();
        foreach (ProfileFilterOption option in CatalogProfileFilters) option.RefreshLocalizedProperties();
        foreach (ProfileFilterOption option in ManageProfileFilterOptions) option.RefreshLocalizedProperties();
        foreach (AppCardViewModel card in _allCards) card.RefreshLocalizedProperties();
        foreach (InstallQueueItemViewModel item in QueueItems) item.RefreshLocalizedProperties();
    }

    private void OnLoggerEntryLogged(object? sender, LogEntry entry)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return;

        if (entry.Level == LogLevel.Error)
        {
            dispatcher.InvokeAsync(() => SessionErrorCount = _logger.SessionErrorCount);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _toastTimer.Stop();
        _logger.EntryLogged -= OnLoggerEntryLogged;
        LocalizationService.LanguageChanged -= OnLanguageChanged;
        _iconLoadCts?.Cancel();
        _iconLoadCts?.Dispose();
        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        _onlineSearchCts?.Cancel();
        _onlineSearchCts?.Dispose();
        _batchDownloadCts?.Cancel();
        _batchDownloadCts?.Dispose();
    }
}

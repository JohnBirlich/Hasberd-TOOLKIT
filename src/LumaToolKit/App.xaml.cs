using System.IO;
using System.Windows;
using System.Windows.Threading;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Native;
using LumaToolKit.Services;
using LumaToolKit.ViewModels;
using LumaToolKit.Views;

namespace LumaToolKit;

public partial class App : Application
{
    private SingleInstanceGuard? _instanceGuard;
    private ILoggerService? _logger;
    private DownloadService? _downloadService;
    private OnlineAppSearchService? _onlineSearchService;
    private MainViewModel? _mainViewModel;
    private ThemeEnvironmentMonitor? _themeEnvironmentMonitor;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Ensure WPF uses Russian language metrics/font fallback consistently.
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage("ru-RU")));
        base.OnStartup(e);
        EventManager.RegisterClassHandler(
            typeof(Window),
            FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, args) =>
            {
                if (sender is Window window && ReferenceEquals(args.OriginalSource, window))
                {
                    LocalizationService.ApplyToWindow(window);
                }
            }),
            handledEventsToo: true);

        var pathService = new PortablePathService();

        // Enforce single instance per USB folder path; re-clicking Luma-ToolKit.exe restores tray window.
        _instanceGuard = new SingleInstanceGuard(pathService.BaseDirectory);
        if (!_instanceGuard.IsPrimaryInstance)
        {
            _instanceGuard.SignalExistingInstanceToRestore();
            Shutdown(0);
            return;
        }

        // Safely ensure portable Data/{Logs,Backups,Cache} directories next to Luma-ToolKit.exe.
        try
        {
            pathService.EnsureLauncherDataDirectories();
        }
        catch
        {
            // Continue in read-only safe mode if the USB stick is write-protected.
        }

        _logger = new FileLoggerService(pathService);
        ThemeService.ConfigureLogger(_logger);
        MotionSettings.Initialize(_logger);
        _themeEnvironmentMonitor = new ThemeEnvironmentMonitor(_logger);
        RegisterGlobalExceptionHandlers();

        var settingsService = new SettingsService(pathService, _logger);
        LauncherSettings settings = settingsService.Load();
        pathService.ApplyFolderOverrides(settings.FolderPaths);
        if (!string.IsNullOrWhiteSpace(settings.SelectedStorageRoot) &&
            Directory.Exists(settings.SelectedStorageRoot) &&
            Directory.Exists(Path.Combine(settings.SelectedStorageRoot, settings.FolderPaths.Programs)))
        {
            pathService.SetExternalStorageRoot(settings.SelectedStorageRoot);
        }
        else if (!string.IsNullOrWhiteSpace(settings.SelectedStorageRoot))
        {
            _logger.Warn("Storage", $"Сохранённая папка Programs недоступна: {settings.SelectedStorageRoot}. Используется папка рядом с лаунчером.");
            settings.SelectedStorageRoot = string.Empty;
        }
        LocalizationService.SetLanguage(settings.Language);
        ThemeService.Apply(settings.Theme);

        _logger.Info("App", $"Запуск Luma-ToolKit {LumaToolKit.Core.Utilities.AppVersionInfo.Version} из каталога: {pathService.BaseDirectory}");

        var configService = new AppsConfigService(pathService, _logger);
        var profilesService = new ProfilesService(pathService, _logger);
        var sourcesService = new SourcesService(pathService, _logger);
        var availabilityService = new AppAvailabilityService(pathService);
        var verificationService = new FileVerificationService();
        _downloadService = new DownloadService(pathService, _logger);
        _onlineSearchService = new OnlineAppSearchService(_logger);
        var missingDownloader = new MissingAppsDownloadService(
            pathService,
            availabilityService,
            _onlineSearchService,
            _downloadService,
            verificationService,
            _logger);
        var driveMonitor = new DriveMonitorService(pathService, _logger);
        var programsStructure = new ProgramsStructureService(pathService, _logger);
        var launcherService = new ProgramLauncherService(pathService, _logger, availabilityService);
        var scannerService = new ProgramScannerService(pathService);
        var processRunner = new SystemProcessRunner();
        var unsignedApprovals = new UnsignedFileApprovalStore();
        var iconExtractor = new IconExtractorService();
        var dialogService = new DialogService(
            pathService,
            _logger,
            driveMonitor,
            launcherService,
            scannerService,
            iconExtractor,
            programsStructure,
            () => _mainViewModel?.CurrentSettings.LogRetentionDays ?? settings.LogRetentionDays);

        var installQueueService = new InstallationQueueService(
            pathService,
            availabilityService,
            processRunner,
            _logger,
            missingDownloader,
            sourceId => _mainViewModel?.FindSourceById(sourceId),
            verificationService,
            confirmUnsignedAsync: (item, assessment) =>
                Dispatcher.InvokeAsync(() => dialogService.ShowConfirm(
                    "Неподписанный файл — требуется подтверждение",
                    $"Файл «{Path.GetFileName(assessment.Verification.FilePath)}» для «{item.Entry.Name}» не имеет цифровой подписи Windows.",
                    assessment.UserReason + "\n\n" + assessment.Detail +
                    "\n\nПодтверждение действует ТОЛЬКО для этого конкретного файла (и его текущего SHA-256) в рамках текущей сессии и НЕ разрешает запуск других неподписанных файлов.",
                    "Разрешить запуск этого файла",
                    "Отменить (пропустить)",
                    isDanger: false)).Task,
            approvalStore: unsignedApprovals);
        var vcRuntimesService = new VcRuntimesService(pathService, processRunner, installQueueService, _logger);
        var driverCatalogService = new ScriptCatalogService(pathService);

        _mainViewModel = new MainViewModel(
            pathService,
            _logger,
            configService,
            profilesService,
            sourcesService,
            availabilityService,
            verificationService,
            _downloadService,
            settingsService,
            driveMonitor,
            programsStructure,
            _onlineSearchService,
            missingDownloader,
            launcherService,
            installQueueService,
            vcRuntimesService,
            driverCatalogService,
            iconExtractor,
            dialogService,
            settings,
            unsignedApprovals);

        var mainWindow = new MainWindow(_mainViewModel, _instanceGuard.RestoreMessageId);
        MainWindow = mainWindow;
        mainWindow.Show();
        ThemeService.Apply(settings.Theme);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _logger?.Info("App", $"Завершение работы Luma-ToolKit {LumaToolKit.Core.Utilities.AppVersionInfo.DisplayVersion}.");
        _themeEnvironmentMonitor?.Dispose();
        MotionSettings.Shutdown();
        _onlineSearchService?.Dispose();
        _downloadService?.Dispose();
        _instanceGuard?.Dispose();
        base.OnExit(e);
    }

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.Error("UI", "Необработанное исключение интерфейса.", e.Exception);
        e.Handled = true;

        try
        {
            var dialog = new Views.Dialogs.MessageDialog(
                "Непредвиденная ошибка",
                "Произошла ошибка интерфейса, но приложение продолжает работу. Подробности сохранены в Data/Logs.",
                $"{e.Exception.GetType().Name}: {e.Exception.Message}",
                DialogTone.Error);

            if (MainWindow is { IsVisible: true })
            {
                dialog.Owner = MainWindow;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            dialog.ShowDialog();
        }
        catch
        {
            MessageBox.Show(
                $"Произошла ошибка: {e.Exception.Message}\nПодробности записаны в Data/Logs.",
                "Luma-ToolKit",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            _logger?.Error("Runtime", "Критическая ошибка домена приложения.", ex);
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger?.Error("Task", "Неотслеженная ошибка фоновой задачи.", e.Exception);
        e.SetObserved();
    }
}

using System.Windows;
using System.Windows.Threading;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using HasberdLauncher.Native;
using HasberdLauncher.Services;
using HasberdLauncher.ViewModels;
using HasberdLauncher.Views;

namespace HasberdLauncher;

public partial class App : Application
{
    private SingleInstanceGuard? _instanceGuard;
    private ILoggerService? _logger;
    private MainViewModel? _mainViewModel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var pathService = new PortablePathService();

        // Enforce single instance per USB folder path; re-clicking HASBERD.exe restores tray window.
        _instanceGuard = new SingleInstanceGuard(pathService.BaseDirectory);
        if (!_instanceGuard.IsPrimaryInstance)
        {
            _instanceGuard.SignalExistingInstanceToRestore();
            Shutdown(0);
            return;
        }

        // Safely ensure portable Data/ and Data/Logs/ directories next to HASBERD.exe.
        try
        {
            pathService.EnsureLauncherDataDirectories();
        }
        catch
        {
            // Continue in read-only safe mode if the USB stick is write-protected.
        }

        _logger = new FileLoggerService(pathService);
        RegisterGlobalExceptionHandlers();

        _logger.Info("App", $"Запуск HASBERD TOOLKIT из каталога: {pathService.BaseDirectory}");

        var configService = new AppsConfigService(pathService, _logger);
        var settingsService = new SettingsService(pathService, _logger);
        var driveMonitor = new DriveMonitorService(pathService, _logger);
        var launcherService = new ProgramLauncherService(pathService, _logger);
        var scannerService = new ProgramScannerService(pathService);
        var iconExtractor = new IconExtractorService();

        LauncherSettings settings = settingsService.Load();

        var dialogService = new DialogService(
            pathService,
            _logger,
            driveMonitor,
            launcherService,
            scannerService,
            iconExtractor,
            () => _mainViewModel?.CurrentSettings.LogRetentionDays ?? settings.LogRetentionDays);

        _mainViewModel = new MainViewModel(
            pathService,
            _logger,
            configService,
            settingsService,
            driveMonitor,
            launcherService,
            iconExtractor,
            dialogService,
            settings);

        var mainWindow = new MainWindow(_mainViewModel, _instanceGuard.RestoreMessageId);
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _logger?.Info("App", "Завершение работы HASBERD TOOLKIT.");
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
                "HASBERD TOOLKIT",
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

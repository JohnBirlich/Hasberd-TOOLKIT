using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Native;
using HasberdLauncher.ViewModels;

namespace HasberdLauncher.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly uint _restoreInstanceMessageId;
    private readonly DispatcherTimer _usbPollTimer;
    private readonly DispatcherTimer _deviceChangeDebounceTimer;

    private HwndSource? _hwndSource;
    private TrayIconManager? _trayIcon;
    private bool _isExplicitExit;
    private bool _shownTrayBalloonThisSession;
    private WindowState _stateBeforeTray = WindowState.Normal;

    public MainWindow(MainViewModel viewModel, uint restoreInstanceMessageId)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _restoreInstanceMessageId = restoreInstanceMessageId;
        DataContext = _viewModel;

        RestoreSavedWindowBounds(_viewModel.CurrentSettings);

        _usbPollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(Math.Clamp(_viewModel.CurrentSettings.UsbRefreshIntervalSeconds, 3, 120))
        };
        _usbPollTimer.Tick += (_, _) => _viewModel.RefreshDriveStatus(checkAvailabilityOnReconnect: true);

        _deviceChangeDebounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(550)
        };
        _deviceChangeDebounceTimer.Tick += (_, _) =>
        {
            _deviceChangeDebounceTimer.Stop();
            _viewModel.RefreshDriveStatus(checkAvailabilityOnReconnect: true);
        };

        _viewModel.RequestMinimizeToTray += (_, _) => HideToTray();
        _viewModel.RefreshIntervalChanged += (_, seconds) =>
        {
            _usbPollTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(seconds, 3, 120));
        };
        _viewModel.TrayTooltipUpdated += (_, tip) => _trayIcon?.UpdateTooltip(tip);

        Loaded += OnMainWindowLoaded;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowDwmHelper.ApplyModernDarkFrame(this);

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);

        _trayIcon = new TrayIconManager(hwnd, $"HASBERD TOOLKIT {_viewModel.AppVersion}");
        _trayIcon.OpenRequested += (_, _) => Dispatcher.BeginInvoke(RestoreFromTray);
        _trayIcon.RefreshRequested += (_, _) => Dispatcher.BeginInvoke(() => _viewModel.RefreshAll(showToast: true, reloadIcons: true));
        _trayIcon.OpenProgramsRequested += (_, _) => Dispatcher.BeginInvoke(_viewModel.OpenProgramsFolderFromExternal);
        _trayIcon.OpenDriversRequested += (_, _) => Dispatcher.BeginInvoke(_viewModel.OpenDriversFolderFromExternal);
        _trayIcon.OpenLogsRequested += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            RestoreFromTray();
            _viewModel.OpenLogsFromExternal();
        });
        _trayIcon.ExitRequested += (_, _) => Dispatcher.BeginInvoke(ExitApplication);
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);

        if (WindowState == WindowState.Minimized && _viewModel.CurrentSettings.MinimizeToTrayOnMinimize)
        {
            HideToTray();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_isExplicitExit && _viewModel.CurrentSettings.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        PersistWindowBounds();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _usbPollTimer.Stop();
        _deviceChangeDebounceTimer.Stop();
        _hwndSource?.RemoveHook(WndProc);
        _trayIcon?.Dispose();
        _viewModel.Dispose();
        base.OnClosed(e);
    }

    private void OnMainWindowLoaded(object sender, RoutedEventArgs e)
    {
        _viewModel.Initialize();
        _usbPollTimer.Start();
    }

    private void RestoreSavedWindowBounds(LauncherSettings settings)
    {
        Width = Math.Clamp(settings.WindowWidth, MinWidth, Math.Max(MinWidth, SystemParameters.VirtualScreenWidth));
        Height = Math.Clamp(settings.WindowHeight, MinHeight, Math.Max(MinHeight, SystemParameters.VirtualScreenHeight));

        if (settings.WindowLeft.HasValue && settings.WindowTop.HasValue &&
            IsPositionVisibleOnAnyMonitor(settings.WindowLeft.Value, settings.WindowTop.Value, Width, Height))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = settings.WindowLeft.Value;
            Top = settings.WindowTop.Value;
        }
        else
        {
            // When moving the USB drive from a multi-monitor PC to a smaller laptop, stay centered cleanly.
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        if (settings.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private static bool IsPositionVisibleOnAnyMonitor(double left, double top, double width, double height)
    {
        double vLeft = SystemParameters.VirtualScreenLeft;
        double vTop = SystemParameters.VirtualScreenTop;
        double vRight = vLeft + SystemParameters.VirtualScreenWidth;
        double vBottom = vTop + SystemParameters.VirtualScreenHeight;

        const double visibleMargin = 80;
        return left + width - visibleMargin > vLeft &&
               left + visibleMargin < vRight &&
               top + visibleMargin < vBottom &&
               top >= vTop - 20;
    }

    private void PersistWindowBounds()
    {
        bool maximized = WindowState == WindowState.Maximized;
        Rect bounds = maximized || WindowState == WindowState.Minimized
            ? RestoreBounds
            : new Rect(Left, Top, Width, Height);

        if (bounds.IsEmpty)
        {
            bounds = new Rect(Left, Top, Width, Height);
        }

        _viewModel.SaveWindowBounds(bounds.Width, bounds.Height, bounds.Left, bounds.Top, maximized);
    }

    private void HideToTray()
    {
        if (WindowState != WindowState.Minimized)
        {
            _stateBeforeTray = WindowState;
        }

        _trayIcon?.Show();
        ShowInTaskbar = false;
        Hide();

        if (!_shownTrayBalloonThisSession && _viewModel.CurrentSettings.ShowTrayNotifications)
        {
            _shownTrayBalloonThisSession = true;
            _trayIcon?.ShowBalloon(
                "HASBERD TOOLKIT",
                "Лаунчер свёрнут в системный трей. Нажмите по значку, чтобы снова открыть каталог.");
        }
    }

    private void RestoreFromTray()
    {
        ShowInTaskbar = true;
        if (!IsVisible)
        {
            Show();
        }

        WindowState = _stateBeforeTray == WindowState.Maximized
            ? WindowState.Maximized
            : WindowState.Normal;

        _trayIcon?.Hide();
        Activate();

        // Brief topmost pulse guarantees foreground focus when activated via single-instance or tray.
        bool wasTopmost = Topmost;
        Topmost = true;
        Topmost = wasTopmost;
        Focus();
    }

    private void ExitApplication()
    {
        _isExplicitExit = true;
        Close();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_restoreInstanceMessageId != 0 && (uint)msg == _restoreInstanceMessageId)
        {
            Dispatcher.BeginInvoke(RestoreFromTray);
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == NativeMethods.WM_DEVICECHANGE)
        {
            int eventCode = (int)(wParam.ToInt64() & 0xFFFF);
            if (eventCode is NativeMethods.DBT_DEVICEARRIVAL
                or NativeMethods.DBT_DEVICEREMOVECOMPLETE
                or NativeMethods.DBT_DEVNODES_CHANGED)
            {
                _deviceChangeDebounceTimer.Stop();
                _deviceChangeDebounceTimer.Start();
            }
        }

        return IntPtr.Zero;
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CurrentSettings.MinimizeToTrayOnMinimize)
        {
            HideToTray();
        }
        else
        {
            WindowState = WindowState.Minimized;
        }
    }

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnCardMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && sender is FrameworkElement { DataContext: AppCardViewModel card })
        {
            if (_viewModel.LaunchAppCommand.CanExecute(card))
            {
                _viewModel.LaunchAppCommand.Execute(card);
                e.Handled = true;
            }
        }
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5)
        {
            _viewModel.RefreshCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.F:
                    SearchTextBox.Focus();
                    SearchTextBox.SelectAll();
                    e.Handled = true;
                    break;
                case Key.N:
                    _viewModel.AddAppCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.L:
                    _viewModel.OpenLogsCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.OemComma:
                    _viewModel.OpenSettingsCommand.Execute(null);
                    e.Handled = true;
                    break;
            }
        }
        else if (e.Key == Key.Escape && _viewModel.HasSearchQuery)
        {
            _viewModel.ClearSearchCommand.Execute(null);
            e.Handled = true;
        }
    }
}

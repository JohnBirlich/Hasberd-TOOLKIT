using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace HasberdLauncher.Native;

/// <summary>
/// Manages the Windows system tray icon via native Shell_NotifyIconW without requiring WinForms.
/// Automatically re-registers the icon if explorer.exe restarts.
/// </summary>
public sealed class TrayIconManager : IDisposable
{
    private const uint TrayIconId = 1001;

    private const uint CmdOpen = 101;
    private const uint CmdRefresh = 102;
    private const uint CmdOpenPrograms = 103;
    private const uint CmdOpenDrivers = 104;
    private const uint CmdOpenLogs = 105;
    private const uint CmdExit = 106;

    private readonly IntPtr _hwnd;
    private readonly HwndSource? _hwndSource;
    private readonly uint _taskbarCreatedMessage;
    private IntPtr _hIcon;
    private bool _ownsIcon;
    private bool _isVisible;
    private bool _disposed;
    private string _tooltip;

    public TrayIconManager(IntPtr windowHandle, string tooltip = "HASBERD TOOLKIT — Portable Launcher")
    {
        _hwnd = windowHandle;
        _tooltip = Truncate(tooltip, 127);
        _taskbarCreatedMessage = NativeMethods.RegisterWindowMessageW("TaskbarCreated");
        _hIcon = LoadApplicationSmallIcon(out _ownsIcon);

        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);
    }

    public event EventHandler? OpenRequested;
    public event EventHandler? RefreshRequested;
    public event EventHandler? OpenProgramsRequested;
    public event EventHandler? OpenDriversRequested;
    public event EventHandler? OpenLogsRequested;
    public event EventHandler? ExitRequested;

    public bool IsVisible => _isVisible;

    public void Show(string? tooltip = null)
    {
        if (_disposed || _hwnd == IntPtr.Zero)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(tooltip))
        {
            _tooltip = Truncate(tooltip, 127);
        }

        var data = CreateBaseData();
        data.uFlags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP;

        if (_isVisible)
        {
            NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_MODIFY, ref data);
        }
        else
        {
            _isVisible = NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_ADD, ref data);
        }
    }

    public void UpdateTooltip(string tooltip)
    {
        if (_disposed || _hwnd == IntPtr.Zero)
        {
            return;
        }

        _tooltip = Truncate(tooltip, 127);
        if (!_isVisible)
        {
            return;
        }

        var data = CreateBaseData();
        data.uFlags = NativeMethods.NIF_TIP;
        NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_MODIFY, ref data);
    }

    public void ShowBalloon(string title, string message)
    {
        if (_disposed || !_isVisible || _hwnd == IntPtr.Zero)
        {
            return;
        }

        var data = CreateBaseData();
        data.uFlags = NativeMethods.NIF_INFO;
        data.szInfoTitle = Truncate(title, 63);
        data.szInfo = Truncate(message, 255);
        data.dwInfoFlags = NativeMethods.NIIF_INFO | NativeMethods.NIIF_NOSOUND;
        NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_MODIFY, ref data);
    }

    public void Hide()
    {
        if (!_isVisible || _hwnd == IntPtr.Zero)
        {
            return;
        }

        var data = CreateBaseData();
        NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_DELETE, ref data);
        _isVisible = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Hide();
        _hwndSource?.RemoveHook(WndProc);

        if (_ownsIcon && _hIcon != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
            _ownsIcon = false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_disposed)
        {
            return IntPtr.Zero;
        }

        if (_taskbarCreatedMessage != 0 && (uint)msg == _taskbarCreatedMessage && _isVisible)
        {
            _isVisible = false;
            Show();
            return IntPtr.Zero;
        }

        if (msg == NativeMethods.WM_TRAYICON)
        {
            int mouseEvent = (int)(lParam.ToInt64() & 0xFFFF);
            switch (mouseEvent)
            {
                case NativeMethods.WM_LBUTTONUP:
                case NativeMethods.WM_LBUTTONDBLCLK:
                    OpenRequested?.Invoke(this, EventArgs.Empty);
                    handled = true;
                    break;

                case NativeMethods.WM_RBUTTONUP:
                case NativeMethods.WM_CONTEXTMENU:
                    ShowContextMenu();
                    handled = true;
                    break;
            }
        }

        return IntPtr.Zero;
    }

    private void ShowContextMenu()
    {
        IntPtr menu = NativeMethods.CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            return;
        }

        try
        {
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, (UIntPtr)CmdOpen, "Открыть HASBERD TOOLKIT");
            NativeMethods.SetMenuDefaultItem(menu, CmdOpen, 0);
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_SEPARATOR, UIntPtr.Zero, null);
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, (UIntPtr)CmdRefresh, "Обновить список программ");
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, (UIntPtr)CmdOpenPrograms, "Открыть папку Programs");
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, (UIntPtr)CmdOpenDrivers, "Открыть папку Drivers");
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, (UIntPtr)CmdOpenLogs, "Журнал событий");
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_SEPARATOR, UIntPtr.Zero, null);
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, (UIntPtr)CmdExit, "Выход");

            if (!NativeMethods.GetCursorPos(out var pt))
            {
                return;
            }

            NativeMethods.SetForegroundWindow(_hwnd);

            uint command = NativeMethods.TrackPopupMenuEx(
                menu,
                NativeMethods.TPM_RIGHTBUTTON | NativeMethods.TPM_RETURNCMD | NativeMethods.TPM_NONOTIFY,
                pt.X,
                pt.Y,
                _hwnd,
                IntPtr.Zero);

            // Standard Win32 fix (KB135788) so clicking outside dismisses future menus properly.
            NativeMethods.PostMessageW(_hwnd, NativeMethods.WM_NULL, IntPtr.Zero, IntPtr.Zero);

            switch (command)
            {
                case CmdOpen:
                    OpenRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case CmdRefresh:
                    RefreshRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case CmdOpenPrograms:
                    OpenProgramsRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case CmdOpenDrivers:
                    OpenDriversRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case CmdOpenLogs:
                    OpenLogsRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case CmdExit:
                    ExitRequested?.Invoke(this, EventArgs.Empty);
                    break;
            }
        }
        finally
        {
            NativeMethods.DestroyMenu(menu);
        }
    }

    private NativeMethods.NOTIFYICONDATAW CreateBaseData() => new()
    {
        cbSize = (uint)Marshal.SizeOf<NativeMethods.NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = TrayIconId,
        uCallbackMessage = NativeMethods.WM_TRAYICON,
        hIcon = _hIcon,
        szTip = _tooltip,
        szInfo = string.Empty,
        szInfoTitle = string.Empty
    };

    private static IntPtr LoadApplicationSmallIcon(out bool ownsIcon)
    {
        ownsIcon = false;
        string? processPath = Environment.ProcessPath;

        if (processPath is { Length: > 0 } && File.Exists(processPath))
        {
            int width = Math.Max(16, NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSMICON));
            int height = Math.Max(16, NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSMICON));
            var icons = new IntPtr[1];
            var ids = new uint[1];

            uint count = NativeMethods.PrivateExtractIconsW(processPath, 0, width, height, icons, ids, 1, 0);
            if (count > 0 && count != uint.MaxValue && icons[0] != IntPtr.Zero)
            {
                ownsIcon = true;
                return icons[0];
            }
        }

        return NativeMethods.LoadIconW(IntPtr.Zero, NativeMethods.IDI_APPLICATION);
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}

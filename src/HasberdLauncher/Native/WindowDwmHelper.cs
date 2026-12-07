using System.Windows;
using System.Windows.Interop;

namespace HasberdLauncher.Native;

/// <summary>
/// Applies subtle Windows 10/11 Desktop Window Manager enhancements (dark shadow,
/// rounded corners on Windows 11, dark border tint). Silently ignored when unsupported.
/// </summary>
public static class WindowDwmHelper
{
    // COLORREF byte order is 0x00BBGGRR. #2A3144 -> R=0x2A, G=0x31, B=0x44.
    private const int DarkSlateBorderColorRef = 0x0044312A;

    public static void ApplyModernDarkFrame(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        try
        {
            int enableDark = 1;
            _ = NativeMethods.DwmSetWindowAttribute(
                hwnd,
                NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE,
                ref enableDark,
                sizeof(int));

            int cornerPreference = NativeMethods.DWMWCP_ROUND;
            _ = NativeMethods.DwmSetWindowAttribute(
                hwnd,
                NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
                ref cornerPreference,
                sizeof(int));

            int borderColor = DarkSlateBorderColorRef;
            _ = NativeMethods.DwmSetWindowAttribute(
                hwnd,
                NativeMethods.DWMWA_BORDER_COLOR,
                ref borderColor,
                sizeof(int));
        }
        catch
        {
            // Safe fallback on older Windows 10 builds without newer DWM attributes.
        }
    }
}

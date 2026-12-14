using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace LumaToolKit.Native;

/// <summary>
/// Best-effort Windows backdrop for the macOS-inspired theme. The WPF resource
/// surfaces remain fully usable when DWM does not support a system backdrop.
/// </summary>
internal static class WindowBackdropHelper
{
    private enum DwmWindowAttribute
    {
        UseImmersiveDarkMode = 20,
        WindowCornerPreference = 33,
        SystemBackdropType = 38
    }

    private enum SystemBackdropType { Auto = 0, None = 1, MainWindow = 2, TransientWindow = 3, TabbedWindow = 4 }
    private enum WindowCornerPreference { Default = 0, DoNotRound = 1, Round = 2, RoundSmall = 3 }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, DwmWindowAttribute attribute, ref int value, int valueSize);

    public static bool Apply(Window window, bool enableGlass, bool darkMode)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return false;

            // DWM system backdrops require Windows 11 22H2 (build 22621). Older
            // systems use the opaque WPF fallback and must never receive this attribute.
            bool supportsSystemBackdrop = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621);
            bool success = true;
            success &= Set(hwnd, DwmWindowAttribute.UseImmersiveDarkMode, enableGlass && darkMode ? 1 : 0);
            success &= Set(hwnd, DwmWindowAttribute.WindowCornerPreference,
                OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) && enableGlass
                    ? (int)WindowCornerPreference.Round
                    : (int)WindowCornerPreference.Default);

            if (supportsSystemBackdrop)
            {
                success &= Set(hwnd, DwmWindowAttribute.SystemBackdropType,
                    enableGlass ? (int)SystemBackdropType.TransientWindow : (int)SystemBackdropType.None);
            }
            return enableGlass && supportsSystemBackdrop && success;
        }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
        catch { return false; }
    }

    private static bool Set(IntPtr hwnd, DwmWindowAttribute attribute, int value)
    {
        int result = DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
        return result == 0; // S_OK; caller can rely on WPF fallback on any HRESULT failure.
    }
}

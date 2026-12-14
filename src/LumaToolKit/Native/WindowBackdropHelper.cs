using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace LumaToolKit.Native;

/// <summary>
/// Best-effort acrylic/Mica backdrop for the macOS-inspired theme. Windows 11 22H2+
/// uses the supported DWM system backdrop; older Windows versions fall back to the
/// Acrylic accent policy. WPF surfaces remain usable if either API is unavailable.
/// </summary>
internal static class WindowBackdropHelper
{
    private enum DwmWindowAttribute
    {
        UseImmersiveDarkMode = 20,
        WindowCornerPreference = 33,
        SystemBackdropType = 38
    }

    private enum SystemBackdropType { None = 1, TransientWindow = 3 }
    private enum WindowCornerPreference { Default = 0, Round = 2 }
    private enum WindowCompositionAttribute { AccentPolicy = 19 }
    private enum AccentState { Disabled = 0, EnableGradient = 1, EnableBlurBehind = 3, EnableAcrylicBlurBehind = 4 }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public AccentState State;
        public int Flags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public WindowCompositionAttribute Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, DwmWindowAttribute attribute, ref int value, int valueSize);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    public static bool Apply(Window window, bool enableGlass, bool darkMode)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return false;

            bool supportsSystemBackdrop = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621);
            Set(hwnd, DwmWindowAttribute.UseImmersiveDarkMode, enableGlass && darkMode ? 1 : 0);
            Set(hwnd, DwmWindowAttribute.WindowCornerPreference,
                enableGlass && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
                    ? (int)WindowCornerPreference.Round
                    : (int)WindowCornerPreference.Default);

            if (supportsSystemBackdrop)
            {
                int backdrop = enableGlass ? (int)SystemBackdropType.TransientWindow : (int)SystemBackdropType.None;
                if (Set(hwnd, DwmWindowAttribute.SystemBackdropType, backdrop) && enableGlass)
                {
                    SetAccentPolicy(hwnd, AccentState.Disabled, 0);
                    return true;
                }
            }

            if (!enableGlass)
            {
                SetAccentPolicy(hwnd, AccentState.Disabled, 0);
                return false;
            }

            // Accent acrylic keeps the translucent WPF title bar/sidebar visibly glassy
            // on Windows 10 and on Windows 11 builds where DWM system backdrops fail.
            uint tint = darkMode ? 0xE8221D1CU : 0xE8F7F5F5U; // AABBGGRR
            return SetAccentPolicy(hwnd, AccentState.EnableAcrylicBlurBehind, tint)
                || SetAccentPolicy(hwnd, AccentState.EnableBlurBehind, tint)
                || SetAccentPolicy(hwnd, AccentState.EnableGradient, tint);
        }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
        catch { return false; }
    }

    private static bool Set(IntPtr hwnd, DwmWindowAttribute attribute, int value)
    {
        int result = DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
        return result == 0;
    }

    private static bool SetAccentPolicy(IntPtr hwnd, AccentState state, uint tint)
    {
        var policy = new AccentPolicy
        {
            State = state,
            Flags = state == AccentState.EnableAcrylicBlurBehind ? 2 : 0,
            GradientColor = tint
        };
        int size = Marshal.SizeOf<AccentPolicy>();
        IntPtr pointer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, pointer, fDeleteOld: false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WindowCompositionAttribute.AccentPolicy,
                Data = pointer,
                SizeOfData = size
            };
            return SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(pointer);
        }
    }
}

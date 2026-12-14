using System.Windows;

namespace LumaToolKit.Services;

/// <summary>Small bindable state bridge for XAML that must react to the active appearance.</summary>
public sealed class ThemeAppearanceState : DependencyObject
{
    public static ThemeAppearanceState Current { get; } = new();

    public static readonly DependencyProperty IsMacOSThemeProperty = DependencyProperty.Register(
        nameof(IsMacOSTheme), typeof(bool), typeof(ThemeAppearanceState), new PropertyMetadata(false));

    private ThemeAppearanceState() { }

    public bool IsMacOSTheme
    {
        get => (bool)GetValue(IsMacOSThemeProperty);
        private set => SetValue(IsMacOSThemeProperty, value);
    }

    internal static void SetMacOSTheme(bool enabled) => Current.IsMacOSTheme = enabled;
}

using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace LumaToolKit.Converters;

/// <summary>
/// Converts bool to Visibility.Visible / Visibility.Collapsed.
/// </summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool flag = value is bool b && b;
        bool invert = string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase);
        if (invert)
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool visible = value is Visibility.Visible;
        bool invert = string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase);
        return invert ? !visible : visible;
    }
}

/// <summary>Uses existing restrained popup fade only when Windows permits client-area animation.</summary>
public sealed class BoolToPopupAnimationConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? PopupAnimation.Fade : PopupAnimation.None;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is PopupAnimation.Fade;
}

/// <summary>
/// Shows element when a reference value is non-null (or null when parameter="Invert").
/// </summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool hasValue = value is not null;
        bool invert = string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase);
        if (invert)
        {
            hasValue = !hasValue;
        }

        return hasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Shows element when a string is non-empty (or empty when parameter="Invert").
/// </summary>
public sealed class StringToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool hasText = value is string s && !string.IsNullOrWhiteSpace(s);
        bool invert = string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase);
        if (invert)
        {
            hasText = !hasText;
        }

        return hasText ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Shows element when an integer is strictly greater than zero.
/// </summary>
public sealed class PositiveIntToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool positive = value is int i && i > 0;
        bool invert = string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase);
        if (invert)
        {
            positive = !positive;
        }

        return positive ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Inverts a boolean value.
/// </summary>
public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b ? !b : true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b ? !b : false;
}

/// <summary>
/// Converts a hex color string (e.g. #8B5CF6 or #248B5CF6) into a cached frozen SolidColorBrush.
/// Optional ConverterParameter: opacity multiplier (0.0-1.0) or alpha hex prefix not supported; use decimal like "0.16".
/// </summary>
public sealed class HexToBrushConverter : IValueConverter
{
    private static readonly Dictionary<string, SolidColorBrush> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SolidColorBrush FallbackBrush = CreateFrozen(Color.FromRgb(0x94, 0xA3, 0xB8));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string hex || string.IsNullOrWhiteSpace(hex))
        {
            return FallbackBrush;
        }

        string key = hex;
        double? opacity = null;
        if (parameter is string ps && double.TryParse(ps, NumberStyles.Float, CultureInfo.InvariantCulture, out double pVal) && pVal >= 0 && pVal <= 1)
        {
            opacity = pVal;
            key = hex + "|" + ps;
        }

        if (Cache.TryGetValue(key, out var brush))
        {
            return brush;
        }

        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color color)
            {
                if (opacity.HasValue)
                {
                    color = Color.FromArgb((byte)Math.Clamp((int)Math.Round(color.A * opacity.Value), 0, 255), color.R, color.G, color.B);
                }
                brush = CreateFrozen(color);
                Cache[key] = brush;
                return brush;
            }
        }
        catch
        {
            // Return fallback on malformed hex color.
        }

        return FallbackBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;

    private static SolidColorBrush CreateFrozen(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }
}

/// <summary>
/// Resolves an icon resource key string (e.g. "IconCategoryBrowsers") from Application resources to a Geometry.
/// </summary>
public sealed class ResourceKeyToGeometryConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string key && !string.IsNullOrWhiteSpace(key))
        {
            return Application.Current?.TryFindResource(key) as Geometry;
        }

        return null;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Compares a string or enum value against ConverterParameter (case-insensitive) for RadioButton IsChecked bindings.
/// </summary>
public sealed class EqualsToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null || parameter is null)
        {
            return false;
        }

        return string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is true && parameter is not null)
        {
            string? targetText = parameter.ToString();
            if (targetType.IsEnum && targetText is not null && Enum.TryParse(targetType, targetText, ignoreCase: true, out object? parsed))
            {
                return parsed;
            }

            return targetText ?? Binding.DoNothing;
        }

        return Binding.DoNothing;
    }
}

/// <summary>
/// Shows an element when the bound value matches ConverterParameter (case-insensitive).
/// </summary>
public sealed class EqualsToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null || parameter is null)
        {
            return Visibility.Collapsed;
        }

        return string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

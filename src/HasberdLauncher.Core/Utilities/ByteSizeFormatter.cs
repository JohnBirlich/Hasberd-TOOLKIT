using System.Globalization;

namespace HasberdLauncher.Core.Utilities;

/// <summary>
/// Formats byte counts into compact Russian human-readable storage strings.
/// </summary>
public static class ByteSizeFormatter
{
    private static readonly string[] Units = ["Б", "КБ", "МБ", "ГБ", "ТБ"];
    private static readonly CultureInfo DisplayCulture = CultureInfo.GetCultureInfo("ru-RU");

    public static string Format(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 Б";
        }

        double value = bytes;
        int unitIndex = 0;

        while (value >= 1024.0 && unitIndex < Units.Length - 1)
        {
            value /= 1024.0;
            unitIndex++;
        }

        string format = unitIndex switch
        {
            0 => "0",
            1 => value >= 100 ? "0" : "0.#",
            _ => value >= 100 ? "0.#" : "0.##"
        };

        return $"{value.ToString(format, DisplayCulture)} {Units[unitIndex]}";
    }
}

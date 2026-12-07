using System.Text;

namespace HasberdLauncher.Core.Utilities;

/// <summary>
/// Generates deterministic, URL/JSON-safe lowercase slug identifiers for apps.json and sources.json.
/// </summary>
public static class IdGenerator
{
    public static string Slugify(string? text, string fallback = "app")
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return fallback;
        }

        var sb = new StringBuilder(text.Length);
        bool lastWasDash = false;

        foreach (char ch in text.Trim().ToLowerInvariant())
        {
            if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))
            {
                sb.Append(ch);
                lastWasDash = false;
            }
            else if (ch is ' ' or '-' or '_' or '.' or '/' or '\\' or '+')
            {
                if (ch == '+')
                {
                    sb.Append("plus");
                    lastWasDash = false;
                }
                else if (sb.Length > 0 && !lastWasDash)
                {
                    sb.Append('-');
                    lastWasDash = true;
                }
            }
            else
            {
                string? translit = TransliterateCyrillic(ch);
                if (translit is not null)
                {
                    sb.Append(translit);
                    lastWasDash = false;
                }
            }
        }

        string result = sb.ToString().Trim('-');
        return string.IsNullOrEmpty(result) ? fallback : result;
    }

    public static string EnsureUnique(string? preferredId, string fallbackSeed, ISet<string> existingIds)
    {
        string baseId = !string.IsNullOrWhiteSpace(preferredId)
            ? Slugify(preferredId, Slugify(fallbackSeed))
            : Slugify(fallbackSeed);

        if (existingIds.Add(baseId))
        {
            return baseId;
        }

        int suffix = 2;
        while (true)
        {
            string candidate = $"{baseId}-{suffix}";
            if (existingIds.Add(candidate))
            {
                return candidate;
            }

            suffix++;
        }
    }

    private static string? TransliterateCyrillic(char c) => c switch
    {
        'а' => "a", 'б' => "b", 'в' => "v", 'г' => "g", 'д' => "d",
        'е' or 'ё' => "e", 'ж' => "zh", 'з' => "z", 'и' or 'й' => "i",
        'к' => "k", 'л' => "l", 'м' => "m", 'н' => "n", 'о' => "o",
        'п' => "p", 'р' => "r", 'с' => "s", 'т' => "t", 'у' => "u",
        'ф' => "f", 'х' => "h", 'ц' => "ts", 'ч' => "ch", 'ш' => "sh",
        'щ' => "sch", 'ы' => "y", 'э' => "e", 'ю' => "yu", 'я' => "ya",
        _ => null
    };
}

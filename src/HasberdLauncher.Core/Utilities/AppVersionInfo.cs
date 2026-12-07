using System.Reflection;

namespace HasberdLauncher.Core.Utilities;

/// <summary>
/// Provides the canonical HASBERD TOOLKIT version loaded at runtime from assembly metadata
/// generated via Directory.Build.props (single source of truth).
/// </summary>
public static class AppVersionInfo
{
    private static readonly Lazy<string> LazySemanticVersion = new(ResolveSemanticVersion);

    /// <summary>Semantic version without leading 'v', e.g. "2.2.0".</summary>
    public static string Version => LazySemanticVersion.Value;

    /// <summary>Display version with leading 'v', e.g. "v2.2.0".</summary>
    public static string DisplayVersion => $"v{Version}";

    /// <summary>HTTP User-Agent string carrying the current toolkit version.</summary>
    public static string UserAgent => $"HASBERD-TOOLKIT/{Version} (Windows NT 10.0; Win64; x64)";

    private static string ResolveSemanticVersion()
    {
        Assembly asm = typeof(AppVersionInfo).Assembly;
        string? info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            int plus = info.IndexOf('+');
            string cleaned = (plus >= 0 ? info[..plus] : info).Trim();
            if (!string.IsNullOrWhiteSpace(cleaned))
            {
                return cleaned;
            }
        }

        Version? ver = typeof(AppVersionInfo).Assembly.GetName().Version;
        return ver is not null
            ? $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}"
            : "0.0.0";
    }
}

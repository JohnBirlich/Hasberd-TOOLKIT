using System.Windows.Media;

namespace HasberdLauncher.Services;

/// <summary>
/// Extracts original high-resolution Windows icons from EXE files using built-in Win32 APIs.
/// </summary>
public interface IIconExtractorService
{
    /// <summary>
    /// Asynchronously extracts (or retrieves from cache) a frozen WPF ImageSource for the given EXE path.
    /// Returns null if the file is missing or contains no extractable icon.
    /// </summary>
    Task<ImageSource?> ExtractIconAsync(string? fullExePath, int preferredSize = 48, CancellationToken cancellationToken = default);

    /// <summary>
    /// Clears cached icons so updated executables display fresh icons after refresh.
    /// </summary>
    void ClearCache();
}

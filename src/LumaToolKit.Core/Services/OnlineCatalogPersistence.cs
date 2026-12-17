using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Commits online imports without changing the in-memory catalog until both writes succeed.
/// A failed apps.json write compensates for the previous sources.json write.
/// </summary>
public static class OnlineCatalogPersistence
{
    public static bool TrySaveImport(
        IAppsConfigService appsService,
        ISourcesService sourcesService,
        string sourcesPath,
        AppsConfig nextApps,
        SourcesConfig? nextSources,
        out string? error)
    {
        if (nextSources is null)
        {
            if (appsService.Save(nextApps, out error)) return true;
            error = $"apps.json: {error}";
            return false;
        }

        byte[]? originalSources;
        try
        {
            originalSources = File.ReadAllBytes(sourcesPath);
        }
        catch (FileNotFoundException)
        {
            originalSources = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Не удалось прочитать исходный sources.json: {ex.Message}";
            return false;
        }

        if (!sourcesService.Save(nextSources, out error))
        {
            error = $"sources.json: {error}";
            return false;
        }

        if (appsService.Save(nextApps, out error)) return true;

        error = $"apps.json: {error}";
        try
        {
            if (originalSources is null)
                File.Delete(sourcesPath);
            else
                AtomicFileWriter.WriteAllBytes(sourcesPath, originalSources);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error += $" Не удалось восстановить исходный sources.json; файл мог измениться: {ex.Message}";
        }
        return false;
    }
}

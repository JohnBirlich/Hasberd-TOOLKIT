namespace HasberdLauncher.Core.Models;

/// <summary>
/// Represents an uncatalogued executable found during a manual passive scan of ../Programs/.
/// </summary>
public sealed record DiscoveredExecutable(
    string SuggestedName,
    string SuggestedDescription,
    string SuggestedCategory,
    string RelativePath,
    string FullPath,
    long FileSizeBytes);

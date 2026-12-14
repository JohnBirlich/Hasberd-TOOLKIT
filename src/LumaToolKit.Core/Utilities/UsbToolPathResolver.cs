namespace LumaToolKit.Core.Utilities;

/// <summary>Finds the optional portable Rufus and Ventoy tools without recursively scanning whole drives.</summary>
public static class UsbToolPathResolver
{
    public static (string? RufusPath, string? VentoyPath) Find(IEnumerable<string> programsRoots, string launcherRoot)
    {
        string? rufus = null;
        string? ventoy = null;
        foreach (string root in programsRoots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string rufusFolder = Path.Combine(root, "BootTools", "Rufus", "Portable");
            string ventoyFolder = Path.Combine(root, "BootTools", "Ventoy", "Portable");
            rufus ??= FirstExisting(
                Path.Combine(rufusFolder, "rufus.exe"),
                Path.Combine(root, "Utilities", "Rufus", "Portable", "rufus.exe"))
                ?? FirstMatching(rufusFolder, "rufus*.exe");
            ventoy ??= FirstExisting(
                Path.Combine(ventoyFolder, "Ventoy2Disk.exe"),
                Path.Combine(root, "Utilities", "Ventoy", "Portable", "Ventoy2Disk.exe"))
                ?? FirstMatching(ventoyFolder, "Ventoy2Disk*.exe");
        }

        rufus ??= FirstExisting(Path.Combine(launcherRoot, "Rufus", "rufus.exe"));
        ventoy ??= FirstExisting(
            Path.Combine(launcherRoot, "Ventoy", "Ventoy2Disk.exe"),
            Path.Combine(launcherRoot, "ventoy", "Ventoy2Disk.exe"));
        return (rufus, ventoy);
    }

    private static string? FirstExisting(params string[] paths) => paths.FirstOrDefault(path => File.Exists(path));

    private static string? FirstMatching(string folder, string pattern) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, pattern, SearchOption.TopDirectoryOnly).FirstOrDefault()
            : null;
}

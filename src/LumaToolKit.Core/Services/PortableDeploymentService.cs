namespace LumaToolKit.Core.Services;

public sealed record PortableDeploymentResult(bool IsSuccess, string? DestinationPath, string Message);

/// <summary>Copies a portable application tree to a new Desktop folder without overwriting existing data.</summary>
public static class PortableDeploymentService
{
    private static readonly char[] InvalidNameChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    public static PortableDeploymentResult Deploy(string portableSourceDirectory, string desktopDirectory, string applicationName)
    {
        if (string.IsNullOrWhiteSpace(portableSourceDirectory) || !Directory.Exists(portableSourceDirectory))
            return new(false, null, "Portable source folder was not found.");
        if (string.IsNullOrWhiteSpace(desktopDirectory))
            return new(false, null, "Desktop folder could not be determined.");

        string source = Path.GetFullPath(portableSourceDirectory);
        string desktop = Path.GetFullPath(desktopDirectory);
        string safeName = SanitizeName(applicationName);
        string staging = Path.Combine(desktop, $".luma-portable-{Guid.NewGuid():N}.tmp");
        string? destination = null;

        try
        {
            Directory.CreateDirectory(desktop);
            Directory.CreateDirectory(staging);
            CopyDirectoryContents(source, staging);

            for (int suffix = 1; ; suffix++)
            {
                string folderName = suffix == 1 ? safeName : $"{safeName} ({suffix})";
                string candidate = Path.Combine(desktop, folderName);
                if (Directory.Exists(candidate) || File.Exists(candidate)) continue;
                try
                {
                    Directory.Move(staging, candidate);
                    destination = candidate;
                    break;
                }
                catch (IOException) when (Directory.Exists(candidate) || File.Exists(candidate))
                {
                    // Another process created the name between the existence check and move; choose another.
                }
            }

            return new(true, destination, $"Portable files copied to {destination}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch { }
            return new(false, null, ex.Message);
        }
    }

    private static void CopyDirectoryContents(string source, string destination)
    {
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.TopDirectoryOnly))
        {
            var info = new FileInfo(file);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            string target = Path.Combine(destination, info.Name);
            File.Copy(file, target, overwrite: false);
            File.SetLastWriteTimeUtc(target, info.LastWriteTimeUtc);
        }

        foreach (string directory in Directory.EnumerateDirectories(source, "*", SearchOption.TopDirectoryOnly))
        {
            var info = new DirectoryInfo(directory);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            string target = Path.Combine(destination, info.Name);
            Directory.CreateDirectory(target);
            CopyDirectoryContents(directory, target);
            try { Directory.SetLastWriteTimeUtc(target, info.LastWriteTimeUtc); } catch { }
        }
    }

    private static string SanitizeName(string? applicationName)
    {
        string name = string.IsNullOrWhiteSpace(applicationName) ? "Portable App" : applicationName.Trim();
        name = new string(name.Select(character => char.IsControl(character) || InvalidNameChars.Contains(character) ? '_' : character).ToArray())
            .Trim().TrimEnd('.', ' ');
        if (string.IsNullOrWhiteSpace(name) || name is "." or "..") name = "Portable App";
        return name;
    }
}

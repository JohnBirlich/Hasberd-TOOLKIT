using System.Security;

namespace LumaToolKit.Core.Services;

public sealed record PortableDeploymentResult(bool IsSuccess, string? DestinationPath, string Message, string? DeployedExecutablePath = null);

/// <summary>Copies a portable application tree to a new Desktop folder without overwriting existing data.</summary>
public static class PortableDeploymentService
{
    private static readonly char[] InvalidNameChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    public static PortableDeploymentResult DeployExecutable(
        string portableSourceDirectory,
        string executablePath,
        string desktopDirectory,
        string applicationName)
    {
        if (string.IsNullOrWhiteSpace(portableSourceDirectory) || !Directory.Exists(portableSourceDirectory))
            return new(false, null, "Portable source folder was not found.");
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            return new(false, null, "Portable executable was not found.");

        string relativeExecutable;
        string executable;
        try
        {
            string source = Path.GetFullPath(portableSourceDirectory);
            executable = Path.GetFullPath(executablePath);
            relativeExecutable = Path.GetRelativePath(source, executable);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or SecurityException)
        {
            return new(false, null, ex.Message);
        }

        if (Path.IsPathRooted(relativeExecutable) || relativeExecutable == "." ||
            relativeExecutable == ".." ||
            relativeExecutable.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
            relativeExecutable.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal))
        {
            return new(false, null, "The executable must be inside its Portable source folder.");
        }

        try
        {
            if ((File.GetAttributes(executable) & FileAttributes.ReparsePoint) != 0)
                return new(false, null, "Portable executable links are not copied for safety.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
        {
            return new(false, null, ex.Message);
        }

        PortableDeploymentResult deployed = Deploy(portableSourceDirectory, desktopDirectory, applicationName);
        if (!deployed.IsSuccess || string.IsNullOrWhiteSpace(deployed.DestinationPath))
            return deployed;

        string deployedExecutable;
        try
        {
            deployedExecutable = Path.GetFullPath(Path.Combine(deployed.DestinationPath, relativeExecutable));
            if (!File.Exists(deployedExecutable))
            {
                try { Directory.Delete(deployed.DestinationPath, recursive: true); } catch { }
                return new(false, null, "The executable was not present in the copied Portable folder.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
        {
            try { Directory.Delete(deployed.DestinationPath, recursive: true); } catch { }
            return new(false, null, ex.Message);
        }

        return deployed with { DeployedExecutablePath = deployedExecutable };
    }

    public static PortableDeploymentResult Deploy(string portableSourceDirectory, string desktopDirectory, string applicationName)
    {
        if (string.IsNullOrWhiteSpace(portableSourceDirectory) || !Directory.Exists(portableSourceDirectory))
            return new(false, null, "Portable source folder was not found.");
        if (string.IsNullOrWhiteSpace(desktopDirectory))
            return new(false, null, "Desktop folder could not be determined.");

        string safeName = SanitizeName(applicationName);
        string? staging = null;
        string? destination = null;

        try
        {
            string source = Path.GetFullPath(portableSourceDirectory);
            string desktop = Path.GetFullPath(desktopDirectory);
            string stagingPath = Path.Combine(desktop, $".luma-portable-{Guid.NewGuid():N}.tmp");
            staging = stagingPath;
            Directory.CreateDirectory(desktop);
            Directory.CreateDirectory(stagingPath);
            CopyDirectoryContents(source, stagingPath);

            for (int suffix = 1; ; suffix++)
            {
                string folderName = suffix == 1 ? safeName : $"{safeName} ({suffix})";
                string candidate = Path.Combine(desktop, folderName);
                if (Directory.Exists(candidate) || File.Exists(candidate)) continue;
                try
                {
                    Directory.Move(stagingPath, candidate);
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
        {
            try { if (staging is not null && Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch { }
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

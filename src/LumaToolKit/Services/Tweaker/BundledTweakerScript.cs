using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace LumaToolKit.Services.Tweaker;

internal static class BundledTweakerScript
{
    internal const string AlternateName = "Win10Tweaker.Bundled.cmd";

    internal static byte[] Read()
    {
        var assembly = typeof(BundledTweakerScript).Assembly;
        string? resource = assembly.GetManifestResourceNames()
            .SingleOrDefault(name => name.EndsWith(".Defaults.Win10Tweaker.cmd", StringComparison.Ordinal));
        using var source = resource is null ? null : assembly.GetManifestResourceStream(resource);
        if (source is null)
            throw new InvalidOperationException("Встроенный Win10Tweaker.cmd не найден.");
        using var bytes = new MemoryStream();
        source.CopyTo(bytes);
        return bytes.ToArray();
    }

    internal static string Deploy(string directory, string fileName)
    {
        byte[] content = Read();
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }

            foreach (string candidate in new[] { fileName, AlternateName })
            {
                string target = Path.Combine(directory, candidate);
                try
                {
                    File.Move(temporary, target, overwrite: false);
                    return target;
                }
                catch (IOException) when (File.Exists(target))
                {
                    using var existing = File.OpenRead(target);
                    if (existing.Length != content.Length)
                        continue;
                    byte[] current = new byte[content.Length];
                    existing.ReadExactly(current);
                    if (current.AsSpan().SequenceEqual(content))
                        return target;
                }
            }

            throw new IOException("Обе копии в Scripts/ уже существуют и отличаются от встроенной. Файлы не изменены.");
        }
        finally
        {
            TryDelete(() => File.Delete(temporary));
        }
    }

    internal static async Task<int> RunAsync(Action onStarted)
    {
        byte[] content = Read();
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local))
            throw new IOException("Локальная папка пользователя недоступна.");
        string directory = Directory.CreateDirectory(Path.Combine(local, "LumaTweaker-" + Guid.NewGuid().ToString("N"))).FullName;
        string path = Path.Combine(directory, "Win10Tweaker.cmd");

        try
        {
            using (var writer = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                writer.Write(content);
                writer.Flush(flushToDisk: true);
            }

            using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            byte[] staged = new byte[content.Length];
            if (locked.Length != content.Length)
                throw new IOException("Локальная копия скрипта отличается от встроенной.");
            locked.ReadExactly(staged);
            if (!staged.AsSpan().SequenceEqual(content))
                throw new IOException("Локальная копия скрипта отличается от встроенной.");

            string encodedPath = Convert.ToBase64String(Encoding.Unicode.GetBytes(path));
            using var caller = WindowsIdentity.GetCurrent();
            string sid = caller.User?.Value ?? throw new InvalidOperationException("Не удалось определить пользователя Windows.");
            string hash = Convert.ToHexString(SHA256.HashData(content));
            string command = "$ErrorActionPreference='Stop';try{" +
                "$f=[Text.Encoding]::Unicode.GetString([Convert]::FromBase64String('" + encodedPath + "'));" +
                "if([Security.Principal.WindowsIdentity]::GetCurrent().User.Value -cne '" + sid + "'){throw 'Use the same Windows account when elevating.'};" +
                "$b=[IO.File]::ReadAllBytes($f);$sha=[Security.Cryptography.SHA256]::Create();" +
                "try{$h=[BitConverter]::ToString($sha.ComputeHash($b)).Replace('-','')}finally{$sha.Dispose()};" +
                "if($h -cne '" + hash + "'){throw 'Bundled Win10Tweaker integrity check failed.'};" +
                "& ([ScriptBlock]::Create([Text.Encoding]::UTF8.GetString($b)));" +
                "}catch{Write-Host $_ -ForegroundColor Red;Read-Host 'Enter' | Out-Null;exit 1}";
            string encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(system, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoLogo -NoProfile -EncodedCommand " + encodedCommand,
                WorkingDirectory = system,
                UseShellExecute = true,
                Verb = "runas"
            };

            using Process process = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить PowerShell.");
            onStarted();
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        finally
        {
            TryDelete(() => File.Delete(path));
            TryDelete(() => Directory.Delete(directory));
        }
    }

    private static void TryDelete(Action delete)
    {
        try { delete(); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

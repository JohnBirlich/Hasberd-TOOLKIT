using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LumaToolKit.Core.Services;

public sealed class VerifiedTweakerJournal<T> where T : class
{
    private readonly string _path;
    private readonly string _owner;
    private readonly string _directory;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public VerifiedTweakerJournal(string path, string owner)
    {
        _path = path;
        _owner = owner;
        _directory = Path.GetDirectoryName(path) ?? throw new ArgumentException("Missing journal directory.", nameof(path));
    }

    public sealed record Document(int Version, string Owner, List<T> Entries);

    public FileStream Acquire()
    {
        Directory.CreateDirectory(_directory);
        return new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public List<T> Read()
    {
        try
        {
            return Decode(File.ReadAllBytes(_path));
        }
        catch (FileNotFoundException)
        {
            return [];
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
    }

    public void Write(List<T> entries)
    {
        byte[] expected = JsonSerializer.SerializeToUtf8Bytes(new Document(2, _owner, entries), Options);
        string temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(expected);
                stream.Flush(flushToDisk: true);
            }
            VerifyBytes(temporary, expected);
            if (OperatingSystem.IsWindows())
            {
                const uint replaceExisting = 0x1, writeThrough = 0x8;
                if (!TweakerJournalWindows.MoveFileEx(temporary, _path, replaceExisting | writeThrough))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            else File.Move(temporary, _path, overwrite: true);
            VerifyBytes(_path, expected);
        }
        finally
        {
            try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public void Apply(List<T> existing, T snapshot, Action mutate)
    {
        Write([.. existing, snapshot]);
        mutate();
    }

    public void Restore(List<T> existing, T snapshot, Action restoreAndVerify)
    {
        restoreAndVerify();
        Write(existing.Where(entry => !ReferenceEquals(entry, snapshot)).ToList());
    }

    private List<T> Decode(byte[] bytes)
    {
        var document = JsonSerializer.Deserialize<Document>(bytes, Options);
        if (document is null || document.Version != 2 || !string.Equals(document.Owner, _owner, StringComparison.Ordinal) ||
            document.Entries is null || document.Entries.Any(entry => entry is null))
            throw new InvalidDataException("Снимок повреждён либо принадлежит другому ПК или пользователю.");
        return document.Entries;
    }

    private void VerifyBytes(string path, byte[] expected)
    {
        byte[] actual = File.ReadAllBytes(path);
        if (!actual.AsSpan().SequenceEqual(expected))
            throw new IOException("Не удалось проверить сохранённый снимок.");
        Decode(actual);
    }
}

internal static class TweakerJournalWindows
{
    [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool MoveFileEx(string existingPath, string newPath, uint flags);
}

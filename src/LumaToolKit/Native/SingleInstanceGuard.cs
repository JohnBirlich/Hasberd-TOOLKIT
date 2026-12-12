using System.Security.Cryptography;
using System.Text;

namespace LumaToolKit.Native;

/// <summary>
/// Ensures only one launcher instance runs from the same USB folder at a time.
/// Re-launching Luma-ToolKit.exe from the same drive brings the existing (or tray-hidden) window to front.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private readonly Mutex _mutex;
    private readonly bool _isPrimary;
    private bool _disposed;

    public SingleInstanceGuard(string baseDirectory)
    {
        string hash = ComputeShortHash(baseDirectory.Trim().ToUpperInvariant());
        string mutexName = $@"Local\Luma-ToolKit_TOOLKIT_MUTEX_{hash}";
        string messageName = $"Luma-ToolKit_TOOLKIT_RESTORE_{hash}";

        RestoreMessageId = NativeMethods.RegisterWindowMessageW(messageName);
        _mutex = new Mutex(initiallyOwned: true, name: mutexName, out _isPrimary);
    }

    public bool IsPrimaryInstance => _isPrimary;
    public uint RestoreMessageId { get; }

    public void SignalExistingInstanceToRestore()
    {
        if (RestoreMessageId != 0)
        {
            NativeMethods.PostMessageW(
                NativeMethods.HWND_BROADCAST,
                RestoreMessageId,
                IntPtr.Zero,
                IntPtr.Zero);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_isPrimary)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Mutex may have been released from a different thread during shutdown.
            }
        }

        _mutex.Dispose();
    }

    private static string ComputeShortHash(string input)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes.AsSpan(0, 8));
    }
}

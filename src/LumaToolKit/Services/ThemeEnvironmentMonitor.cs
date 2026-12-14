using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using LumaToolKit.Core.Services;

namespace LumaToolKit.Services;

/// <summary>
/// Watches the per-user Personalize registry key so MacOSAuto can follow appearance
/// changes without polling or changing the persisted theme identifier.
/// </summary>
public sealed class ThemeEnvironmentMonitor : IDisposable
{
    private const string PersonalizePath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private readonly ILoggerService? _logger;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _watchTask;
    private bool _disposed;

    private enum RegistryNotifyFilter : uint
    {
        LastSet = 0x00000004
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern int RegNotifyChangeKeyValue(
        SafeRegistryHandle hKey,
        [MarshalAs(UnmanagedType.Bool)] bool watchSubtree,
        RegistryNotifyFilter notifyFilter,
        SafeWaitHandle hEvent,
        [MarshalAs(UnmanagedType.Bool)] bool asynchronous);

    public ThemeEnvironmentMonitor(ILoggerService? logger)
    {
        _logger = logger;
        if (OperatingSystem.IsWindows())
        {
            CancellationToken cancellationToken = _stop.Token;
            _watchTask = Task.Run(() => WatchRegistry(cancellationToken));
        }
        else
        {
            _watchTask = Task.CompletedTask;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stop.Cancel();
        try { _watchTask.Wait(TimeSpan.FromSeconds(2)); }
        catch (AggregateException) { }
        _stop.Dispose();
    }

    private void WatchRegistry(CancellationToken cancellationToken)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizePath, writable: false);
            if (key is null)
            {
                _logger?.Warn("Theme", "Не удалось открыть системный раздел Personalize для отслеживания MacOSAuto; будет использован светлый fallback при недоступном параметре.");
                return;
            }

            using var changed = new AutoResetEvent(false);
            WaitHandle[] waitHandles = [changed, cancellationToken.WaitHandle];
            while (!cancellationToken.IsCancellationRequested)
            {
                int result = RegNotifyChangeKeyValue(key.Handle, watchSubtree: false,
                    notifyFilter: RegistryNotifyFilter.LastSet,
                    hEvent: changed.SafeWaitHandle, asynchronous: true);
                if (result != 0)
                {
                    _logger?.Warn("Theme", $"Не удалось подписаться на изменения системного оформления Windows (Win32 {result}); MacOSAuto останется на последнем применённом варианте.");
                    return;
                }

                int signaled = WaitHandle.WaitAny(waitHandles);
                if (signaled == 1 || cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                if (ThemeService.IsAutoSelected)
                {
                    ThemeService.RefreshAutoAppearance();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown while waiting for the registry notification.
        }
        catch (Exception ex)
        {
            _logger?.Error("Theme", "Ошибка наблюдения за системным оформлением Windows для MacOSAuto.", ex);
        }
    }
}

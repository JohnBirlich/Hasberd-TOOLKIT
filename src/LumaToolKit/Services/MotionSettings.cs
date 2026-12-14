using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using LumaToolKit.Core.Services;

namespace LumaToolKit.Services;

/// <summary>
/// App-wide view of the Windows client-area animation preference. It is deliberately
/// independent of the selected palette so Reduce Motion applies to every theme.
/// </summary>
public sealed class MotionSettings : DependencyObject
{
    public static MotionSettings Current { get; } = new();

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.Register(
        nameof(IsEnabled), typeof(bool), typeof(MotionSettings), new PropertyMetadata(false));

    private static readonly object SyncRoot = new();
    private static ILoggerService? _logger;
    private static bool _isListening;
    private bool _hasObservedSystemValue;

    private MotionSettings() { }

    /// <summary>True when Windows permits existing restrained decorative motion.</summary>
    public bool IsEnabled
    {
        get => (bool)GetValue(IsEnabledProperty);
        private set => SetValue(IsEnabledProperty, value);
    }

    /// <summary>Read once at app startup, then follow WPF's system-parameter notifications.</summary>
    public static void Initialize(ILoggerService? logger)
    {
        lock (SyncRoot)
        {
            _logger = logger;
            if (!_isListening)
            {
                SystemParameters.StaticPropertyChanged += OnStaticPropertyChanged;
                _isListening = true;
            }
        }

        ReadAndApply("startup");
    }

    /// <summary>Release the static WPF event subscription when the application exits.</summary>
    public static void Shutdown()
    {
        lock (SyncRoot)
        {
            if (_isListening)
            {
                SystemParameters.StaticPropertyChanged -= OnStaticPropertyChanged;
                _isListening = false;
            }

            _logger = null;
        }
    }

    private static void OnStaticPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        string? propertyName = e.PropertyName;
        if (!string.IsNullOrEmpty(propertyName) &&
            !string.Equals(propertyName, nameof(SystemParameters.ClientAreaAnimation), StringComparison.Ordinal))
        {
            return;
        }

        ReadAndApply(string.IsNullOrEmpty(propertyName) ? "general system-parameter notification" : propertyName);
    }

    private static void ReadAndApply(string reason)
    {
        Application? app = Application.Current;
        Dispatcher? dispatcher = app?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
            _logger?.Warn("Motion", "UI Dispatcher недоступен; системное состояние анимации не обновлено.");
            return;
        }

        void ReadOnUiThread()
        {
            try
            {
                bool enabled = SystemParameters.ClientAreaAnimation;
                Current.SetMotionEnabled(enabled, reason);
            }
            catch (Exception ex)
            {
                // Fail closed: no decorative movement if the system preference cannot be read.
                Current.SetMotionEnabled(false, reason);
                _logger?.Error("Motion", "Не удалось прочитать SystemParameters.ClientAreaAnimation; декоративная анимация отключена.", ex);
            }
        }

        if (dispatcher.CheckAccess())
        {
            ReadOnUiThread();
        }
        else
        {
            try
            {
                dispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(ReadOnUiThread));
            }
            catch (Exception ex)
            {
                _logger?.Error("Motion", "Не удалось обновить Reduce Motion через UI Dispatcher; текущая настройка сохраняется до следующего системного уведомления.", ex);
            }
        }
    }

    private void SetMotionEnabled(bool enabled, string reason)
    {
        bool changed = IsEnabled != enabled;
        bool firstObservation = !_hasObservedSystemValue;
        _hasObservedSystemValue = true;
        IsEnabled = enabled;
        if (changed || firstObservation)
        {
            _logger?.Info("Motion", enabled
                ? $"Системные анимации содержимого окон разрешены ({reason}); существующие сдержанные переходы доступны."
                : $"Reduce Motion включён ({reason}); декоративные анимации отключены во всех темах.");
        }
    }
}

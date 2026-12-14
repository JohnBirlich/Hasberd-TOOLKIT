using System.Diagnostics;
using System.Windows.Input;

namespace LumaToolKit.ViewModels;

/// <summary>
/// Synchronous parameterless ICommand implementation.
/// </summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canExecute is null || _canExecute();

    public void Execute(object? parameter) => _execute();

    public static void RaiseCanExecuteChanged() => CommandManager.InvalidateRequerySuggested();
}

/// <summary>
/// Synchronous strongly-typed parameterized ICommand implementation.
/// </summary>
public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    private readonly Predicate<T?>? _canExecute;

    public RelayCommand(Action<T?> execute, Predicate<T?>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter)
    {
        if (_canExecute is null)
        {
            return true;
        }

        return parameter is T typed ? _canExecute(typed) : _canExecute(default);
    }

    public void Execute(object? parameter)
    {
        if (parameter is T typed)
        {
            _execute(typed);
        }
        else
        {
            _execute(default);
        }
    }
}

/// <summary>
/// Async ICommand implementation guarding against accidental double-execution.
/// </summary>
public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<Task> _execute;
    private readonly Func<bool>? _canExecute;
    private readonly Action<Exception>? _onError;
    private bool _isExecuting;

    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null, Action<Exception>? onError = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
        _onError = onError;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => !_isExecuting && (_canExecute is null || _canExecute());

    public async void Execute(object? parameter)
    {
        try
        {
            if (!CanExecute(parameter))
            {
                return;
            }

            _isExecuting = true;
            CommandManager.InvalidateRequerySuggested();
            await _execute();
        }
        catch (Exception ex)
        {
            ReportExecutionFailure(ex);
        }
        finally
        {
            if (_isExecuting)
            {
                _isExecuting = false;
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private void ReportExecutionFailure(Exception exception)
    {
        if (_onError is null)
        {
            Trace.TraceError("Unhandled asynchronous command exception: {0}", exception);
            return;
        }

        try
        {
            _onError(exception);
        }
        catch (Exception handlerException)
        {
            Trace.TraceError("Async command error handler failed: {0}; original exception: {1}", handlerException, exception);
        }
    }
}

/// <summary>
/// Strongly-typed parameterized Async ICommand preventing concurrent re-entry.
/// </summary>
public sealed class AsyncRelayCommand<T> : ICommand
{
    private readonly Func<T?, Task> _execute;
    private readonly Predicate<T?>? _canExecute;
    private readonly Action<Exception>? _onError;
    private bool _isExecuting;

    public AsyncRelayCommand(Func<T?, Task> execute, Predicate<T?>? canExecute = null, Action<Exception>? onError = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
        _onError = onError;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter)
    {
        if (_isExecuting) return false;
        if (_canExecute is null) return true;
        return parameter is T typed ? _canExecute(typed) : _canExecute(default);
    }

    public async void Execute(object? parameter)
    {
        try
        {
            if (!CanExecute(parameter))
            {
                return;
            }

            _isExecuting = true;
            CommandManager.InvalidateRequerySuggested();
            T? arg = parameter is T typed ? typed : default;
            await _execute(arg);
        }
        catch (Exception ex)
        {
            ReportExecutionFailure(ex);
        }
        finally
        {
            if (_isExecuting)
            {
                _isExecuting = false;
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private void ReportExecutionFailure(Exception exception)
    {
        if (_onError is null)
        {
            Trace.TraceError("Unhandled asynchronous command exception: {0}", exception);
            return;
        }

        try
        {
            _onError(exception);
        }
        catch (Exception handlerException)
        {
            Trace.TraceError("Async command error handler failed: {0}; original exception: {1}", handlerException, exception);
        }
    }
}

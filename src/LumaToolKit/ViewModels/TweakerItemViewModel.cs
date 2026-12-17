using System.Windows.Input;
using System.Windows.Media;
using LumaToolKit.Core.Models;

namespace LumaToolKit.ViewModels;

public sealed class TweakerItemViewModel : ObservableObject
{
    private readonly Func<TweakerItemViewModel, Task> _apply;
    private readonly Func<TweakerItemViewModel, Task> _restore;
    private bool? _isApplied;
    private bool _isAvailable;
    private string _statusDetail = "Не проверено";
    private bool _isBusy;
    private bool _hasSnapshot;

    public TweakerItemViewModel(TweakerDefinition definition, Func<TweakerItemViewModel, Task> apply, Func<TweakerItemViewModel, Task> restore)
    {
        Definition = definition;
        _apply = apply;
        _restore = restore;
        ApplyCommand = new AsyncRelayCommand(() => _apply(this), () => CanApply);
        RestoreCommand = new AsyncRelayCommand(() => _restore(this), () => CanRestore);
    }

    public TweakerDefinition Definition { get; }

    public string Id => Definition.Id;
    public string Name => Definition.Name;
    public string Hint => Definition.Hint;
    public string CategoryId => Definition.CategoryId;
    public TweakerProfileScope Scope => Definition.Scope;
    public TweakerDangerLevel DangerLevel => Definition.DangerLevel;
    public bool IsDangerous => Definition.DangerLevel == TweakerDangerLevel.Dangerous;
    public bool RequiresRestart => Definition.RequiresRestart;
    public bool BulkApply => Definition.BulkApply;
    public string ScopeLabel => Scope == TweakerProfileScope.Common ? "Общий" : "Продвинутый";
    public string RestartLabel => RequiresRestart ? "требует перезагрузку" : string.Empty;
    public string MetaLabel
    {
        get
        {
            var parts = new List<string>();
            parts.Add(ScopeLabel);
            if (RequiresRestart) parts.Add("перезагрузка");
            if (!BulkApply) parts.Add("только вручную");
            return string.Join(" · ", parts);
        }
    }

    public bool? IsApplied
    {
        get => _isApplied;
        private set
        {
            if (SetProperty(ref _isApplied, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusColor));
                OnPropertyChanged(nameof(StatusBackground));
                OnPropertyChanged(nameof(CanApply));
                OnPropertyChanged(nameof(CanRestore));
                RaiseCommandStateChanged();
            }
        }
    }

    public bool IsAvailable
    {
        get => _isAvailable;
        private set
        {
            if (SetProperty(ref _isAvailable, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusColor));
                OnPropertyChanged(nameof(StatusBackground));
                OnPropertyChanged(nameof(CanApply));
                OnPropertyChanged(nameof(CanRestore));
                RaiseCommandStateChanged();
            }
        }
    }

    public string StatusDetail
    {
        get => _statusDetail;
        private set
        {
            if (SetProperty(ref _statusDetail, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusColor));
                OnPropertyChanged(nameof(StatusBackground));
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CanApply));
                OnPropertyChanged(nameof(CanRestore));
                RaiseCommandStateChanged();
            }
        }
    }

    public bool CanApply => !IsBusy && IsAvailable && IsApplied != true;
    public bool CanRestore => !IsBusy && _hasSnapshot;

    public string StatusText => StatusDetail;

    public Brush StatusColor => IsApplied switch
    {
        true => (Brush)new BrushConverter().ConvertFromString("#6EE7A0")!,
        false => (Brush)new BrushConverter().ConvertFromString("#94A3B8")!,
        null when !IsAvailable => (Brush)new BrushConverter().ConvertFromString("#FCA5A5")!,
        _ => (Brush)new BrushConverter().ConvertFromString("#FCD34D")!
    };

    public Brush StatusBackground => IsApplied switch
    {
        true => (Brush)new BrushConverter().ConvertFromString("#1A2E7D5A")!,
        false => (Brush)new BrushConverter().ConvertFromString("#1A64748B")!,
        null when !IsAvailable => (Brush)new BrushConverter().ConvertFromString("#1AE05252")!,
        _ => (Brush)new BrushConverter().ConvertFromString("#1AF59E0B")!
    };

    public ICommand ApplyCommand { get; }
    public ICommand RestoreCommand { get; }

    public void UpdateState(TweakerState state)
    {
        IsApplied = state.IsApplied;
        IsAvailable = state.IsAvailable;
        if (_hasSnapshot != state.HasSnapshot)
        {
            _hasSnapshot = state.HasSnapshot;
            OnPropertyChanged(nameof(CanRestore));
            RaiseCommandStateChanged();
        }
        StatusDetail = !string.IsNullOrWhiteSpace(state.ErrorMessage) && !state.IsAvailable
            ? $"{state.StatusText}: {state.ErrorMessage}"
            : state.IsApplied == true && !state.HasSnapshot
                ? $"{state.StatusText} · нет снимка для отката"
                : state.StatusText;
    }

    private static void RaiseCommandStateChanged() => RelayCommand.RaiseCanExecuteChanged();
}

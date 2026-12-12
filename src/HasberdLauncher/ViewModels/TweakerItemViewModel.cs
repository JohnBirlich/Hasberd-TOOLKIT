using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HasberdLauncher.Core.Models;

namespace HasberdLauncher.ViewModels;

public sealed partial class TweakerItemViewModel : ObservableObject
{
    private readonly Func<TweakerItemViewModel, Task> _apply;
    private readonly Func<TweakerItemViewModel, Task> _restore;

    public TweakerItemViewModel(TweakerDefinition definition, Func<TweakerItemViewModel, Task> apply, Func<TweakerItemViewModel, Task> restore)
    {
        Definition = definition;
        _apply = apply;
        _restore = restore;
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
    public string RestartLabel => RequiresRestart ? "требует перезагрузку" : "";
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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(StatusColor))]
    [NotifyPropertyChangedFor(nameof(StatusBackground))]
    [NotifyPropertyChangedFor(nameof(CanApply))]
    [NotifyPropertyChangedFor(nameof(CanRestore))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    private bool? _isApplied;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(StatusColor))]
    [NotifyPropertyChangedFor(nameof(StatusBackground))]
    [NotifyPropertyChangedFor(nameof(CanApply))]
    [NotifyPropertyChangedFor(nameof(CanRestore))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    private bool _isAvailable = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(StatusColor))]
    [NotifyPropertyChangedFor(nameof(StatusBackground))]
    private string _statusDetail = "Не проверено";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply))]
    [NotifyPropertyChangedFor(nameof(CanRestore))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    private bool _isBusy;

    public bool CanApply => !IsBusy && IsAvailable && IsApplied != true;
    public bool CanRestore => !IsBusy && IsAvailable && IsApplied != false;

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

    public void UpdateState(TweakerState state)
    {
        IsApplied = state.IsApplied;
        IsAvailable = state.IsAvailable;
        StatusDetail = state.StatusText;
        if (!string.IsNullOrWhiteSpace(state.ErrorMessage) && !state.IsAvailable)
        {
            StatusDetail = $"{state.StatusText}: {state.ErrorMessage}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplyAsync() => _apply(this);

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private Task RestoreAsync() => _restore(this);
}

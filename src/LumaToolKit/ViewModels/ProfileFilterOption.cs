using LumaToolKit.Core;
using LumaToolKit.Services;

namespace LumaToolKit.ViewModels;

public sealed class ProfileFilterOption : ObservableObject
{
    private bool _isSelected;
    private readonly string _displayName;

    public ProfileFilterOption(string key, string displayName, bool isAll = false)
    {
        Key = key ?? string.Empty;
        _displayName = displayName ?? string.Empty;
        IsAll = isAll;
    }

    public string Key { get; }
    public string DisplayName => LocalizationService.Translate(_displayName);
    public bool IsAll { get; }

    public void RefreshLocalizedProperties() => OnPropertyChanged(nameof(DisplayName));

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

using LumaToolKit.Core;

namespace LumaToolKit.ViewModels;

public sealed class ProfileFilterOption : ObservableObject
{
    private bool _isSelected;

    public ProfileFilterOption(string key, string displayName, bool isAll = false)
    {
        Key = key ?? string.Empty;
        DisplayName = displayName ?? string.Empty;
        IsAll = isAll;
    }

    public string Key { get; }
    public string DisplayName { get; }
    public bool IsAll { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

using LumaToolKit.Core.Models;
using LumaToolKit.Services;

namespace LumaToolKit.ViewModels;

/// <summary>
/// Represents a category item rendered in the left navigation sidebar.
/// </summary>
public sealed class CategoryItemViewModel : ObservableObject
{
    private int _count;
    private int _missingCount;
    private bool _isSelected;

    public CategoryItemViewModel(CategoryDefinition definition)
    {
        Definition = definition;
    }

    public CategoryDefinition Definition { get; }
    public string Key => Definition.Key;
    public string DisplayName => LocalizationService.Translate(Definition.DisplayName);
    public string AccentHex => Definition.AccentHex;
    public string BadgeBackgroundHex => Definition.BadgeBackgroundHex;
    public string IconKey => Definition.IconKey;
    public bool IsAll => Definition.Category == AppCategory.All;

    public void RefreshLocalizedProperties() => OnPropertyChanged(nameof(DisplayName));

    public int Count
    {
        get => _count;
        set => SetProperty(ref _count, value);
    }

    public int MissingCount
    {
        get => _missingCount;
        set
        {
            if (SetProperty(ref _missingCount, value))
            {
                OnPropertyChanged(nameof(HasMissing));
            }
        }
    }

    public bool HasMissing => MissingCount > 0;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

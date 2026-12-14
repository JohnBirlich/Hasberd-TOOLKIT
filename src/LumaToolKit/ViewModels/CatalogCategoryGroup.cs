using System.Collections.ObjectModel;

namespace LumaToolKit.ViewModels;

public sealed class CatalogCategoryGroup
{
    public CatalogCategoryGroup(string key, string displayName, string iconKey, string accentHex)
    {
        Key = key;
        DisplayName = displayName;
        IconKey = iconKey;
        AccentHex = accentHex;
        Apps = [];
    }

    public string Key { get; }
    public string DisplayName { get; }
    public string IconKey { get; }
    public string AccentHex { get; }
    public ObservableCollection<AppCardViewModel> Apps { get; }
    public int Count => Apps.Count;
}

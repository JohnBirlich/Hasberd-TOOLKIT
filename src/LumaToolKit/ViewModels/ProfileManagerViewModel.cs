using System.Collections.ObjectModel;
using LumaToolKit.Core;
using LumaToolKit.Core.Models;

namespace LumaToolKit.ViewModels;

public sealed class ProfileManagerItem : ObservableObject
{
    private string _name;
    private string _description;
    private bool _isDefault;

    public ProfileManagerItem(string key, string name, string description, bool isDefault, bool isBuiltIn, IReadOnlyList<string>? recommendedAppIds = null)
    {
        Key = key;
        OriginalKey = key;
        _name = name;
        _description = description;
        _isDefault = isDefault;
        IsBuiltIn = isBuiltIn;
        RecommendedAppIds = recommendedAppIds?.ToList() ?? [];
    }

    public string Key { get; set; }
    public string OriginalKey { get; }
    public bool IsBuiltIn { get; }
    public List<string> RecommendedAppIds { get; }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    public bool IsDefault
    {
        get => _isDefault;
        set => SetProperty(ref _isDefault, value);
    }
}

public sealed class ProfileManagerViewModel : ObservableObject
{
    private string _newProfileName = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _hasStatus;
    private ProfileManagerItem? _selectedProfile;

    public ProfileManagerViewModel(ProfilesConfig config)
    {
        foreach (var p in config.Profiles)
        {
            bool builtIn = string.Equals(p.Key, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(p.Key, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase);
            Profiles.Add(new ProfileManagerItem(
                p.Key,
                p.DisplayName,
                p.Description,
                string.Equals(config.DefaultProfile, p.Key, StringComparison.OrdinalIgnoreCase),
                builtIn,
                p.RecommendedAppIds));
        }

        if (Profiles.Count == 0)
        {
            Profiles.Add(new ProfileManagerItem(ProfileKeys.Basic, "Базовый", "Базовый профиль", true, true));
            Profiles.Add(new ProfileManagerItem(ProfileKeys.Advanced, "Продвинутый", "Расширенный профиль", false, true));
        }

        AddProfileCommand = new RelayCommand(AddProfile);
        RemoveSelectedCommand = new RelayCommand(RemoveSelected, () => SelectedProfile is not null && Profiles.Count > 1);
        SetDefaultCommand = new RelayCommand(SetDefault, () => SelectedProfile is not null);
        MoveUpCommand = new RelayCommand(MoveUp, () => SelectedProfile is not null && Profiles.IndexOf(SelectedProfile) > 0);
        MoveDownCommand = new RelayCommand(MoveDown, () => SelectedProfile is not null && Profiles.IndexOf(SelectedProfile) >= 0 && Profiles.IndexOf(SelectedProfile) < Profiles.Count - 1);
    }

    public ObservableCollection<ProfileManagerItem> Profiles { get; } = [];

    public ProfileManagerItem? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (SetProperty(ref _selectedProfile, value))
            {
                RemoveSelectedCommand.RaiseCanExecuteChanged();
                SetDefaultCommand.RaiseCanExecuteChanged();
                MoveUpCommand.RaiseCanExecuteChanged();
                MoveDownCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string NewProfileName
    {
        get => _newProfileName;
        set => SetProperty(ref _newProfileName, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (SetProperty(ref _statusMessage, value))
            {
                HasStatus = !string.IsNullOrWhiteSpace(value);
            }
        }
    }

    public bool HasStatus
    {
        get => _hasStatus;
        private set => SetProperty(ref _hasStatus, value);
    }

    public RelayCommand AddProfileCommand { get; }
    public RelayCommand RemoveSelectedCommand { get; }
    public RelayCommand SetDefaultCommand { get; }
    public RelayCommand MoveUpCommand { get; }
    public RelayCommand MoveDownCommand { get; }

    private void AddProfile()
    {
        string name = (NewProfileName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            StatusMessage = "Введите название профиля.";
            return;
        }

        string key = MakeUniqueKey(name);
        var item = new ProfileManagerItem(key, name, $"Профиль «{name}»", isDefault: Profiles.Count == 0, isBuiltIn: false);
        Profiles.Add(item);
        SelectedProfile = item;
        NewProfileName = string.Empty;
        StatusMessage = $"Профиль «{name}» добавлен. Теги приложений можно настроить в карточке приложения.";
    }

    private void RemoveSelected()
    {
        if (SelectedProfile is null) return;
        if (Profiles.Count <= 1)
        {
            StatusMessage = "Должен остаться хотя бы один профиль.";
            return;
        }

        var toRemove = SelectedProfile;
        bool wasDefault = toRemove.IsDefault;
        int idx = Profiles.IndexOf(toRemove);
        Profiles.Remove(toRemove);
        if (wasDefault && Profiles.Count > 0)
        {
            Profiles[0].IsDefault = true;
        }
        SelectedProfile = Profiles.Count > 0 ? Profiles[Math.Clamp(idx, 0, Profiles.Count - 1)] : null;
        StatusMessage = $"Профиль «{toRemove.Name}» удалён. Файлы программ не затронуты.";
    }

    private void SetDefault()
    {
        if (SelectedProfile is null) return;
        foreach (var p in Profiles) p.IsDefault = false;
        SelectedProfile.IsDefault = true;
        StatusMessage = $"Профиль по умолчанию: «{SelectedProfile.Name}».";
    }

    private void MoveUp()
    {
        if (SelectedProfile is null) return;
        int idx = Profiles.IndexOf(SelectedProfile);
        if (idx <= 0) return;
        Profiles.Move(idx, idx - 1);
        MoveUpCommand.RaiseCanExecuteChanged();
        MoveDownCommand.RaiseCanExecuteChanged();
    }

    private void MoveDown()
    {
        if (SelectedProfile is null) return;
        int idx = Profiles.IndexOf(SelectedProfile);
        if (idx < 0 || idx >= Profiles.Count - 1) return;
        Profiles.Move(idx, idx + 1);
        MoveUpCommand.RaiseCanExecuteChanged();
        MoveDownCommand.RaiseCanExecuteChanged();
    }

    public bool TryBuildResult(out ProfilesConfig config, out string error)
    {
        error = string.Empty;
        if (Profiles.Count == 0)
        {
            error = "Нужен хотя бы один профиль.";
            config = new ProfilesConfig();
            return false;
        }

        var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<UserProfileDefinition>();

        foreach (var p in Profiles)
        {
            string name = (p.Name ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                error = "У каждого профиля должно быть название.";
                config = new ProfilesConfig();
                return false;
            }

            string keySource = !string.IsNullOrWhiteSpace(p.OriginalKey) ? p.OriginalKey : p.Key;
            string key = SanitizeKey(string.IsNullOrWhiteSpace(keySource) ? name : keySource);
            if (string.IsNullOrWhiteSpace(key)) key = "profile";
            if (string.Equals(p.OriginalKey, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase)) key = ProfileKeys.Basic;
            if (string.Equals(p.OriginalKey, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase)) key = ProfileKeys.Advanced;

            string baseKey = key;
            int n = 2;
            while (!usedKeys.Add(key))
            {
                key = $"{baseKey}-{n++}";
            }

            list.Add(new UserProfileDefinition
            {
                Key = key,
                DisplayName = name,
                ShortLabel = BuildShortLabel(name),
                Description = string.IsNullOrWhiteSpace(p.Description) ? $"Профиль «{name}»" : p.Description.Trim(),
                AccentHex = string.Equals(key, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase) ? "#2563EB"
                    : string.Equals(key, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase) ? "#7C3AED"
                    : "#0EA5A4",
                RecommendedAppIds = p.RecommendedAppIds.ToList()
            });
        }

        string defaultKey = list[0].Key;
        var defaultItem = Profiles.FirstOrDefault(p => p.IsDefault);
        if (defaultItem is not null)
        {
            int idx = Profiles.IndexOf(defaultItem);
            if (idx >= 0 && idx < list.Count) defaultKey = list[idx].Key;
        }

        config = new ProfilesConfig
        {
            SchemaVersion = 2,
            DefaultProfile = defaultKey,
            Profiles = list
        };
        return true;
    }

    private string MakeUniqueKey(string name)
    {
        string baseKey = SanitizeKey(name);
        if (string.IsNullOrWhiteSpace(baseKey)) baseKey = "profile";
        string key = baseKey;
        int n = 2;
        var existing = new HashSet<string>(Profiles.Select(p => p.Key), StringComparer.OrdinalIgnoreCase);
        while (existing.Contains(key) || string.Equals(key, ProfileKeys.All, StringComparison.OrdinalIgnoreCase))
        {
            key = $"{baseKey}-{n++}";
        }
        return key;
    }

    private static string SanitizeKey(string name)
    {
        var chars = name.Trim().ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')
            .ToArray();
        string key = new string(chars);
        while (key.Contains("--", StringComparison.Ordinal)) key = key.Replace("--", "-", StringComparison.Ordinal);
        key = key.Trim('-');
        if (key.Length > 32) key = key[..32].Trim('-');
        return key;
    }

    private static string BuildShortLabel(string name)
    {
        var letters = new string(name.Where(char.IsLetterOrDigit).Take(4).ToArray()).ToUpperInvariant();
        return string.IsNullOrWhiteSpace(letters) ? "PROF" : letters;
    }
}

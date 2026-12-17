using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Microsoft.Win32;

namespace LumaToolKit.Services.Tweaker;

public sealed class TweakerService
{
    private readonly ILoggerService _logger;
    private readonly string _legacyBackupPath;
    private readonly string _backupPath;
    private readonly VerifiedTweakerJournal<NativeSnapshot>? _journal;
    private readonly object _sync = new();
    private List<NativeSnapshot> _snapshots = [];

    public sealed record SavedRegistry(string Path, string Name, RegistryValueKind? Kind, JsonElement? Value);
    public sealed record SavedService(string Name, int Startup, bool Delayed, bool Running);
    public sealed record SavedHibernate(bool Enabled, int? Type, int? Size);
    public sealed record NativeSnapshot(string TweakId, List<SavedRegistry> Registry, List<SavedService> Services,
        string? PowerScheme, SavedHibernate? Hibernate);

    public TweakerService(IPathService paths, ILoggerService logger)
    {
        _logger = logger;
        string directory = Path.Combine(paths.DataDirectory, "Tweaker");
        _legacyBackupPath = Path.Combine(directory, "backup.json");
        _backupPath = _legacyBackupPath;
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                string sid = identity.User?.Value ?? throw new InvalidOperationException("Не удалось определить SID пользователя.");
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                string machine = key?.GetValue("MachineGuid") as string ?? "";
                if (!Guid.TryParse(machine, out var guid)) throw new InvalidOperationException("Не удалось определить идентификатор ПК.");
                string material = guid.ToString("D") + "|" + sid;
                string owner = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(material)));
                _backupPath = Path.Combine(directory, "v2", owner, "backup.json");
                _journal = new(_backupPath, owner);
            }
            catch (Exception ex) { _logger.Warn("Tweaker", $"Снимки недоступны: {ex.Message}"); }
        }
        LoadStore();
    }

    public string BackupPath => _backupPath;
    public bool HasLegacyBackup => File.Exists(_legacyBackupPath);

    public void LoadStore()
    {
        lock (_sync)
        {
            try { _snapshots = _journal?.Read() ?? []; }
            catch (Exception ex)
            {
                _snapshots = [];
                _logger.Warn("Tweaker", $"Не удалось прочитать снимок: {ex.Message}");
            }
        }
    }

    private static bool SupportedKind(TweakerDefinition tweak)
        => tweak.DangerLevel != TweakerDangerLevel.Dangerous && tweak.Kind is
            TweakerKind.Registry or TweakerKind.ServiceDisable or TweakerKind.PowerPlanHighPerformance or TweakerKind.HibernationDisable;

    public TweakerState GetState(TweakerDefinition tweak)
    {
        bool hasSnapshot;
        lock (_sync) hasSnapshot = _snapshots.Any(snapshot => snapshot.TweakId == tweak.Id);
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                return new TweakerState { TweakId = tweak.Id, IsApplied = null, IsAvailable = false, StatusText = "Только Windows" };
            }

            if (!SupportedKind(tweak))
                return new TweakerState { TweakId = tweak.Id, IsAvailable = false, StatusText = "Безопасный откат не поддерживается" };
            int build = Environment.OSVersion.Version.Build;
            if (!TweakerCatalog.IsBuildSupported(tweak, build))
                return new TweakerState { TweakId = tweak.Id, IsAvailable = false, HasSnapshot = hasSnapshot, StatusText = "Не поддерживается этой сборкой Windows" };

            bool? applied = tweak.Kind switch
            {
                TweakerKind.Registry => GetRegistryTweakApplied(tweak),
                TweakerKind.ServiceDisable => GetServiceTweakApplied(tweak),
                TweakerKind.PowerPlanHighPerformance => GetPowerPlanApplied(),
                TweakerKind.HibernationDisable => ReadHibernate() is { } current ? !current.Enabled : null,
                _ => null
            };

            string status = applied switch
            {
                true => "Включено",
                false => "Выключено",
                null => "Н/Д"
            };

            return new TweakerState { TweakId = tweak.Id, IsApplied = applied, IsAvailable = applied is not null, HasSnapshot = hasSnapshot, StatusText = status };
        }
        catch (Exception ex)
        {
            return new TweakerState { TweakId = tweak.Id, IsApplied = null, IsAvailable = false, HasSnapshot = hasSnapshot, StatusText = "Ошибка проверки", ErrorMessage = ex.Message };
        }
    }

    public TweakerApplyResult Apply(TweakerDefinition tweak)
        => Execute(tweak, apply: true);

    public TweakerApplyResult Restore(TweakerDefinition tweak)
        => Execute(tweak, apply: false);

    private TweakerApplyResult Execute(TweakerDefinition tweak, bool apply)
    {
        if (!OperatingSystem.IsWindows())
            return new(TweakerApplyResultStatus.Unavailable, "Доступно только в Windows.");
        if (!TweakerCatalog.Tweaks.Any(def => ReferenceEquals(def, tweak)) || !SupportedKind(tweak))
            return new(TweakerApplyResultStatus.Unavailable, "Безопасный откат этого твика не поддерживается.");
        if (apply && !TweakerCatalog.IsBuildSupported(tweak, Environment.OSVersion.Version.Build))
            return new(TweakerApplyResultStatus.Unavailable, "Твик не поддерживается этой сборкой Windows.");
        if (_journal is null)
            return new(TweakerApplyResultStatus.Error, "Не удалось привязать снимок к компьютеру и пользователю.");

        lock (_sync)
        {
            try
            {
                using var journalLock = _journal.Acquire();
                _snapshots = _journal.Read();
                ValidateJournal();
                var saved = _snapshots.SingleOrDefault(snapshot => snapshot.TweakId == tweak.Id);
                if (!apply)
                {
                    if (saved is null)
                        return new(TweakerApplyResultStatus.NothingToRestore, HasLegacyBackup
                            ? "Нет снимка для этого ПК и пользователя. Старый непривязанный бэкап оставлен без изменений."
                            : "Для этого твика нет сохранённого снимка.");
                    _journal.Restore(_snapshots, saved, () => RestoreSnapshot(tweak, saved));
                    _snapshots.Remove(saved);
                    return new(TweakerApplyResultStatus.Restored, "Исходное состояние восстановлено и проверено.", tweak.RequiresRestart);
                }

                bool? applied = GetState(tweak).IsApplied;
                if (applied is null) return new(TweakerApplyResultStatus.Unavailable, "Не удалось прочитать состояние твика.");
                if (applied == true) return new(TweakerApplyResultStatus.AlreadyApplied, "Твик уже применён.");
                CheckOverlap(tweak);
                if (saved is null)
                {
                    var snapshot = CaptureSnapshot(tweak);
                    _journal.Apply(_snapshots, snapshot, () => ApplyAndVerify(tweak, snapshot));
                    _snapshots.Add(snapshot);
                }
                else
                {
                    // Verify the pending snapshot is still writable before retrying an interrupted operation.
                    _journal.Write(_snapshots);
                    ApplyAndVerify(tweak, saved);
                }
                return new(TweakerApplyResultStatus.Applied, "Твик применён и проверен.", tweak.RequiresRestart);
            }
            catch (Exception ex)
            {
                LoadStore();
                _logger.Warn("Tweaker", $"Ошибка {(apply ? "применения" : "отката")} {tweak.Id}: {ex.Message}");
                return new(TweakerApplyResultStatus.Error, ex.Message);
            }
        }
    }

    private void ValidateJournal()
    {
        if (_snapshots.Select(s => s.TweakId).Distinct(StringComparer.Ordinal).Count() != _snapshots.Count)
            throw new InvalidDataException("Снимок содержит дублирующиеся твики.");
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var snapshot in _snapshots)
        {
            var tweak = TweakerCatalog.Tweaks.SingleOrDefault(def => def.Id == snapshot.TweakId);
            if (tweak is null || !SupportedKind(tweak) || snapshot.Registry is null || snapshot.Services is null ||
                snapshot.Registry.Any(entry => entry is null) || snapshot.Services.Any(entry => entry is null))
                throw new InvalidDataException("В снимке есть неподдерживаемые записи.");
            foreach (string target in TargetsOf(tweak).Distinct(StringComparer.OrdinalIgnoreCase))
                if (!claimed.Add(target)) throw new InvalidDataException("Снимок содержит конфликтующие твики.");
            var expected = tweak.RegistryEntries.Select(entry => BackupKey(entry.Path, entry.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var actual = snapshot.Registry.Select(entry => BackupKey(entry.Path, entry.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (actual.Count != snapshot.Registry.Count || !actual.SetEquals(expected))
                throw new InvalidDataException("Снимок содержит незнакомые значения реестра.");
            foreach (var value in snapshot.Registry) _ = DecodeRegistryValue(value);
            var allowedServices = tweak.ServiceEntries.Select(entry => entry.ServiceName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var actualServices = snapshot.Services.Select(entry => entry.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (actualServices.Count != snapshot.Services.Count || !actualServices.IsSubsetOf(allowedServices) ||
                (tweak.Kind == TweakerKind.ServiceDisable && actualServices.Count == 0) ||
                snapshot.Services.Any(entry => entry.Startup is < 2 or > 4 || (entry.Startup == 4 && entry.Running)))
                throw new InvalidDataException("Снимок содержит неподдерживаемые службы.");
            if ((tweak.Kind == TweakerKind.PowerPlanHighPerformance) != (snapshot.PowerScheme is not null) ||
                (snapshot.PowerScheme is not null && !Guid.TryParseExact(snapshot.PowerScheme, "D", out _)) ||
                (tweak.Kind == TweakerKind.HibernationDisable) != (snapshot.Hibernate is not null) ||
                (snapshot.Hibernate is { Enabled: true } h && (!CanRestoreHibernate(h))))
                throw new InvalidDataException("Снимок содержит неподдерживаемые параметры питания.");
        }
    }

    private static IEnumerable<string> TargetsOf(TweakerDefinition tweak)
        => tweak.RegistryEntries.Select(entry => BackupKey(entry.Path, entry.Name))
            .Concat(tweak.ServiceEntries.Select(entry => BackupKey(ServicePath(entry.ServiceName), "Start")));

    private void CheckOverlap(TweakerDefinition tweak)
    {
        var targets = TargetsOf(tweak).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var snapshot in _snapshots.Where(s => s.TweakId != tweak.Id))
        {
            var other = TweakerCatalog.Tweaks.Single(def => def.Id == snapshot.TweakId);
            if (TargetsOf(other).Any(targets.Contains))
                throw new InvalidOperationException($"Сначала откатите конфликтующий твик «{other.Name}».");
        }
    }

    private static NativeSnapshot CaptureSnapshot(TweakerDefinition tweak)
    {
        var registry = tweak.RegistryEntries.Select(entry => ReadSavedRegistry(entry.Path, entry.Name)).ToList();
        var services = tweak.ServiceEntries.Where(entry => ServiceExists(entry.ServiceName))
            .Select(entry => ReadService(entry.ServiceName)).ToList();
        string? power = tweak.Kind == TweakerKind.PowerPlanHighPerformance
            ? GetActivePowerScheme() ?? throw new InvalidOperationException("Не удалось определить активную схему питания.")
            : null;
        var hibernate = tweak.Kind == TweakerKind.HibernationDisable
            ? ReadHibernate() ?? throw new InvalidOperationException("Не удалось прочитать гибернацию.")
            : null;
        if (tweak.Kind == TweakerKind.ServiceDisable && services.Count == 0)
            throw new InvalidOperationException("Ни одна служба не доступна.");
        if (hibernate is { Enabled: true } h && (!CanRestoreHibernate(h)))
            throw new InvalidOperationException("Исходный тип или размер файла гибернации нельзя гарантированно восстановить.");
        return new(tweak.Id, registry, services, power, hibernate);
    }

    private void ApplyAndVerify(TweakerDefinition tweak, NativeSnapshot snapshot)
    {
        switch (tweak.Kind)
        {
            case TweakerKind.Registry:
                foreach (var entry in tweak.RegistryEntries)
                    WriteRegistryValue(entry.Path, entry.Name, entry.Kind, entry.OnValue, entry.OnDWordUInt);
                break;
            case TweakerKind.ServiceDisable:
                foreach (var service in snapshot.Services)
                {
                    SetServiceRunning(service.Name, false);
                    SetServiceStartup(service.Name, "disabled");
                    VerifyService(service with { Startup = 4, Delayed = false, Running = false });
                }
                break;
            case TweakerKind.PowerPlanHighPerformance:
                SetActivePowerScheme(HighPerformanceScheme);
                break;
            case TweakerKind.HibernationDisable:
                RunChecked("powercfg.exe", "/hibernate off");
                break;
        }
        if (GetState(tweak).IsApplied != true)
            throw new InvalidOperationException("Проверка не подтвердила изменение. Снимок сохранён.");
    }

    private static void RestoreSnapshot(TweakerDefinition tweak, NativeSnapshot snapshot)
    {
        foreach (var saved in snapshot.Registry)
        {
            var target = tweak.RegistryEntries.Single(entry =>
                string.Equals(BackupKey(entry.Path, entry.Name), BackupKey(saved.Path, saved.Name), StringComparison.OrdinalIgnoreCase));
            RestoreRegistry(target, saved);
        }
        foreach (var service in snapshot.Services)
        {
            string startup = service.Startup switch
            {
                2 when service.Delayed => "delayed-auto",
                2 => "auto",
                3 => "demand",
                4 => "disabled",
                _ => throw new InvalidDataException("Недопустимый тип запуска службы.")
            };
            var target = tweak.ServiceEntries.Single(entry => entry.ServiceName.Equals(service.Name, StringComparison.OrdinalIgnoreCase)).ServiceName;
            if (!service.Running) SetServiceRunning(target, false);
            SetServiceStartup(target, startup);
            if (service.Running) SetServiceRunning(target, true);
            VerifyService(service with { Name = target });
        }
        if (snapshot.PowerScheme is { } scheme)
        {
            SetActivePowerScheme(scheme);
            if (!string.Equals(GetActivePowerScheme(), scheme, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Проверка не подтвердила исходную схему питания.");
        }
        if (snapshot.Hibernate is { } hibernate) RestoreHibernation(hibernate);
        foreach (var saved in snapshot.Registry)
        {
            var current = ReadSavedRegistry(saved.Path, saved.Name);
            if (current.Kind != saved.Kind || !SameRegistryValue(current.Value, saved.Value))
                throw new InvalidOperationException($"Проверка не подтвердила восстановление {saved.Path}\\{saved.Name}.");
        }
    }

    private static bool SameRegistryValue(JsonElement? actual, JsonElement? expected)
        => expected is { } e ? actual is { } a && JsonElement.DeepEquals(a, e) : actual is null;

    // ---------------------------
    // Registry
    // ---------------------------

    private static string NormalizeRegPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return path;
        string p = path.Trim();
        if (p.StartsWith("HKCU:\\", StringComparison.OrdinalIgnoreCase)) return "HKEY_CURRENT_USER\\" + p[6..];
        if (p.StartsWith("HKLM:\\", StringComparison.OrdinalIgnoreCase)) return "HKEY_LOCAL_MACHINE\\" + p[6..];
        if (p.StartsWith("HKU:\\", StringComparison.OrdinalIgnoreCase)) return "HKEY_USERS\\" + p[5..];
        if (p.StartsWith("HKCR:\\", StringComparison.OrdinalIgnoreCase)) return "HKEY_CLASSES_ROOT\\" + p[6..];
        return p;
    }

    private static (RegistryKey root, string subKey)? OpenRoot(string normalizedPath)
    {
        if (normalizedPath.StartsWith("HKEY_CURRENT_USER\\", StringComparison.OrdinalIgnoreCase))
            return (Registry.CurrentUser, normalizedPath["HKEY_CURRENT_USER\\".Length..]);
        if (normalizedPath.StartsWith("HKEY_LOCAL_MACHINE\\", StringComparison.OrdinalIgnoreCase))
            return (Registry.LocalMachine, normalizedPath["HKEY_LOCAL_MACHINE\\".Length..]);
        if (normalizedPath.StartsWith("HKEY_USERS\\", StringComparison.OrdinalIgnoreCase))
            return (Registry.Users, normalizedPath["HKEY_USERS\\".Length..]);
        if (normalizedPath.StartsWith("HKEY_CLASSES_ROOT\\", StringComparison.OrdinalIgnoreCase))
            return (Registry.ClassesRoot, normalizedPath["HKEY_CLASSES_ROOT\\".Length..]);
        return null;
    }

    private static SavedRegistry ReadSavedRegistry(string path, string name)
    {
        string normalized = NormalizeRegPath(path);
        var rootInfo = OpenRoot(normalized) ?? throw new InvalidDataException("Неподдерживаемый раздел реестра.");
        using var key = rootInfo.root.OpenSubKey(rootInfo.subKey, writable: false);
        if (key is null || !key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase))
            return new(normalized, name, null, null);
        var kind = key.GetValueKind(name);
        object raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)
            ?? throw new IOException("Не удалось прочитать существующее значение реестра.");
        var entry = new SavedRegistry(normalized, name, kind, JsonSerializer.SerializeToElement(raw));
        _ = DecodeRegistryValue(entry);
        return entry;
    }

    private static object? ReadRegistryValue(string path, string name) => DecodeRegistryValue(ReadSavedRegistry(path, name));

    private static object? DecodeRegistryValue(SavedRegistry entry)
    {
        if (entry.Kind is null && entry.Value is null) return null;
        if (entry.Value is not JsonElement value) throw new InvalidDataException("Значение реестра отсутствует в снимке.");
        return entry.Kind switch
        {
            RegistryValueKind.String or RegistryValueKind.ExpandString => value.GetString() ?? throw new InvalidDataException("Некорректная строка в снимке."),
            RegistryValueKind.DWord => value.GetInt32(),
            RegistryValueKind.QWord => value.GetInt64(),
            RegistryValueKind.MultiString => value.EnumerateArray().Select(v => v.GetString() ?? throw new InvalidDataException("Некорректный массив в снимке.")).ToArray(),
            RegistryValueKind.Binary => value.GetBytesFromBase64(),
            _ => throw new InvalidDataException("Неподдерживаемый тип значения в снимке.")
        };
    }

    private static void RestoreRegistry(RegistryTweakEntry target, SavedRegistry saved)
    {
        var value = DecodeRegistryValue(saved);
        if (saved.Kind is not RegistryValueKind kind)
        {
            DeleteRegistryValue(target.Path, target.Name);
            return;
        }
        var rootInfo = OpenRoot(NormalizeRegPath(target.Path)) ?? throw new InvalidDataException("Некорректный раздел реестра.");
        using var key = rootInfo.root.CreateSubKey(rootInfo.subKey, writable: true)
            ?? throw new IOException("Не удалось открыть ключ реестра для записи.");
        key.SetValue(target.Name, value!, kind);
    }

    private static void EnsureKey(string path)
    {
        string normalized = NormalizeRegPath(path);
        var rootInfo = OpenRoot(normalized);
        if (rootInfo is null) throw new InvalidOperationException($"Unsupported registry root: {path}");
        using RegistryKey _ = rootInfo.Value.root.CreateSubKey(rootInfo.Value.subKey, writable: true)!;
    }

    private static void WriteRegistryValue(string path, string name, TweakerRegistryValueKind kind, object? value, uint? dwordUInt)
    {
        EnsureKey(path);
        string normalized = NormalizeRegPath(path);
        var rootInfo = OpenRoot(normalized)!;
        using RegistryKey key = rootInfo.Value.root.OpenSubKey(rootInfo.Value.subKey, writable: true)
            ?? throw new InvalidOperationException($"Cannot open registry key: {path}");

        switch (kind)
        {
            case TweakerRegistryValueKind.DWord:
            {
                int v = dwordUInt.HasValue ? unchecked((int)dwordUInt.Value) : Convert.ToInt32(value, CultureInfo.InvariantCulture);
                key.SetValue(name, v, Microsoft.Win32.RegistryValueKind.DWord);
                break;
            }
            case TweakerRegistryValueKind.QWord:
            {
                long v = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                key.SetValue(name, v, Microsoft.Win32.RegistryValueKind.QWord);
                break;
            }
            case TweakerRegistryValueKind.String:
                key.SetValue(name, value?.ToString() ?? string.Empty, Microsoft.Win32.RegistryValueKind.String);
                break;
            case TweakerRegistryValueKind.ExpandString:
                key.SetValue(name, value?.ToString() ?? string.Empty, Microsoft.Win32.RegistryValueKind.ExpandString);
                break;
            case TweakerRegistryValueKind.MultiString:
            {
                string[] arr = value switch
                {
                    string[] sa => sa,
                    IEnumerable<object> eo => eo.Select(x => x?.ToString() ?? string.Empty).ToArray(),
                    string s => new[] { s },
                    _ => Array.Empty<string>()
                };
                key.SetValue(name, arr, Microsoft.Win32.RegistryValueKind.MultiString);
                break;
            }
            case TweakerRegistryValueKind.Binary:
            {
                byte[] bytes = value switch
                {
                    byte[] b => b,
                    string s => Convert.FromBase64String(s),
                    _ => Array.Empty<byte>()
                };
                key.SetValue(name, bytes, Microsoft.Win32.RegistryValueKind.Binary);
                break;
            }
        }
    }

    private static void DeleteRegistryValue(string path, string name)
    {
        string normalized = NormalizeRegPath(path);
        var rootInfo = OpenRoot(normalized);
        if (rootInfo is null) return;
        using RegistryKey? key = rootInfo.Value.root.OpenSubKey(rootInfo.Value.subKey, writable: true);
        if (key is null) return;
        try
        {
            if (string.IsNullOrEmpty(name))
                key.DeleteValue("", throwOnMissingValue: false);
            else
                key.DeleteValue(name, throwOnMissingValue: false);
        }
        catch (ArgumentException) { }
    }

    private static string BackupKey(string path, string name) => NormalizeRegPath(path).TrimEnd('\\') + "|" + name;

    private static bool? GetRegistryTweakApplied(TweakerDefinition tweak)
    {
        if (tweak.RegistryEntries.Count == 0) return null;
        return tweak.RegistryEntries.All(entry =>
        {
            var current = ReadSavedRegistry(entry.Path, entry.Name);
            return current.Kind?.ToString() == entry.Kind.ToString() &&
                RegistryValueMatches(entry, DecodeRegistryValue(current));
        });
    }

    private static bool RegistryValueMatches(RegistryTweakEntry entry, object? current)
    {
        if (entry.Kind == TweakerRegistryValueKind.DWord)
        {
            int expected = entry.OnDWordUInt.HasValue ? unchecked((int)entry.OnDWordUInt.Value) : Convert.ToInt32(entry.OnValue, CultureInfo.InvariantCulture);
            if (current is int i) return i == expected;
            if (current is long l) return unchecked((int)l) == expected;
            if (current is byte[] b && b.Length == 4) return BitConverter.ToInt32(b, 0) == expected;
            if (current is null) return false;
            return false;
        }

        if (entry.Kind == TweakerRegistryValueKind.String || entry.Kind == TweakerRegistryValueKind.ExpandString)
        {
            string expected = entry.OnValue?.ToString() ?? string.Empty;
            string actual = current?.ToString() ?? string.Empty;
            // Script compares with -eq which is case-insensitive in PowerShell.
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        }

        if (entry.Kind == TweakerRegistryValueKind.QWord)
        {
            long expected = Convert.ToInt64(entry.OnValue, CultureInfo.InvariantCulture);
            if (current is long l) return l == expected;
            if (current is int i) return i == expected;
            return false;
        }

        if (entry.Kind == TweakerRegistryValueKind.MultiString)
        {
            string[] expected = entry.OnValue as string[] ?? Array.Empty<string>();
            string[] actual = current as string[] ?? Array.Empty<string>();
            return expected.SequenceEqual(actual, StringComparer.OrdinalIgnoreCase);
        }

        if (entry.Kind == TweakerRegistryValueKind.Binary)
        {
            byte[] expected = entry.OnValue switch
            {
                byte[] b => b,
                string s => Convert.FromBase64String(s),
                _ => Array.Empty<byte>()
            };
            byte[] actual = current as byte[] ?? Array.Empty<byte>();
            return expected.SequenceEqual(actual);
        }

        return false;
    }
    // ---------------------------
    // Services
    // ---------------------------

    private static bool ServiceExists(string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}", writable: false);
        return key is not null;
    }

    private static int? GetServiceStart(string name)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}", writable: false);
            object? v = key?.GetValue("Start", null);
            if (v is int i) return i;
            if (v is long l) return (int)l;
            return null;
        }
        catch { return null; }
    }

    private static string ServicePath(string name) => $@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\{name}";

    private static void RunChecked(string file, string arguments, int timeout = 15000)
    {
        var (exit, output) = RunProcess(file, arguments, timeout);
        if (exit != 0) throw new InvalidOperationException($"{file}: {exit}. {output}");
    }

    private static int QueryServiceStatus(string name)
    {
        var (exit, output) = RunPowerShell($"$ErrorActionPreference = 'Stop'; [int](Get-Service -Name '{name}').Status", 15000);
        if (exit != 0 || !int.TryParse(output, CultureInfo.InvariantCulture, out int status))
            throw new InvalidOperationException($"Не удалось прочитать состояние службы {name}. {output}");
        return status;
    }

    private static SavedService ReadService(string name)
    {
        int? startup = GetServiceStart(name);
        int status = QueryServiceStatus(name);
        var delayed = DecodeRegistryValue(ReadSavedRegistry(ServicePath(name), "DelayedAutoStart"));
        if (startup is not (2 or 3 or 4) || status is not (1 or 4) || (startup == 4 && status == 4))
            throw new InvalidOperationException($"Нельзя надёжно сохранить исходное состояние службы {name}.");
        return new(name, startup.Value, startup == 2 && delayed is int i && i == 1, status == 4);
    }

    private static void VerifyService(SavedService expected)
    {
        if (ReadService(expected.Name) != expected)
            throw new InvalidOperationException($"Проверка не подтвердила состояние службы {expected.Name}. Снимок сохранён.");
    }

    private static void SetServiceStartup(string name, string startup) => RunChecked("sc.exe", $"config \"{name}\" start= {startup}");

    private static void SetServiceRunning(string name, bool running)
    {
        int expected = running ? 4 : 1;
        if (QueryServiceStatus(name) == expected) return;
        RunChecked("sc.exe", $"{(running ? "start" : "stop")} \"{name}\"");
        var elapsed = Stopwatch.StartNew();
        do
        {
            if (QueryServiceStatus(name) == expected) return;
            System.Threading.Thread.Sleep(250);
        }
        while (elapsed.Elapsed < TimeSpan.FromSeconds(15));
        throw new TimeoutException($"Служба {name} не перешла в ожидаемое состояние.");
    }

    private static bool? GetServiceTweakApplied(TweakerDefinition tweak)
    {
        var existing = tweak.ServiceEntries.Where(entry => ServiceExists(entry.ServiceName)).ToList();
        if (existing.Count == 0) return null;
        return existing.All(entry => GetServiceStart(entry.ServiceName) == 4 && QueryServiceStatus(entry.ServiceName) == 1);
    }

    private static (int exitCode, string output) RunProcess(string fileName, string arguments, int timeoutMs = 30000)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName.Equals("powershell.exe", StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe")
                : Path.Combine(Environment.SystemDirectory, fileName),
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Не удалось запустить {fileName}.");
        using var cancel = new System.Threading.CancellationTokenSource(TimeSpan.FromMilliseconds(timeoutMs));
        var stdout = p.StandardOutput.ReadToEndAsync(cancel.Token);
        var stderr = p.StandardError.ReadToEndAsync(cancel.Token);
        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException($"{fileName} не завершился за {timeoutMs} мс.");
        }
        return (p.ExitCode, (stdout.GetAwaiter().GetResult() + Environment.NewLine + stderr.GetAwaiter().GetResult()).Trim());
    }

    private static (int exitCode, string output) RunPowerShell(string script, int timeoutMs = 60000)
    {
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return RunProcess("powershell.exe", $"-NoProfile -NonInteractive -EncodedCommand {encoded}", timeoutMs);
    }
    // ---------------------------
    // Power plan
    // ---------------------------

    private static string? GetActivePowerScheme()
    {
        try
        {
            var (exit, output) = RunProcess("powercfg.exe", "/getactivescheme");
            if (exit != 0) return null;
            var m = System.Text.RegularExpressions.Regex.Match(output, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }
        catch { return null; }
    }

    private static void SetActivePowerScheme(string guid)
    {
        var (exit, output) = RunProcess("powercfg.exe", $"/setactive {guid}");
        if (exit != 0) throw new InvalidOperationException($"Не удалось активировать схему питания {guid}. {output}");
    }

    private const string HighPerformanceScheme = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    private static bool? GetPowerPlanApplied()
    {
        string? current = GetActivePowerScheme();
        return current is null ? null : string.Equals(current, HighPerformanceScheme, StringComparison.OrdinalIgnoreCase);
    }

    private static SavedHibernate? ReadHibernate()
    {
        const string path = @"HKLM:\SYSTEM\CurrentControlSet\Control\Power";
        var enabled = DecodeRegistryValue(ReadSavedRegistry(path, "HibernateEnabled")) as int?;
        if (enabled is not (0 or 1)) return null;
        return new(enabled == 1,
            DecodeRegistryValue(ReadSavedRegistry(path, "HiberFileType")) as int?,
            DecodeRegistryValue(ReadSavedRegistry(path, "HiberFileSizePercent")) as int?);
    }

    private const int ReducedHibernateFile = 1;
    private const int FullHibernateFile = 2;

    private static bool CanRestoreHibernate(SavedHibernate snapshot) => snapshot.Type switch
    {
        ReducedHibernateFile => snapshot.Size is 0 or 20,
        FullHibernateFile => snapshot.Size is 0 or >= 40 and <= 100,
        _ => false
    };

    private static void RestoreHibernation(SavedHibernate expected)
    {
        if (ReadHibernate() is { } current && (current == expected || !current.Enabled && !expected.Enabled)) return;
        RunChecked("powercfg.exe", expected.Enabled ? "/hibernate on" : "/hibernate off");
        if (expected.Enabled)
        {
            if (expected.Type == ReducedHibernateFile)
            {
                RunChecked("powercfg.exe", "/hibernate /size 0");
                RunChecked("powercfg.exe", "/hibernate /type reduced");
            }
            else
            {
                RunChecked("powercfg.exe", "/hibernate /type full");
                if (ReadHibernate()?.Size != expected.Size)
                    RunChecked("powercfg.exe", $"/hibernate /size {expected.Size}");
            }
        }
        var actual = ReadHibernate();
        if (actual is null || actual.Enabled != expected.Enabled || (expected.Enabled && actual != expected))
            throw new InvalidOperationException("Проверка не подтвердила состояние гибернации. Снимок сохранён.");
    }

    // ---------------------------
    // BCD (testsigning / nointegritychecks)
    // ---------------------------

    private static bool? GetBcdFlag(string flagName)
    {
        try
        {
            var (exit, output) = RunProcess("bcdedit.exe", "/enum {current}");
            if (exit != 0) return null;
            // Look for "testsigning              Yes" or "nointegritychecks        Yes"
            return System.Text.RegularExpressions.Regex.IsMatch(output, $@"(?im)^\s*{System.Text.RegularExpressions.Regex.Escape(flagName)}\s+Yes\s*$");
        }
        catch { return null; }
    }

    // ---------------------------
    // Bulk operations
    // ---------------------------

    public (int applied, int already, int failed, int skipped) ApplyRecommendedProfile()
    {
        // Matches the script's recommended profile: indices 0,1,3,4,5 in the original list.
        // We map by IDs:
        string[] ids = { "ads_recommendations", "delivery_optimization_p2p", "xbox_game_dvr", "bing_search_suggestions", "show_file_extensions" };
        return ApplyByIds(ids);
    }

    public (int applied, int already, int failed, int skipped) ApplyAllSafe()
    {
        int applied = 0, already = 0, failed = 0, skipped = 0;
        foreach (TweakerDefinition tweak in TweakerCatalog.Tweaks)
        {
            if (tweak.DangerLevel == TweakerDangerLevel.Dangerous) { skipped++; continue; }
            if (!tweak.BulkApply) { skipped++; continue; }
            if (tweak.RequiresRestart) { /* still allowed in bulk? script's bulk did not skip restart ones except BulkApply=false; keep it */ }
            if (!TweakerCatalog.IsBuildSupported(tweak, Environment.OSVersion.Version.Build)) { skipped++; continue; }

            var state = GetState(tweak);
            if (state.IsApplied == true) { already++; continue; }
            if (state.IsAvailable == false) { skipped++; continue; }

            var result = Apply(tweak);
            if (result.Status == TweakerApplyResultStatus.Applied) applied++;
            else if (result.Status == TweakerApplyResultStatus.AlreadyApplied) already++;
            else failed++;
        }
        return (applied, already, failed, skipped);
    }

    public (int applied, int already, int failed, int skipped) ApplyByIds(IEnumerable<string> ids)
    {
        int applied = 0, already = 0, failed = 0, skipped = 0;
        var byId = TweakerCatalog.Tweaks.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        foreach (string id in ids)
        {
            if (!byId.TryGetValue(id, out TweakerDefinition? tweak)) { skipped++; continue; }
            var state = GetState(tweak);
            if (state.IsApplied == true) { already++; continue; }
            if (state.IsAvailable == false) { skipped++; continue; }
            var result = Apply(tweak);
            if (result.Status == TweakerApplyResultStatus.Applied) applied++;
            else if (result.Status == TweakerApplyResultStatus.AlreadyApplied) already++;
            else failed++;
        }
        return (applied, already, failed, skipped);
    }

    public (int restored, int failed) RestoreAll()
    {
        if (_journal is null) throw new InvalidOperationException("Не удалось определить владельца снимка.");
        lock (_sync)
        {
            using var journalLock = _journal.Acquire();
            _snapshots = _journal.Read();
            ValidateJournal();
            int restored = 0, failed = 0;
            foreach (var snapshot in _snapshots.AsEnumerable().Reverse().ToArray())
            {
                var tweak = TweakerCatalog.Tweaks.Single(def => def.Id == snapshot.TweakId);
                try
                {
                    _journal.Restore(_snapshots, snapshot, () => RestoreSnapshot(tweak, snapshot));
                    _snapshots.Remove(snapshot);
                    restored++;
                }
                catch (Exception ex)
                {
                    failed++;
                    _logger.Warn("Tweaker", $"Ошибка отката {tweak.Id}: {ex.Message}");
                }
            }
            return (restored, failed);
        }
    }

    public int BackupCount
    {
        get { lock (_sync) return _snapshots.Sum(s => (s.Registry?.Count ?? 0) + (s.Services?.Count ?? 0)); }
    }

    public int AdvancedStateCount
    {
        get { lock (_sync) return _snapshots.Count(s => s.PowerScheme is not null || s.Hibernate is not null); }
    }

    // ---------------------------
    // Diagnostics
    // ---------------------------

    public sealed record DiagnosticLine(string Text, string Level = "Info");

    public List<DiagnosticLine> RunDiagnostics(bool runDismSfc)
    {
        var lines = new List<DiagnosticLine>();
        void Add(string text, string level = "Info") => lines.Add(new DiagnosticLine(text, level));

        Add("=== Диагностика системы (только проверка, без отключения защит) ===", "Header");

        // TRIM
        Add("");
        Add("TRIM (DisableDeleteNotify):", "Header");
        try
        {
            var (exit, output) = RunProcess("fsutil.exe", "behavior query DisableDeleteNotify");
            Add(output);
        }
        catch (Exception ex) { Add("Ошибка: " + ex.Message, "Warn"); }

        // UAC
        Add("");
        Add("UAC:", "Header");
        try
        {
            object? uac = ReadRegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA");
            if (uac is null || (uac is int ui && ui == 1))
                Add("UAC: включён или используется значение Windows по умолчанию", "Good");
            else
                Add($"UAC: отключён (EnableLUA={uac})", "Bad");
        }
        catch (Exception ex) { Add("Не удалось прочитать состояние UAC: " + ex.Message, "Warn"); }

        // SmartScreen
        Add("");
        Add("SmartScreen (Explorer):", "Header");
        try
        {
            object? ss = ReadRegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled");
            Add($"SmartScreen (параметр Explorer): {ss ?? "(не задан)"}");
        }
        catch (Exception ex) { Add("Не удалось прочитать SmartScreen: " + ex.Message, "Warn"); }

        // Defender
        Add("");
        Add("Microsoft Defender:", "Header");
        try
        {
            var (exit, output) = RunPowerShell("$m = Get-MpComputerStatus -ErrorAction Stop; \"AV=$($m.AntivirusEnabled); RT=$($m.RealTimeProtectionEnabled); Tamper=$($m.IsTamperProtected)\"");
            if (exit == 0 && !string.IsNullOrWhiteSpace(output))
            {
                bool ok = output.Contains("AV=True", StringComparison.OrdinalIgnoreCase) && output.Contains("RT=True", StringComparison.OrdinalIgnoreCase);
                Add(output.Trim(), ok ? "Good" : "Warn");
            }
            else
            {
                Add("Статус Defender не получен (компонент может отсутствовать или быть недоступен).", "Warn");
            }
        }
        catch (Exception ex) { Add("Статус Defender не получен: " + ex.Message, "Warn"); }

        // Firewall
        Add("");
        Add("Брандмауэр Windows:", "Header");
        try
        {
            var (exit, output) = RunPowerShell("Get-NetFirewallProfile -ErrorAction Stop | ForEach-Object { \"$($_.Name)=$($_.Enabled)\" }");
            if (exit == 0 && !string.IsNullOrWhiteSpace(output))
            {
                bool allOn = !output.Contains("False", StringComparison.OrdinalIgnoreCase);
                Add(output.Trim().Replace(Environment.NewLine, " | "), allOn ? "Good" : "Warn");
            }
            else
            {
                Add("Не удалось проверить брандмауэр. " + output, "Warn");
            }
        }
        catch (Exception ex) { Add("Не удалось проверить брандмауэр: " + ex.Message, "Warn"); }

        // TPM
        Add("");
        Add("TPM:", "Header");
        try
        {
            var (exit, output) = RunPowerShell("$t = Get-CimInstance -Namespace 'root\\CIMV2\\Security\\MicrosoftTpm' -ClassName Win32_Tpm -ErrorAction Stop; if ($t) { $t.SpecVersion } else { 'not found' }");
            if (exit == 0 && !string.IsNullOrWhiteSpace(output))
                Add("TPM: " + output.Trim().Split('\n')[0].Trim());
            else
                Add("TPM: не удалось получить сведения; проверь tpm.msc и UEFI/BIOS.", "Warn");
        }
        catch (Exception ex) { Add("TPM: не удалось получить сведения: " + ex.Message, "Warn"); }

        // Windows Update service
        Add("");
        Add("Windows Update:", "Header");
        try
        {
            int? start = GetServiceStart("wuauserv");
            if (start == 4) Add("Windows Update (wuauserv): служба помечена как Disabled — проверь вручную.", "Bad");
            else Add($"Windows Update (wuauserv): Start={start?.ToString() ?? "?"} (не Disabled).", "Good");
        }
        catch (Exception ex) { Add("Не удалось проверить wuauserv: " + ex.Message, "Warn"); }

        // BCD
        Add("");
        Add("Подписи драйверов (BCD):", "Header");
        try
        {
            bool? ts = GetBcdFlag("testsigning");
            bool? ni = GetBcdFlag("nointegritychecks");
            if (ts == true || ni == true)
                Add($"Обнаружены флаги: testsigning={ts} nointegritychecks={ni}", "Bad");
            else
                Add($"testsigning={ts?.ToString() ?? "?"} nointegritychecks={ni?.ToString() ?? "?"} (тестовый режим/отключение проверки не обнаружены)", "Good");
        }
        catch (Exception ex) { Add("Не удалось проверить BCD: " + ex.Message, "Warn"); }

        // Disks
        Add("");
        Add("Физические диски:", "Header");
        try
        {
            var (exit, output) = RunPowerShell("Get-PhysicalDisk -ErrorAction Stop | Select-Object FriendlyName,MediaType,HealthStatus,OperationalStatus,Size | Format-Table -AutoSize | Out-String -Width 200");
            if (exit == 0 && !string.IsNullOrWhiteSpace(output))
                Add(output.Trim());
            else
                Add("Get-PhysicalDisk недоступен или вернул ошибку.", "Warn");
        }
        catch (Exception ex) { Add("Не удалось получить сведения о дисках: " + ex.Message, "Warn"); }

        // DISM / SFC
        if (runDismSfc)
        {
            Add("");
            Add("DISM /Online /Cleanup-Image /RestoreHealth:", "Header");
            try
            {
                var (exit, output) = RunProcess("DISM.exe", "/Online /Cleanup-Image /RestoreHealth", timeoutMs: 30 * 60 * 1000);
                Add($"DISM exit code: {exit}", exit == 0 ? "Good" : "Warn");
                if (!string.IsNullOrWhiteSpace(output))
                {
                    foreach (string line in output.Split('\n').TakeLast(15))
                        Add(line.TrimEnd());
                }
            }
            catch (Exception ex) { Add("DISM ошибка: " + ex.Message, "Warn"); }

            Add("");
            Add("SFC /scannow:", "Header");
            try
            {
                var (exit, output) = RunProcess("sfc.exe", "/scannow", timeoutMs: 30 * 60 * 1000);
                Add($"SFC exit code: {exit}", exit == 0 ? "Good" : "Warn");
                if (!string.IsNullOrWhiteSpace(output))
                {
                    foreach (string line in output.Split('\n').TakeLast(10))
                        Add(line.TrimEnd());
                }
            }
            catch (Exception ex) { Add("SFC ошибка: " + ex.Message, "Warn"); }
        }

        return lines;
    }

    public (bool ok, string message) CreateRestorePoint(string description = "Luma-ToolKit Tweaker restore point")
    {
        try
        {
            var (exit, output) = RunPowerShell($"Checkpoint-Computer -Description '{description.Replace("'", "''")}' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop");
            if (exit == 0)
                return (true, "Точка восстановления создана.");
            return (false, output);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public (bool ok, string message) EnableFirewallAllProfiles()
    {
        try
        {
            var (exit, output) = RunPowerShell("Set-NetFirewallProfile -Profile Domain,Private,Public -Enabled True -ErrorAction Stop");
            if (exit == 0) return (true, "Брандмауэр включён для Domain/Private/Public.");
            return (false, output);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public sealed record TweakerQuickSetting(string Name, string Target);

    public static IReadOnlyList<TweakerQuickSetting> QuickSettingsPages { get; } = new List<TweakerQuickSetting>
    {
        new("Автозагрузка приложений", "ms-settings:startupapps"),
        new("Память / Контроль памяти", "ms-settings:storage"),
        new("Уведомления", "ms-settings:notifications"),
        new("Игровой режим", "ms-settings:gaming-gamemode"),
        new("Игровые записи", "ms-settings:gaming-captures"),
        new("Графика (GPU для приложений)", "ms-settings:display-advancedgraphics"),
        new("Частота обновления дисплея", "ms-settings:display-advanced"),
        new("Конфиденциальность: общие", "ms-settings:privacy-general"),
        new("Разрешения: расположение", "ms-settings:privacy-location"),
        new("Разрешения: камера", "ms-settings:privacy-webcam"),
        new("Разрешения: микрофон", "ms-settings:privacy-microphone"),
        new("Диагностика и отзывы", "ms-settings:privacy-feedback"),
        new("Сеть и Интернет", "ms-settings:network-status"),
        new("Безопасность Windows", "ms-settings:windowsdefender"),
        new("Windows Update", "ms-settings:windowsupdate"),
        new("Оптимизация дисков", "dfrgui.exe"),
        new("Защита системы / точки восстановления", "SystemPropertiesProtection.exe"),
        new("Сетевые подключения", "ncpa.cpl"),
        new("Диспетчер устройств", "devmgmt.msc"),
        new("Электропитание (панель)", "control.exe"),
    };

    public (bool ok, string message) OpenQuickSetting(string target)
    {
        try
        {
            if (string.Equals(target, "control.exe", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo { FileName = "control.exe", Arguments = "/name Microsoft.PowerOptions", UseShellExecute = true });
                return (true, "Открыто.");
            }
            if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || target.EndsWith(".msc", StringComparison.OrdinalIgnoreCase) || target.EndsWith(".cpl", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
                return (true, "Открыто.");
            }
            Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
            return (true, "Открыто.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public List<DiagnosticLine> RunNetworkCheck()
    {
        var lines = new List<DiagnosticLine>();
        void Add(string text, string level = "Info") => lines.Add(new DiagnosticLine(text, level));

        Add("=== Сетевая диагностика (без автоматического изменения настроек) ===", "Header");
        try
        {
            var (exit, output) = RunPowerShell(@"
$adapters = @(Get-NetAdapter -Physical -ErrorAction Stop)
if ($adapters.Count -eq 0) { Write-Output 'Физические сетевые адаптеры не найдены.'; return }
foreach ($a in $adapters) {
  Write-Output (""{0} — {1}; статус: {2}; скорость: {3}"" -f $a.Name, $a.InterfaceDescription, $a.Status, $a.LinkSpeed)
  try {
    $d = Get-CimInstance Win32_PnPSignedDriver -ErrorAction Stop | Where-Object { $_.DeviceName -eq $a.InterfaceDescription } | Select-Object -First 1
    if ($d) { Write-Output (""  Драйвер: {0}; версия {1}; дата {2}; подпись: {3}"" -f $d.DriverProviderName, $d.DriverVersion, $d.DriverDate, $d.IsSigned) }
  } catch {}
  try {
    $pm = Get-NetAdapterPowerManagement -Name $a.Name -ErrorAction Stop
    Write-Output (""  PowerMgmt: SelectiveSuspend={0}; DeviceSleepOnDisconnect={1}; WakeOnMagicPacket={2}"" -f $pm.SelectiveSuspend,$pm.DeviceSleepOnDisconnect,$pm.WakeOnMagicPacket)
  } catch {}
}
");
            if (!string.IsNullOrWhiteSpace(output)) Add(output.Trim());
            else Add("Не удалось получить сведения об адаптерах.", "Warn");
        }
        catch (Exception ex)
        {
            Add("Ошибка: " + ex.Message, "Warn");
        }

        Add("");
        Add("Для игр Ethernet обычно предпочтительнее Wi-Fi. Отключай энергосбережение адаптера только если есть обрывы/нестабильность.", "Warn");
        Add("Bufferbloat/QoS настраивается на роутере; лаунчер не меняет MTU, IPv6 или TCP-регистры.", "Info");
        return lines;
    }
}

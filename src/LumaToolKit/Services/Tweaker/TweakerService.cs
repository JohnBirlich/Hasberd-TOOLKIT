using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Microsoft.Win32;

namespace LumaToolKit.Services.Tweaker;

public sealed class TweakerService
{
    private readonly IPathService _paths;
    private readonly ILoggerService _logger;
    private readonly string _backupDir;
    private readonly string _backupPath;
    private readonly object _sync = new();

    private TweakerBackupStore _store = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public TweakerService(IPathService paths, ILoggerService logger)
    {
        _paths = paths;
        _logger = logger;
        _backupDir = Path.Combine(_paths.DataDirectory, "Tweaker");
        _backupPath = Path.Combine(_backupDir, "backup.json");
        LoadStore();
    }

    public string BackupPath => _backupPath;

    public void LoadStore()
    {
        lock (_sync)
        {
            try
            {
                if (!File.Exists(_backupPath))
                {
                    _store = new TweakerBackupStore();
                    return;
                }

                string json = File.ReadAllText(_backupPath, Encoding.UTF8);
                _store = JsonSerializer.Deserialize<TweakerBackupStore>(json, JsonOptions) ?? new TweakerBackupStore();
                _store.Items ??= new List<TweakerBackupEntry>();
                _store.AdvancedState ??= new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                _logger.Error("Tweaker", $"Не удалось прочитать backup твикера: {ex.Message}", ex);
                _store = new TweakerBackupStore();
            }
        }
    }

    private void SaveStore()
    {
        Directory.CreateDirectory(_backupDir);
        string json = JsonSerializer.Serialize(_store, JsonOptions);
        string tmp = _backupPath + ".tmp";
        File.WriteAllText(tmp, json, new UTF8Encoding(false));
        File.Move(tmp, _backupPath, overwrite: true);
    }

    public TweakerState GetState(TweakerDefinition tweak)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                return new TweakerState { TweakId = tweak.Id, IsApplied = null, IsAvailable = false, StatusText = "Только Windows" };
            }

            if (tweak.MinimumBuild.HasValue && Environment.OSVersion.Version.Build < tweak.MinimumBuild.Value)
            {
                return new TweakerState { TweakId = tweak.Id, IsApplied = null, IsAvailable = false, StatusText = $"Требуется Windows build {tweak.MinimumBuild.Value}+" };
            }

            bool? applied = tweak.Kind switch
            {
                TweakerKind.Registry => GetRegistryTweakApplied(tweak),
                TweakerKind.SystemRestoreDisable => GetRegistryTweakApplied(tweak),
                TweakerKind.ServiceDisable => GetServiceTweakApplied(tweak),
                TweakerKind.PowerPlanHighPerformance => GetPowerPlanApplied(),
                TweakerKind.HibernationDisable => GetHibernationDisabled(),
                TweakerKind.BcdTestSigning => GetBcdFlag("testsigning"),
                TweakerKind.BcdNoIntegrityChecks => GetBcdFlag("nointegritychecks"),
                TweakerKind.DefenderRealtimeDisable => GetDefenderRealtimeDisabled(),
                TweakerKind.WindowsUpdateBlock => GetWindowsUpdateBlocked(tweak),
                _ => null
            };

            string status = applied switch
            {
                true => "Включено",
                false => "Выключено",
                null => "Н/Д"
            };

            return new TweakerState { TweakId = tweak.Id, IsApplied = applied, IsAvailable = applied is not null, StatusText = status };
        }
        catch (Exception ex)
        {
            return new TweakerState { TweakId = tweak.Id, IsApplied = null, IsAvailable = false, StatusText = "Ошибка проверки", ErrorMessage = ex.Message };
        }
    }

    public TweakerApplyResult Apply(TweakerDefinition tweak)
        => Execute(tweak, apply: true);

    public TweakerApplyResult Restore(TweakerDefinition tweak)
        => Execute(tweak, apply: false);

    private TweakerApplyResult Execute(TweakerDefinition tweak, bool apply)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new TweakerApplyResult(TweakerApplyResultStatus.Unavailable, "Доступно только в Windows.");
        }

        if (tweak.MinimumBuild.HasValue && Environment.OSVersion.Version.Build < tweak.MinimumBuild.Value)
        {
            return new TweakerApplyResult(TweakerApplyResultStatus.Unavailable, $"Требуется Windows build {tweak.MinimumBuild.Value}+.");
        }

        lock (_sync)
        {
            try
            {
                switch (tweak.Kind)
                {
                    case TweakerKind.Registry:
                    case TweakerKind.SystemRestoreDisable:
                        if (apply) ApplyRegistryTweak(tweak); else RestoreRegistryTweak(tweak);
                        break;
                    case TweakerKind.ServiceDisable:
                        if (apply) ApplyServiceTweak(tweak); else RestoreServiceTweak(tweak);
                        break;
                    case TweakerKind.PowerPlanHighPerformance:
                        if (apply) ApplyHighPerformancePlan(); else RestorePowerPlan();
                        break;
                    case TweakerKind.HibernationDisable:
                        if (apply) DisableHibernation(); else RestoreHibernation();
                        break;
                    case TweakerKind.BcdTestSigning:
                        if (apply) ApplyBcdFlag("testsigning", "BcdTestSigningOriginal", true); else RestoreBcdFlag("testsigning", "BcdTestSigningOriginal");
                        break;
                    case TweakerKind.BcdNoIntegrityChecks:
                        if (apply) ApplyBcdFlag("nointegritychecks", "BcdNoIntegrityOriginal", true); else RestoreBcdFlag("nointegritychecks", "BcdNoIntegrityOriginal");
                        break;
                    case TweakerKind.DefenderRealtimeDisable:
                        if (apply) ApplyDefenderDisable(); else RestoreDefenderDisable();
                        break;
                    case TweakerKind.WindowsUpdateBlock:
                        if (apply) ApplyWindowsUpdateBlock(tweak); else RestoreWindowsUpdateBlock(tweak);
                        break;
                    default:
                        return new TweakerApplyResult(TweakerApplyResultStatus.Error, "Неизвестный тип твика.");
                }

                SaveStore();
                _logger.Info("Tweaker", $"{(apply ? "Applied" : "Restored")} {tweak.Id} ({tweak.Name})");
                return new TweakerApplyResult(
                    apply ? TweakerApplyResultStatus.Applied : TweakerApplyResultStatus.Restored,
                    apply ? "Твик применён." : "Твик восстановлен.",
                    tweak.RequiresRestart);
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.Warn("Tweaker", $"Нет доступа для {(apply ? "применения" : "отката")} {tweak.Id}: {ex.Message}");
                return new TweakerApplyResult(
                    TweakerApplyResultStatus.Error,
                    "Нет доступа. Запустите Luma-ToolKit от имени администратора и повторите.",
                    tweak.RequiresRestart);
            }
            catch (System.Security.SecurityException ex)
            {
                _logger.Warn("Tweaker", $"Нет прав безопасности для {(apply ? "применения" : "отката")} {tweak.Id}: {ex.Message}");
                return new TweakerApplyResult(
                    TweakerApplyResultStatus.Error,
                    "Нет прав доступа. Запустите Luma-ToolKit от имени администратора и повторите.",
                    tweak.RequiresRestart);
            }
            catch (Exception ex)
            {
                _logger.Warn("Tweaker", $"Ошибка {(apply ? "применения" : "отката")} {tweak.Id}: {ex.Message}");
                return new TweakerApplyResult(TweakerApplyResultStatus.Error, ex.Message, tweak.RequiresRestart);
            }
        }
    }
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

    private static object? ReadRegistryValue(string path, string name)
    {
        string normalized = NormalizeRegPath(path);
        var rootInfo = OpenRoot(normalized);
        if (rootInfo is null) return null;
        using RegistryKey? key = rootInfo.Value.root.OpenSubKey(rootInfo.Value.subKey, writable: false);
        if (key is null) return null;
        if (string.IsNullOrEmpty(name))
        {
            // default value
            object? val = key.GetValue("", null);
            return val;
        }
        if (!key.GetValueNames().Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))) return null;
        return key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    private static Microsoft.Win32.RegistryValueKind? ReadRegistryKind(string path, string name)
    {
        string normalized = NormalizeRegPath(path);
        var rootInfo = OpenRoot(normalized);
        if (rootInfo is null) return null;
        using RegistryKey? key = rootInfo.Value.root.OpenSubKey(rootInfo.Value.subKey, writable: false);
        if (key is null) return null;
        try
        {
            if (string.IsNullOrEmpty(name))
            {
                // default value: check if it exists
                object? val = key.GetValue("", null);
                if (val is null) return null;
                return key.GetValueKind("");
            }
            if (!key.GetValueNames().Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))) return null;
            return key.GetValueKind(name);
        }
        catch
        {
            return null;
        }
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

    private string BackupKey(string path, string name) => NormalizeRegPath(path).TrimEnd('\\') + "|" + (name ?? string.Empty);

    private void BackupRegistryValue(string path, string name)
    {
        string key = BackupKey(path, name);
        if (_store.Items.Any(i => string.Equals(BackupKey(i.Path, i.Name), key, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        object? raw = ReadRegistryValue(path, name);
        Microsoft.Win32.RegistryValueKind? kind = ReadRegistryKind(path, name);
        bool exists = raw is not null || kind is not null;
        if (!exists)
        {
            _store.Items.Add(new TweakerBackupEntry
            {
                Path = NormalizeRegPath(path),
                Name = name ?? string.Empty,
                Exists = false,
                Kind = "String",
                Value = null
            });
            return;
        }

        string kindStr = kind?.ToString() ?? "String";
        object? stored = raw;
        if (raw is byte[] bytes) stored = Convert.ToBase64String(bytes);
        else if (raw is string[] arr) stored = arr;
        else if (raw is int i) stored = i;
        else if (raw is long l) stored = l;
        else if (raw is string s) stored = s;
        else if (raw is not null) stored = raw.ToString();

        _store.Items.Add(new TweakerBackupEntry
        {
            Path = NormalizeRegPath(path),
            Name = name ?? string.Empty,
            Exists = true,
            Kind = kindStr,
            Value = stored
        });
    }

    private TweakerBackupEntry? FindBackup(string path, string name)
    {
        string key = BackupKey(path, name);
        return _store.Items.FirstOrDefault(i => string.Equals(BackupKey(i.Path, i.Name), key, StringComparison.OrdinalIgnoreCase));
    }

    private void RestoreRegistryFromBackupOr(string path, string name, Action fallback)
    {
        TweakerBackupEntry? entry = FindBackup(path, name);
        if (entry is null)
        {
            fallback();
            return;
        }

        if (!entry.Exists)
        {
            DeleteRegistryValue(entry.Path, entry.Name);
            return;
        }

        if (!Enum.TryParse<TweakerRegistryValueKind>(entry.Kind, ignoreCase: true, out var kind))
        {
            kind = TweakerRegistryValueKind.String;
        }

        object? value = entry.Value;
        uint? dwordUInt = null;
        if (kind == TweakerRegistryValueKind.DWord && value is JsonElement je && je.ValueKind == JsonValueKind.Number)
        {
            if (je.TryGetInt32(out int i32)) value = i32;
            else if (je.TryGetInt64(out long i64)) { dwordUInt = unchecked((uint)i64); value = null; }
        }
        else if (kind == TweakerRegistryValueKind.DWord && value is long l)
        {
            if (l >= int.MinValue && l <= int.MaxValue) value = (int)l;
            else { dwordUInt = unchecked((uint)l); value = null; }
        }
        else if (kind == TweakerRegistryValueKind.QWord && value is JsonElement jeq && jeq.ValueKind == JsonValueKind.Number)
        {
            value = jeq.TryGetInt64(out long q) ? q : 0L;
        }
        else if (kind == TweakerRegistryValueKind.MultiString && value is JsonElement jea && jea.ValueKind == JsonValueKind.Array)
        {
            value = jea.EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToArray();
        }
        else if (kind == TweakerRegistryValueKind.Binary && value is JsonElement jeb && jeb.ValueKind == JsonValueKind.String)
        {
            value = jeb.GetString() ?? string.Empty;
        }
        else if (kind == TweakerRegistryValueKind.Binary && value is string bs)
        {
            value = bs;
        }
        else if (value is JsonElement jes)
        {
            value = jes.ValueKind switch
            {
                JsonValueKind.String => jes.GetString() ?? string.Empty,
                JsonValueKind.Number when jes.TryGetInt32(out int ni) => ni,
                JsonValueKind.Number when jes.TryGetInt64(out long nl) => nl,
                JsonValueKind.True => 1,
                JsonValueKind.False => 0,
                _ => jes.ToString()
            };
        }

        WriteRegistryValue(entry.Path, entry.Name, kind, value, dwordUInt);
    }
    private void ApplyRegistryTweak(TweakerDefinition tweak)
    {
        foreach (RegistryTweakEntry entry in tweak.RegistryEntries)
        {
            BackupRegistryValue(entry.Path, entry.Name);
            WriteRegistryValue(entry.Path, entry.Name, entry.Kind, entry.OnValue, entry.OnDWordUInt);
        }
    }

    private void RestoreRegistryTweak(TweakerDefinition tweak)
    {
        foreach (RegistryTweakEntry entry in tweak.RegistryEntries)
        {
            RestoreRegistryFromBackupOr(entry.Path, entry.Name, () =>
            {
                switch (entry.OffAction)
                {
                    case TweakerOffAction.Remove:
                    case TweakerOffAction.RestoreOriginalOrRemove:
                        DeleteRegistryValue(entry.Path, entry.Name);
                        break;
                    case TweakerOffAction.SetValue:
                    case TweakerOffAction.RestoreOriginalOrSetDefault:
                        WriteRegistryValue(entry.Path, entry.Name, entry.OffKind, entry.OffValue, entry.OffDWordUInt);
                        break;
                }
            });
        }
    }

    private static bool? GetRegistryTweakApplied(TweakerDefinition tweak)
    {
        if (tweak.RegistryEntries.Count == 0) return null;
        bool allMatch = true;
        foreach (RegistryTweakEntry entry in tweak.RegistryEntries)
        {
            object? current = ReadRegistryValue(entry.Path, entry.Name);
            bool matches = RegistryValueMatches(entry, current);
            if (!matches)
            {
                allMatch = false;
            }
        }

        return allMatch;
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
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}", writable: false);
            return key is not null;
        }
        catch { return false; }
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

    private static void RunSc(string args, int timeoutMs = 15000)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "sc.exe",
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi);
            if (p is null) return;
            p.WaitForExit(timeoutMs);
        }
        catch { /* best effort */ }
    }

    private static void StopServiceBestEffort(string name)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "sc.exe",
                Arguments = $"stop \"{name}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(10000);
        }
        catch { }
    }

    private static void SetServiceStartupTypeBestEffort(string name, string startupType)
    {
        // sc.exe config <name> start= <boot|system|auto|demand|disabled>
        string scStart = startupType.ToLowerInvariant() switch
        {
            "automatic" => "auto",
            "manual" => "demand",
            "disabled" => "disabled",
            _ => "demand"
        };
        RunSc($"config \"{name}\" start= {scStart}");
    }

    private bool? GetServiceTweakApplied(TweakerDefinition tweak)
    {
        var existing = tweak.ServiceEntries.Where(s => ServiceExists(s.ServiceName)).ToList();
        if (existing.Count == 0) return false;
        return existing.All(s => GetServiceStart(s.ServiceName) == 4);
    }

    private void ApplyServiceTweak(TweakerDefinition tweak)
    {
        foreach (ServiceTweakEntry svc in tweak.ServiceEntries)
        {
            if (!ServiceExists(svc.ServiceName)) continue;
            string regPath = $@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\{svc.ServiceName}";
            BackupRegistryValue(regPath, "Start");
            EnsureKey(regPath);
            WriteRegistryValue(regPath, "Start", TweakerRegistryValueKind.DWord, 4, null);
            StopServiceBestEffort(svc.ServiceName);
            SetServiceStartupTypeBestEffort(svc.ServiceName, "Disabled");
        }
    }

    private void RestoreServiceTweak(TweakerDefinition tweak)
    {
        foreach (ServiceTweakEntry svc in tweak.ServiceEntries)
        {
            if (!ServiceExists(svc.ServiceName)) continue;
            string regPath = $@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\{svc.ServiceName}";
            string key = BackupKey(regPath, "Start");
            TweakerBackupEntry? backup = FindBackup(regPath, "Start");
            if (backup is not null)
            {
                RestoreRegistryFromBackupOr(regPath, "Start", () => { });
                // Apply startup type based on restored value.
                int? start = GetServiceStart(svc.ServiceName);
                string startup = start switch
                {
                    2 => "Automatic",
                    3 => "Manual",
                    4 => "Disabled",
                    _ => svc.DefaultStartupType
                };
                SetServiceStartupTypeBestEffort(svc.ServiceName, startup);
            }
            else
            {
                // No backup - restore to default.
                int startValue = svc.DefaultStartupType.Equals("Automatic", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
                EnsureKey(regPath);
                WriteRegistryValue(regPath, "Start", TweakerRegistryValueKind.DWord, startValue, null);
                SetServiceStartupTypeBestEffort(svc.ServiceName, svc.DefaultStartupType);
            }
        }
    }
    // ---------------------------
    // Advanced state helpers
    // ---------------------------

    private bool TryGetAdvancedStateBool(string name, out bool value)
    {
        value = false;
        if (!_store.AdvancedState.TryGetValue(name, out object? raw) || raw is null) return false;
        if (raw is bool b) { value = b; return true; }
        if (raw is JsonElement je)
        {
            if (je.ValueKind == JsonValueKind.True) { value = true; return true; }
            if (je.ValueKind == JsonValueKind.False) { value = false; return true; }
            if (je.ValueKind == JsonValueKind.String && bool.TryParse(je.GetString(), out bool bs)) { value = bs; return true; }
        }
        if (raw is string s && bool.TryParse(s, out bool sb)) { value = sb; return true; }
        return false;
    }

    private bool TryGetAdvancedStateString(string name, out string value)
    {
        value = string.Empty;
        if (!_store.AdvancedState.TryGetValue(name, out object? raw) || raw is null) return false;
        if (raw is string s) { value = s; return true; }
        if (raw is JsonElement je && je.ValueKind == JsonValueKind.String) { value = je.GetString() ?? string.Empty; return true; }
        value = raw.ToString() ?? string.Empty;
        return !string.IsNullOrEmpty(value);
    }

    private void SetAdvancedState(string name, object? value)
    {
        _store.AdvancedState[name] = value;
    }

    private void RemoveAdvancedState(string name)
    {
        _store.AdvancedState.Remove(name);
    }

    private static (int exitCode, string output) RunProcess(string fileName, string arguments, int timeoutMs = 30000)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Не удалось запустить {fileName}.");
        string stdout = p.StandardOutput.ReadToEnd();
        string stderr = p.StandardError.ReadToEnd();
        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException($"{fileName} не завершился за {timeoutMs} мс.");
        }
        return (p.ExitCode, (stdout + Environment.NewLine + stderr).Trim());
    }

    private static (int exitCode, string output) RunPowerShell(string script, int timeoutMs = 60000)
    {
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return RunProcess("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}", timeoutMs);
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

    private bool? GetPowerPlanApplied()
    {
        string? current = GetActivePowerScheme();
        if (current is null) return null;
        return string.Equals(current, "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", StringComparison.OrdinalIgnoreCase);
    }

    private void ApplyHighPerformancePlan()
    {
        string? current = GetActivePowerScheme();
        if (current is null) throw new InvalidOperationException("Не удалось определить активную схему питания.");
        if (!TryGetAdvancedStateString("PowerSchemeOriginal", out _))
        {
            SetAdvancedState("PowerSchemeOriginal", current);
        }
        SetActivePowerScheme("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    }

    private void RestorePowerPlan()
    {
        if (TryGetAdvancedStateString("PowerSchemeOriginal", out string original))
        {
            SetActivePowerScheme(original);
            RemoveAdvancedState("PowerSchemeOriginal");
        }
        else
        {
            // Balanced default
            SetActivePowerScheme("381b4222-f694-41f0-9685-ff5bb260df2e");
        }
    }

    // ---------------------------
    // Hibernation
    // ---------------------------

    private static bool? GetHibernationDisabled()
    {
        try
        {
            string systemDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            string hiber = Path.Combine(systemDrive, "hiberfil.sys");
            return !File.Exists(hiber);
        }
        catch { return null; }
    }

    private void DisableHibernation()
    {
        if (!TryGetAdvancedStateBool("HibernateFileExisted", out _))
        {
            string systemDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            bool existed = File.Exists(Path.Combine(systemDrive, "hiberfil.sys"));
            SetAdvancedState("HibernateFileExisted", existed);
        }
        var (exit, output) = RunProcess("powercfg.exe", "/hibernate off");
        if (exit != 0) throw new InvalidOperationException("Не удалось отключить гибернацию. " + output);
    }

    private void RestoreHibernation()
    {
        bool wasEnabled = false;
        if (TryGetAdvancedStateBool("HibernateFileExisted", out bool saved)) wasEnabled = saved;
        string arg = wasEnabled ? "/hibernate on" : "/hibernate off";
        var (exit, output) = RunProcess("powercfg.exe", arg);
        if (exit != 0) throw new InvalidOperationException("Не удалось восстановить состояние гибернации. " + output);
        RemoveAdvancedState("HibernateFileExisted");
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

    private void ApplyBcdFlag(string flagName, string stateKey, bool enable)
    {
        bool? current = GetBcdFlag(flagName);
        if (current is null) throw new InvalidOperationException("Не удалось прочитать BCD.");
        if (!TryGetAdvancedStateBool(stateKey, out _))
        {
            SetAdvancedState(stateKey, current.Value);
        }
        var (exit, output) = RunProcess("bcdedit.exe", $"/set {flagName} {(enable ? "on" : "off")}");
        if (exit != 0)
            throw new InvalidOperationException($"BCDEdit отказал. Secure Boot может блокировать изменение. {output}");
    }

    private void RestoreBcdFlag(string flagName, string stateKey)
    {
        bool original = false;
        if (TryGetAdvancedStateBool(stateKey, out bool saved)) original = saved;
        var (exit, output) = RunProcess("bcdedit.exe", $"/set {flagName} {(original ? "on" : "off")}");
        if (exit != 0)
            throw new InvalidOperationException($"BCDEdit отказал. {output}");
        RemoveAdvancedState(stateKey);
    }

    // ---------------------------
    // Defender realtime
    // ---------------------------

    private bool? GetDefenderRealtimeDisabled()
    {
        try
        {
            // Check policy registry first (most deterministic)
            object? policy = ReadRegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring");
            if (policy is int pi && pi == 1) return true;

            // Try PowerShell Get-MpPreference
            var (exit, output) = RunPowerShell("(Get-MpPreference).DisableRealtimeMonitoring");
            if (exit == 0)
            {
                string v = output.Trim();
                if (string.Equals(v, "True", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(v, "False", StringComparison.OrdinalIgnoreCase)) return false;
            }

            if (policy is int pi2 && pi2 == 0) return false;
            return null;
        }
        catch { return null; }
    }

    private void ApplyDefenderDisable()
    {
        // Save original
        if (!TryGetAdvancedStateBool("DefenderRealtimeOriginal", out _))
        {
            bool? current = null;
            try
            {
                var (exit, output) = RunPowerShell("(Get-MpPreference).DisableRealtimeMonitoring");
                if (exit == 0)
                {
                    if (string.Equals(output.Trim(), "True", StringComparison.OrdinalIgnoreCase)) current = true;
                    else if (string.Equals(output.Trim(), "False", StringComparison.OrdinalIgnoreCase)) current = false;
                }
            }
            catch { }
            SetAdvancedState("DefenderRealtimeOriginal", current ?? false);
        }

        var (ex, outp) = RunPowerShell("Set-MpPreference -DisableRealtimeMonitoring $true -ErrorAction Stop");
        if (ex != 0)
        {
            throw new InvalidOperationException("Не удалось отключить защиту в реальном времени (возможно, включена Tamper Protection). " + outp);
        }

        // Also set policy keys (as script does)
        BackupRegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware");
        BackupRegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring");
        EnsureKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender");
        WriteRegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", TweakerRegistryValueKind.DWord, 1, null);
        EnsureKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection");
        WriteRegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring", TweakerRegistryValueKind.DWord, 1, null);
    }

    private void RestoreDefenderDisable()
    {
        bool original = false;
        if (TryGetAdvancedStateBool("DefenderRealtimeOriginal", out bool saved)) original = saved;
        var (ex, outp) = RunPowerShell($"Set-MpPreference -DisableRealtimeMonitoring {((original) ? "$true" : "$false")} -ErrorAction Stop");
        if (ex != 0)
        {
            throw new InvalidOperationException("Не удалось восстановить настройку Defender. " + outp);
        }

        RestoreRegistryFromBackupOr(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", () => DeleteRegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware"));
        RestoreRegistryFromBackupOr(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring", () => DeleteRegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring"));
        RemoveAdvancedState("DefenderRealtimeOriginal");
    }
    // ---------------------------
    // Windows Update block
    // ---------------------------

    private bool? GetWindowsUpdateBlocked(TweakerDefinition tweak)
    {
        bool? regApplied = GetRegistryTweakApplied(tweak);
        int? wua = GetServiceStart("wuauserv");
        bool serviceDisabled = wua == 4;
        if (regApplied == true || serviceDisabled) return true;
        if (regApplied == false) return false;
        return null;
    }

    private void ApplyWindowsUpdateBlock(TweakerDefinition tweak)
    {
        ApplyRegistryTweak(tweak);
        foreach (ServiceTweakEntry svc in tweak.ServiceEntries)
        {
            if (!ServiceExists(svc.ServiceName)) continue;
            string regPath = $@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\{svc.ServiceName}";
            BackupRegistryValue(regPath, "Start");
            EnsureKey(regPath);
            WriteRegistryValue(regPath, "Start", TweakerRegistryValueKind.DWord, 4, null);
            StopServiceBestEffort(svc.ServiceName);
            SetServiceStartupTypeBestEffort(svc.ServiceName, "Disabled");
        }
    }

    private void RestoreWindowsUpdateBlock(TweakerDefinition tweak)
    {
        RestoreRegistryTweak(tweak);
        foreach (ServiceTweakEntry svc in tweak.ServiceEntries)
        {
            if (!ServiceExists(svc.ServiceName)) continue;
            string regPath = $@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\{svc.ServiceName}";
            TweakerBackupEntry? backup = FindBackup(regPath, "Start");
            if (backup is not null)
            {
                RestoreRegistryFromBackupOr(regPath, "Start", () => { });
                int? start = GetServiceStart(svc.ServiceName);
                string startup = start switch { 2 => "Automatic", 3 => "Manual", 4 => "Disabled", _ => svc.DefaultStartupType };
                SetServiceStartupTypeBestEffort(svc.ServiceName, startup);
            }
            else
            {
                int startValue = svc.DefaultStartupType.Equals("Automatic", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
                EnsureKey(regPath);
                WriteRegistryValue(regPath, "Start", TweakerRegistryValueKind.DWord, startValue, null);
                SetServiceStartupTypeBestEffort(svc.ServiceName, svc.DefaultStartupType);
            }
        }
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
            if (tweak.MinimumBuild.HasValue && Environment.OSVersion.Version.Build < tweak.MinimumBuild.Value) { skipped++; continue; }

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
        int restored = 0, failed = 0;
        // Restore registry-backed items from backup
        List<TweakerBackupEntry> items;
        Dictionary<string, object?> adv;
        lock (_sync)
        {
            items = _store.Items.ToList();
            adv = new Dictionary<string, object?>(_store.AdvancedState, StringComparer.OrdinalIgnoreCase);
        }

        foreach (TweakerBackupEntry entry in items)
        {
            try
            {
                lock (_sync)
                {
                    RestoreRegistryFromBackupOr(entry.Path, entry.Name, () => DeleteRegistryValue(entry.Path, entry.Name));
                }
                restored++;
            }
            catch (Exception ex)
            {
                failed++;
                _logger.Warn("Tweaker", $"Не удалось восстановить {entry.Path}\\{entry.Name}: {ex.Message}");
            }
        }

        // Restore service startups for service tweaks where we backed up Start
        foreach (TweakerDefinition tweak in TweakerCatalog.Tweaks.Where(t => t.Kind == TweakerKind.ServiceDisable || t.Kind == TweakerKind.WindowsUpdateBlock))
        {
            foreach (ServiceTweakEntry svc in tweak.ServiceEntries)
            {
                try
                {
                    string regPath = $@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\{svc.ServiceName}";
                    TweakerBackupEntry? backup = FindBackup(regPath, "Start");
                    if (backup is not null)
                    {
                        lock (_sync)
                        {
                            RestoreRegistryFromBackupOr(regPath, "Start", () => { });
                        }
                        int? start = GetServiceStart(svc.ServiceName);
                        string startup = start switch { 2 => "Automatic", 3 => "Manual", 4 => "Disabled", _ => svc.DefaultStartupType };
                        SetServiceStartupTypeBestEffort(svc.ServiceName, startup);
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    _logger.Warn("Tweaker", $"Не удалось восстановить службу {svc.ServiceName}: {ex.Message}");
                }
            }
        }

        // Advanced state restores
        lock (_sync)
        {
            if (adv.ContainsKey("DefenderRealtimeOriginal"))
            {
                try { RestoreDefenderDisable(); } catch (Exception ex) { failed++; _logger.Warn("Tweaker", $"Defender restore: {ex.Message}"); }
            }
            if (adv.ContainsKey("BcdTestSigningOriginal"))
            {
                try { RestoreBcdFlag("testsigning", "BcdTestSigningOriginal"); } catch (Exception ex) { failed++; _logger.Warn("Tweaker", $"testsigning restore: {ex.Message}"); }
            }
            if (adv.ContainsKey("BcdNoIntegrityOriginal"))
            {
                try { RestoreBcdFlag("nointegritychecks", "BcdNoIntegrityOriginal"); } catch (Exception ex) { failed++; _logger.Warn("Tweaker", $"nointegritychecks restore: {ex.Message}"); }
            }
            if (adv.ContainsKey("PowerSchemeOriginal"))
            {
                try { RestorePowerPlan(); } catch (Exception ex) { failed++; _logger.Warn("Tweaker", $"Power plan restore: {ex.Message}"); }
            }
            if (adv.ContainsKey("HibernateFileExisted"))
            {
                try { RestoreHibernation(); } catch (Exception ex) { failed++; _logger.Warn("Tweaker", $"Hibernation restore: {ex.Message}"); }
            }

            if (failed == 0)
            {
                _store.Items.Clear();
                _store.AdvancedState.Clear();
            }
            SaveStore();
        }

        return (restored, failed);
    }

    public int BackupCount
    {
        get { lock (_sync) return _store.Items.Count; }
    }

    public int AdvancedStateCount
    {
        get { lock (_sync) return _store.AdvancedState.Count; }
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

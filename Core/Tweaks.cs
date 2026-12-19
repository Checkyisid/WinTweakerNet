using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace WinTweakerNet.Core;

public sealed class TweakException : Exception
{
    public TweakException(string message) : base(message) { }
    public TweakException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Current state: true = desired behavior enabled, null = mixed/unknown.</summary>
public sealed record TweakState(bool? Value, string Detail = "");

public static class TweakGroups
{
    public const string Privacy = "Приватность";
    public const string Explorer = "Проводник";
    public const string Accessibility = "Специальные возможности";

    public static readonly string[] Order = [Privacy, Explorer, Accessibility];
}

public abstract class Tweak
{
    public abstract string Id { get; }
    public abstract string Group { get; }
    public abstract string Title { get; }
    public abstract string Description { get; }
    public virtual string Warning => string.Empty;
    public virtual bool RequiresAdmin => false;
    public virtual bool NeedsExplorerRestart => false;

    /// <summary>Return (available, reason) for the current Windows version.</summary>
    public virtual (bool Available, string Reason) Availability() => (true, string.Empty);

    /// <summary>Backup entry names used by this tweak.</summary>
    public virtual IEnumerable<string> BackupKeys() => Array.Empty<string>();

    /// <summary>Original on/off state stored in the backup, if known.</summary>
    public virtual bool? OriginalState(BackupStore backup) => null;

    public abstract TweakState ReadState();
    public abstract List<string> Enable(BackupStore backup);
    public abstract List<string> Disable(BackupStore backup);
    public abstract List<string> Reset(BackupStore backup);

    public static bool ValuesEqual(object? actual, object? expected)
    {
        if (expected is int or long)
        {
            try
            {
                if (actual is null)
                {
                    return false;
                }
                return Convert.ToInt64(actual, CultureInfo.InvariantCulture) == Convert.ToInt64(expected, CultureInfo.InvariantCulture);
            }
            catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
            {
                return false;
            }
        }

        return string.Equals(
            Convert.ToString(actual, CultureInfo.InvariantCulture),
            Convert.ToString(expected, CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }
}

/// <summary>A tweak that maps directly to one registry value.</summary>
public sealed class RegistryValueTweak : Tweak
{
    public override string Id { get; }
    public override string Group { get; }
    public override string Title { get; }
    public override string Description { get; }
    public override string Warning { get; }
    public override bool RequiresAdmin { get; }

    public RegHive Hive { get; }
    public string Path { get; }
    public string Name { get; }
    public object OnValue { get; }
    public object OffValue { get; }
    public RegistryValueKind ValueType { get; }
    public bool NotifyShell { get; }
    public string BackupKey { get; }

    public RegistryValueTweak(
        string id,
        string group,
        string title,
        string description,
        RegHive hive,
        string path,
        string name,
        object onValue,
        object offValue,
        RegistryValueKind valueType,
        string warning = "",
        bool requiresAdmin = false,
        bool notifyShell = false)
    {
        Id = id;
        Group = group;
        Title = title;
        Description = description;
        Hive = hive;
        Path = path;
        Name = name;
        OnValue = onValue;
        OffValue = offValue;
        ValueType = valueType;
        Warning = warning;
        RequiresAdmin = requiresAdmin;
        NotifyShell = notifyShell;
        BackupKey = $"registry:{id}";
    }

    public override IEnumerable<string> BackupKeys() => [BackupKey];

    public override TweakState ReadState()
    {
        RegValueInfo result = RegistryAccess.ReadValue(Hive, Path, Name);
        if (!result.Exists)
        {
            return new TweakState(false, "Параметр не настроен — Windows использует поведение по умолчанию.");
        }
        if (ValuesEqual(result.Value, OnValue))
        {
            return new TweakState(true, "Параметр включён.");
        }
        if (ValuesEqual(result.Value, OffValue))
        {
            return new TweakState(false, "Параметр выключен.");
        }
        return new TweakState(null, "В реестре задано нестандартное значение — состояние не определено.");
    }

    public override bool? OriginalState(BackupStore backup)
    {
        if (backup.Get(BackupKey) is not JsonObject snapshot)
        {
            return null;
        }
        if (!JsonHelpers.GetBool(snapshot, "exists"))
        {
            return false;
        }
        object? value = JsonHelpers.JsonToValue(snapshot["value"]);
        if (ValuesEqual(value, OnValue))
        {
            return true;
        }
        if (ValuesEqual(value, OffValue))
        {
            return false;
        }
        return null;
    }

    public override List<string> Enable(BackupStore backup)
    {
        backup.Ensure(BackupKey, () => RegistryAccess.SnapshotValue(Hive, Path, Name));
        RegistryAccess.WriteValue(Hive, Path, Name, OnValue, ValueType);
        if (NotifyShell)
        {
            RegistryAccess.NotifyShellChange();
        }
        AppLog.Info($"Tweak enabled: {Id}");
        return [];
    }

    public override List<string> Disable(BackupStore backup)
    {
        JsonNode? snapshot = backup.Get(BackupKey);
        if (snapshot is not null)
        {
            RegistryAccess.RestoreValue(Hive, Path, Name, snapshot);
        }
        else
        {
            RegistryAccess.WriteValue(Hive, Path, Name, OffValue, ValueType);
        }
        if (NotifyShell)
        {
            RegistryAccess.NotifyShellChange();
        }
        AppLog.Info($"Tweak disabled: {Id}");
        return [];
    }

    public override List<string> Reset(BackupStore backup)
    {
        JsonNode? snapshot = backup.Get(BackupKey);
        if (snapshot is null)
        {
            return [];
        }
        RegistryAccess.RestoreValue(Hive, Path, Name, snapshot);
        backup.Remove(BackupKey);
        if (NotifyShell)
        {
            RegistryAccess.NotifyShellChange();
        }
        AppLog.Info($"Tweak reset: {Id}");
        return [];
    }
}

/// <summary>Basic telemetry tweak: diagnostics policy, advertising ID and DiagTrack.</summary>
public sealed class TelemetryTweak : Tweak
{
    private const string TelemetryPolicy = @"SOFTWARE\Policies\Microsoft\Windows\DataCollection";
    private const string AdvertisingInfo = @"SOFTWARE\Microsoft\Windows\CurrentVersion\AdvertisingInfo";
    public const string DiagTrack = "DiagTrack";

    public const string AllowKey = "telemetry:allow";
    public const string AdKey = "telemetry:ad";
    public const string ServiceKey = "telemetry:diagtrack";

    public override string Id => "telemetry";
    public override string Group => TweakGroups.Privacy;
    public override string Title => "Отключить телеметрию";
    public override string Description =>
        "Отключает политику диагностических данных, рекламный ID и службу DiagTrack. " +
        "Это базовый набор: некоторые каналы телеметрии Windows могут оставаться активными.";
    public override string Warning =>
        "Может повлиять на «Поиск устройства», отзывы и часть корпоративных сценариев. " +
        "Для полного применения нужны права администратора.";
    public override bool RequiresAdmin => true;

    public override IEnumerable<string> BackupKeys() => [AllowKey, AdKey, ServiceKey];

    private static string ServicePath => $@"SYSTEM\CurrentControlSet\Services\{DiagTrack}";

    private static bool ServiceExists()
    {
        try
        {
            return RegistryAccess.KeyExists(RegHive.HKLM, ServicePath);
        }
        catch (RegistryException)
        {
            return false;
        }
    }

    public override TweakState ReadState()
    {
        RegValueInfo allow = RegistryAccess.ReadValue(RegHive.HKLM, TelemetryPolicy, "AllowTelemetry");
        RegValueInfo ad = RegistryAccess.ReadValue(RegHive.HKCU, AdvertisingInfo, "Enabled");
        int? startType = ServiceControl.ReadStartType(DiagTrack);
        bool serviceExists = ServiceExists();

        bool allowOn = allow.Exists && ValuesEqual(allow.Value, 0);
        bool adOn = ad.Exists && ValuesEqual(ad.Value, 0);
        bool serviceOn;
        bool serviceOff;
        if (serviceExists)
        {
            serviceOn = startType == ServiceControl.ServiceDisabled;
            serviceOff = startType is not null && startType != ServiceControl.ServiceDisabled;
        }
        else
        {
            serviceOn = true;
            serviceOff = false;
        }

        bool? value;
        if (allowOn && adOn && serviceOn)
        {
            value = true;
        }
        else if (!allowOn && !adOn && serviceOff)
        {
            value = false;
        }
        else
        {
            value = null;
        }

        string serviceText;
        if (serviceExists)
        {
            serviceText = startType switch
            {
                ServiceControl.ServiceDisabled => "отключена",
                ServiceControl.ServiceAutoStart => "автозапуск",
                ServiceControl.ServiceDemandStart => "вручную",
                ServiceControl.ServiceBootStart => "загрузочная",
                ServiceControl.ServiceSystemStart => "системная",
                null => "тип неизвестен",
                _ => $"тип {startType}"
            };
        }
        else
        {
            serviceText = "служба отсутствует";
        }

        string detail =
            $"Политика: {(allowOn ? "отключена" : "не отключена")} · " +
            $"Рекламный ID: {(adOn ? "отключён" : "не отключён")} · " +
            $"DiagTrack: {serviceText}";
        return new TweakState(value, detail);
    }

    public override bool? OriginalState(BackupStore backup)
    {
        JsonNode? allow = backup.Get(AllowKey);
        JsonNode? ad = backup.Get(AdKey);
        JsonNode? service = backup.Get(ServiceKey);
        if (allow is null && ad is null && service is null)
        {
            return null;
        }

        static bool? RegistryEnabled(JsonNode? snapshot)
        {
            if (snapshot is not JsonObject obj)
            {
                return null;
            }
            if (!JsonHelpers.GetBool(obj, "exists"))
            {
                return false;
            }
            return ValuesEqual(JsonHelpers.JsonToValue(obj["value"]), 0);
        }

        static bool? ServiceEnabled(JsonNode? snapshot)
        {
            if (snapshot is not JsonObject obj)
            {
                return null;
            }
            if (!obj.TryGetPropertyValue("start_type", out JsonNode? startType) || startType is null)
            {
                return true;
            }
            return JsonHelpers.ToInt(startType) == ServiceControl.ServiceDisabled;
        }

        bool?[] components = [RegistryEnabled(allow), RegistryEnabled(ad), ServiceEnabled(service)];
        if (components.All(item => item == true))
        {
            return true;
        }
        if (components.All(item => item == false))
        {
            return false;
        }
        return null;
    }

    private static JsonObject ServiceSnapshot()
    {
        int? startType = ServiceControl.ReadStartType(DiagTrack);
        bool? running = ServiceControl.IsRunning(DiagTrack);
        return new JsonObject
        {
            ["kind"] = "service",
            ["name"] = DiagTrack,
            ["start_type"] = startType is null ? null : JsonValue.Create(startType.Value),
            ["was_running"] = running is null ? null : JsonValue.Create(running.Value)
        };
    }

    private static void WritePolicy(bool enabled)
    {
        int value = enabled ? 0 : 1;
        RegistryAccess.WriteValue(RegHive.HKLM, TelemetryPolicy, "AllowTelemetry", value, RegistryValueKind.DWord);
        RegistryAccess.WriteValue(RegHive.HKCU, AdvertisingInfo, "Enabled", value, RegistryValueKind.DWord);
    }

    public override List<string> Enable(BackupStore backup)
    {
        backup.Ensure(AllowKey, () => RegistryAccess.SnapshotValue(RegHive.HKLM, TelemetryPolicy, "AllowTelemetry"));
        backup.Ensure(AdKey, () => RegistryAccess.SnapshotValue(RegHive.HKCU, AdvertisingInfo, "Enabled"));
        backup.Ensure(ServiceKey, ServiceSnapshot);

        WritePolicy(true);
        var warnings = new List<string>();
        if (ServiceExists())
        {
            try
            {
                ServiceControl.SetStartType(DiagTrack, ServiceControl.ServiceDisabled);
                ServiceControl.StopService(DiagTrack);
            }
            catch (ServiceException ex)
            {
                warnings.Add($"Служба DiagTrack: {ex.Message}");
            }
        }
        else
        {
            warnings.Add("Служба DiagTrack не найдена — изменены только политики.");
        }
        AppLog.Info("Tweak enabled: telemetry");
        return warnings;
    }

    public override List<string> Disable(BackupStore backup)
    {
        var warnings = new List<string>();
        JsonNode? allowSnapshot = backup.Get(AllowKey);
        JsonNode? adSnapshot = backup.Get(AdKey);

        if (allowSnapshot is not null)
        {
            RegistryAccess.RestoreValue(RegHive.HKLM, TelemetryPolicy, "AllowTelemetry", allowSnapshot);
        }
        else
        {
            RegistryAccess.WriteValue(RegHive.HKLM, TelemetryPolicy, "AllowTelemetry", 1, RegistryValueKind.DWord);
        }

        if (adSnapshot is not null)
        {
            RegistryAccess.RestoreValue(RegHive.HKCU, AdvertisingInfo, "Enabled", adSnapshot);
        }
        else
        {
            RegistryAccess.WriteValue(RegHive.HKCU, AdvertisingInfo, "Enabled", 1, RegistryValueKind.DWord);
        }

        JsonNode? serviceSnapshot = backup.Get(ServiceKey);
        if (!ServiceExists())
        {
            warnings.Add("Служба DiagTrack не найдена.");
            return warnings;
        }

        try
        {
            int startType;
            if (serviceSnapshot is JsonObject serviceObject)
            {
                startType = JsonHelpers.ToInt(serviceObject["start_type"]) ?? ServiceControl.ServiceAutoStart;
            }
            else
            {
                startType = ServiceControl.ServiceAutoStart;
            }
            ServiceControl.SetStartType(DiagTrack, startType);
            if (startType == ServiceControl.ServiceDisabled)
            {
                ServiceControl.StopService(DiagTrack);
            }
            else
            {
                ServiceControl.StartService(DiagTrack);
            }
        }
        catch (ServiceException ex)
        {
            warnings.Add($"Служба DiagTrack: {ex.Message}");
        }

        AppLog.Info("Tweak disabled: telemetry");
        return warnings;
    }

    public override List<string> Reset(BackupStore backup)
    {
        var warnings = new List<string>();

        JsonNode? allowSnapshot = backup.Get(AllowKey);
        if (allowSnapshot is not null)
        {
            RegistryAccess.RestoreValue(RegHive.HKLM, TelemetryPolicy, "AllowTelemetry", allowSnapshot);
            backup.Remove(AllowKey);
        }

        JsonNode? adSnapshot = backup.Get(AdKey);
        if (adSnapshot is not null)
        {
            RegistryAccess.RestoreValue(RegHive.HKCU, AdvertisingInfo, "Enabled", adSnapshot);
            backup.Remove(AdKey);
        }

        JsonNode? serviceSnapshot = backup.Get(ServiceKey);
        if (serviceSnapshot is JsonObject serviceObject)
        {
            try
            {
                if (ServiceExists())
                {
                    int? startType = JsonHelpers.ToInt(serviceObject["start_type"]);
                    if (startType is not null)
                    {
                        ServiceControl.SetStartType(DiagTrack, startType.Value);
                    }
                    bool? wasRunning = JsonHelpers.ToBool(serviceObject["was_running"]);
                    if (wasRunning is true)
                    {
                        ServiceControl.StartService(DiagTrack);
                    }
                    else if (wasRunning is false)
                    {
                        ServiceControl.StopService(DiagTrack);
                    }
                }
                backup.Remove(ServiceKey);
            }
            catch (ServiceException ex)
            {
                warnings.Add($"Служба DiagTrack: {ex.Message}");
            }
        }

        AppLog.Info("Tweak reset: telemetry");
        return warnings;
    }
}

/// <summary>Classic Windows 11 context menu (CLSID key under HKCU\Software\Classes).</summary>
public sealed class ClassicMenuTweak : Tweak
{
    private const string ClassicMenu = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";

    public override string Id => "classic_menu";
    public override string Group => TweakGroups.Explorer;
    public override string Title => "Классическое контекстное меню Windows 11";
    public override string Description =>
        "Возвращает полное контекстное меню Windows 10 без пункта «Показать дополнительные параметры».";
    public override string Warning =>
        "Для применения требуется перезапуск проводника. На новых сборках Windows 11 поведение этого ключа может отличаться.";
    public override bool NeedsExplorerRestart => true;

    public string BackupKey => "registry_key:classic_menu";

    public override IEnumerable<string> BackupKeys() => [BackupKey];

    public override (bool Available, string Reason) Availability()
    {
        int build = Environment.OSVersion.Version.Build;
        if (build < 22000)
        {
            return (false, "Доступно только в Windows 11 (сборка 22000 и выше).");
        }
        return (true, string.Empty);
    }

    public override TweakState ReadState()
    {
        if (!RegistryAccess.KeyExists(RegHive.HKCU, ClassicMenu))
        {
            return new TweakState(false, "Классическое меню выключено.");
        }
        RegValueInfo defaultValue = RegistryAccess.ReadValue(RegHive.HKCU, ClassicMenu, string.Empty);
        if (!defaultValue.Exists || defaultValue.Value is string text && text.Length == 0)
        {
            return new TweakState(true, "Классическое меню включено.");
        }
        return new TweakState(null, "В реестре задано нестандартное значение — состояние не определено.");
    }

    public override bool? OriginalState(BackupStore backup)
    {
        if (backup.Get(BackupKey) is not JsonObject snapshot)
        {
            return null;
        }
        if (!JsonHelpers.GetBool(snapshot, "exists"))
        {
            return false;
        }
        if (snapshot["values"] is JsonArray values)
        {
            foreach (JsonNode? entry in values)
            {
                if (entry is JsonObject entryObject && JsonHelpers.ToStr(entryObject["name"]) == string.Empty)
                {
                    object? value = JsonHelpers.JsonToValue(entryObject["value"]);
                    return value is string s && s.Length == 0 ? true : null;
                }
            }
        }
        return true;
    }

    public override List<string> Enable(BackupStore backup)
    {
        backup.Ensure(BackupKey, () => RegistryAccess.SnapshotKey(RegHive.HKCU, ClassicMenu));
        RegistryAccess.WriteValue(RegHive.HKCU, ClassicMenu, string.Empty, string.Empty, RegistryValueKind.String);
        AppLog.Info("Tweak enabled: classic_menu");
        return [];
    }

    public override List<string> Disable(BackupStore backup)
    {
        RegistryAccess.DeleteTree(RegHive.HKCU, ClassicMenu);
        AppLog.Info("Tweak disabled: classic_menu");
        return [];
    }

    public override List<string> Reset(BackupStore backup)
    {
        JsonNode? snapshot = backup.Get(BackupKey);
        if (snapshot is null)
        {
            return [];
        }
        RegistryAccess.RestoreKey(RegHive.HKCU, ClassicMenu, snapshot);
        backup.Remove(BackupKey);
        AppLog.Info("Tweak reset: classic_menu");
        return [];
    }
}

/// <summary>Applies tweaks and keeps their original state in a backup store.</summary>
public sealed class TweakManager
{
    private const string ExplorerAdvanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string StickyKeys = @"Control Panel\Accessibility\StickyKeys";

    private readonly Dictionary<string, Tweak> _byId;

    public BackupStore Backup { get; }
    public IReadOnlyList<Tweak> Tweaks { get; }

    public TweakManager(BackupStore? backup = null, IEnumerable<Tweak>? tweaks = null)
    {
        Backup = backup ?? new BackupStore();
        Tweaks = (tweaks ?? DefaultTweaks()).ToList();
        _byId = new Dictionary<string, Tweak>(StringComparer.Ordinal);
        foreach (Tweak tweak in Tweaks)
        {
            if (!_byId.TryAdd(tweak.Id, tweak))
            {
                throw new ArgumentException("Tweak ids must be unique");
            }
        }
    }

    public Tweak Get(string tweakId)
    {
        if (!_byId.TryGetValue(tweakId, out Tweak? tweak))
        {
            throw new TweakException($"Неизвестный твик: {tweakId}");
        }
        return tweak;
    }

    public Dictionary<string, List<Tweak>> Grouped()
    {
        var result = new Dictionary<string, List<Tweak>>(StringComparer.Ordinal);
        foreach (string group in TweakGroups.Order)
        {
            result[group] = new List<Tweak>();
        }
        foreach (Tweak tweak in Tweaks)
        {
            if (!result.TryGetValue(tweak.Group, out List<Tweak>? list))
            {
                list = new List<Tweak>();
                result[tweak.Group] = list;
            }
            list.Add(tweak);
        }
        return result;
    }

    public List<string> SetEnabled(string tweakId, bool enabled)
    {
        Tweak tweak = Get(tweakId);
        var (available, reason) = tweak.Availability();
        if (!available)
        {
            throw new TweakException(reason);
        }
        if (tweak.RequiresAdmin && !Admin.IsAdmin())
        {
            throw new TweakException(
                "Для этого действия нужны права администратора. Перезапустите WinTweaker от имени администратора.");
        }
        try
        {
            return enabled ? tweak.Enable(Backup) : tweak.Disable(Backup);
        }
        catch (Exception ex) when (ex is RegistryException or ServiceException or BackupException)
        {
            throw new TweakException(ex.Message, ex);
        }
    }

    public List<string> Reset(string tweakId)
    {
        Tweak tweak = Get(tweakId);
        if (tweak.RequiresAdmin && !Admin.IsAdmin())
        {
            throw new TweakException("Для сброса нужны права администратора.");
        }
        try
        {
            return tweak.Reset(Backup);
        }
        catch (Exception ex) when (ex is RegistryException or ServiceException or BackupException)
        {
            throw new TweakException(ex.Message, ex);
        }
    }

    public List<string> ResetAll()
    {
        var warnings = new List<string>();
        foreach (Tweak tweak in Tweaks)
        {
            if (!tweak.BackupKeys().Any(Backup.Has))
            {
                continue;
            }
            if (tweak.RequiresAdmin && !Admin.IsAdmin())
            {
                warnings.Add($"{tweak.Title}: нужны права администратора.");
                continue;
            }
            try
            {
                warnings.AddRange(tweak.Reset(Backup));
            }
            catch (Exception ex) when (ex is RegistryException or ServiceException or BackupException)
            {
                warnings.Add($"{tweak.Title}: {ex.Message}");
            }
        }
        return warnings;
    }

    public bool HasChanges()
    {
        return Tweaks.Any(tweak => tweak.BackupKeys().Any(Backup.Has));
    }

    /// <summary>Create the tweak set shipped with WinTweaker 1.0.0.</summary>
    public static List<Tweak> DefaultTweaks()
    {
        return
        [
            new TelemetryTweak(),
            new ClassicMenuTweak(),
            new RegistryValueTweak(
                id: "hidden_files",
                group: TweakGroups.Explorer,
                title: "Показывать скрытые файлы",
                description: "Включает отображение скрытых файлов и папок в Проводнике.",
                hive: RegHive.HKCU,
                path: ExplorerAdvanced,
                name: "Hidden",
                onValue: 1,
                offValue: 2,
                valueType: RegistryValueKind.DWord,
                warning: "Если Проводник не обновился сразу, нажмите F5.",
                notifyShell: true),
            new RegistryValueTweak(
                id: "file_extensions",
                group: TweakGroups.Explorer,
                title: "Показывать расширения файлов",
                description: "Показывает расширения у известных типов файлов.",
                hive: RegHive.HKCU,
                path: ExplorerAdvanced,
                name: "HideFileExt",
                onValue: 0,
                offValue: 1,
                valueType: RegistryValueKind.DWord,
                warning: "Если Проводник не обновился сразу, нажмите F5.",
                notifyShell: true),
            new RegistryValueTweak(
                id: "sticky_keys",
                group: TweakGroups.Accessibility,
                title: "Отключить вызов залипания клавиш",
                description:
                    "Отключает появление окна залипания клавиш при пятикратном нажатии Shift. " +
                    "Сама специальная возможность остаётся доступной в параметрах Windows.",
                hive: RegHive.HKCU,
                path: StickyKeys,
                name: "Flags",
                onValue: "506",
                offValue: "510",
                valueType: RegistryValueKind.String,
                warning: "Изменение может примениться только после выхода и входа в систему.")
        ];
    }
}

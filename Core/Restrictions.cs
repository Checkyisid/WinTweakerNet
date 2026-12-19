using System.Globalization;
using System.Text.Json.Nodes;

namespace WinTweakerNet.Core;

public sealed class RestrictionException : Exception
{
    public RestrictionException(string message) : base(message) { }
    public RestrictionException(string message, Exception inner) : base(message, inner) { }
}

public sealed record Location(RegHive Hive, string Path, string Name);

public sealed record RestrictionState(bool Blocked, IReadOnlyList<string> Details);

/// <summary>A named restriction with all known registry locations.</summary>
public sealed class Restriction
{
    public string Id { get; }
    public string Title { get; }
    public string Description { get; }
    public IReadOnlyList<Location> Locations { get; }

    public Restriction(string id, string title, string description, params Location[] locations)
    {
        Id = id;
        Title = title;
        Description = description;
        Locations = locations;
    }

    public RestrictionState ReadState()
    {
        var details = new List<string>();
        foreach (Location location in Locations)
        {
            RegValueInfo result = RegistryAccess.ReadValue(location.Hive, location.Path, location.Name);
            if (result.Exists && RestrictionManager.IsBlockingValue(result.Value))
            {
                details.Add($"{location.Hive}\\{location.Path} [{location.Name}] = {result.Value}");
            }
        }
        return new RestrictionState(details.Count > 0, details);
    }
}

/// <summary>Reads and removes common Windows restriction policies, keeping originals in a backup store.</summary>
public sealed class RestrictionManager
{
    private const string PolicySystem = @"Software\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string PolicyExplorer = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    private const string PolicyActiveDesktop = @"Software\Microsoft\Windows\CurrentVersion\Policies\ActiveDesktop";
    private const string PolicyCommandPrompt = @"Software\Policies\Microsoft\Windows\System";
    private const string BackupPrefix = "unlock:";

    private readonly Dictionary<string, Restriction> _byId;

    public BackupStore Backup { get; }
    public IReadOnlyList<Restriction> Restrictions { get; }

    public RestrictionManager(BackupStore? backup = null, IEnumerable<Restriction>? restrictions = null)
    {
        Backup = backup ?? new BackupStore();
        Restrictions = (restrictions ?? DefaultRestrictions()).ToList();
        _byId = new Dictionary<string, Restriction>(StringComparer.Ordinal);
        foreach (Restriction restriction in Restrictions)
        {
            if (!_byId.TryAdd(restriction.Id, restriction))
            {
                throw new ArgumentException("Restriction ids must be unique");
            }
        }
    }

    public Restriction Get(string restrictionId)
    {
        if (!_byId.TryGetValue(restrictionId, out Restriction? restriction))
        {
            throw new RestrictionException($"Неизвестное ограничение: {restrictionId}");
        }
        return restriction;
    }

    public RestrictionState ReadState(string restrictionId) => Get(restrictionId).ReadState();

    public bool HasChanges() => Backup.Keys().Any(key => key.StartsWith(BackupPrefix, StringComparison.Ordinal));

    private static string BackupKey(Restriction restriction, int index) => $"{BackupPrefix}{restriction.Id}:{index}";

    private static void RequireAdmin()
    {
        if (!Admin.IsAdmin())
        {
            throw new RestrictionException(
                "Для разблокировки нужны права администратора. Перезапустите WinTweaker от имени администратора.");
        }
    }

    /// <summary>Return true when a policy value means "restriction is active".</summary>
    public static bool IsBlockingValue(object? value)
    {
        switch (value)
        {
            case null:
                return false;
            case bool flag:
                return flag;
            case int number:
                return number != 0;
            case long longNumber:
                return longNumber != 0;
            case byte[] bytes:
                return bytes.Any(b => b != 0);
            default:
                string text = (Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty).Trim().ToLowerInvariant();
                if (text.Length == 0)
                {
                    return false;
                }
                if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed))
                {
                    return parsed != 0;
                }
                return text is not ("false" or "no" or "off");
        }
    }

    public static List<Restriction> DefaultRestrictions()
    {
        static Location[] Both(string path, string name) =>
        [
            new Location(RegHive.HKCU, path, name),
            new Location(RegHive.HKLM, path, name)
        ];

        return
        [
            new Restriction(
                "task_manager",
                "Диспетчер задач",
                "Снимает запрет на запуск Диспетчера задач (DisableTaskMgr).",
                Both(PolicySystem, "DisableTaskMgr")),
            new Restriction(
                "registry_editor",
                "Редактор реестра",
                "Снимает запрет на запуск regedit (DisableRegistryTools).",
                Both(PolicySystem, "DisableRegistryTools")),
            new Restriction(
                "command_prompt",
                "Командная строка",
                "Разрешает cmd и bat-файлы (DisableCMD = 1 или 2).",
                Both(PolicyCommandPrompt, "DisableCMD")),
            new Restriction(
                "folder_options",
                "Параметры папок",
                "Возвращает доступ к «Параметрам папок» (NoFolderOptions).",
                Both(PolicyExplorer, "NoFolderOptions")),
            new Restriction(
                "control_panel",
                "Панель управления",
                "Возвращает доступ к Панели управления (NoControlPanel).",
                Both(PolicyExplorer, "NoControlPanel")),
            new Restriction(
                "wallpaper",
                "Смена обоев",
                "Разрешает менять фон рабочего стола (NoChangingWallPaper).",
                Both(PolicyActiveDesktop, "NoChangingWallPaper"))
        ];
    }

    public List<string> Unlock(string restrictionId)
    {
        Restriction restriction = Get(restrictionId);
        RequireAdmin();
        var warnings = new List<string>();

        for (int index = 0; index < restriction.Locations.Count; index++)
        {
            Location location = restriction.Locations[index];
            try
            {
                RegValueInfo current = RegistryAccess.ReadValue(location.Hive, location.Path, location.Name);
                if (!(current.Exists && IsBlockingValue(current.Value)))
                {
                    continue;
                }
                string key = BackupKey(restriction, index);
                Backup.Ensure(key, () => RegistryAccess.SnapshotValue(location.Hive, location.Path, location.Name));
                RegistryAccess.DeleteValue(location.Hive, location.Path, location.Name);
            }
            catch (Exception ex) when (ex is RegistryException or BackupException)
            {
                warnings.Add($"{location.Hive}\\{location.Path}: {ex.Message}");
            }
        }

        AppLog.Info($"Restriction unlocked: {restriction.Id}");
        return warnings;
    }

    public List<string> UnlockAll()
    {
        RequireAdmin();
        var warnings = new List<string>();
        foreach (Restriction restriction in Restrictions)
        {
            try
            {
                warnings.AddRange(Unlock(restriction.Id));
            }
            catch (RestrictionException ex)
            {
                warnings.Add($"{restriction.Title}: {ex.Message}");
            }
        }
        AppLog.Info("All restrictions unlocked");
        return warnings;
    }

    public List<string> Restore(string restrictionId)
    {
        Restriction restriction = Get(restrictionId);
        RequireAdmin();
        var warnings = new List<string>();

        for (int index = 0; index < restriction.Locations.Count; index++)
        {
            Location location = restriction.Locations[index];
            string key = BackupKey(restriction, index);
            JsonNode? snapshot = Backup.Get(key);
            if (snapshot is null)
            {
                continue;
            }
            try
            {
                RegistryAccess.RestoreValue(location.Hive, location.Path, location.Name, snapshot);
                Backup.Remove(key);
            }
            catch (Exception ex) when (ex is RegistryException or BackupException)
            {
                warnings.Add($"{location.Hive}\\{location.Path}: {ex.Message}");
            }
        }

        AppLog.Info($"Restriction restored: {restriction.Id}");
        return warnings;
    }

    public List<string> RestoreAll()
    {
        RequireAdmin();
        var warnings = new List<string>();
        foreach (Restriction restriction in Restrictions)
        {
            try
            {
                warnings.AddRange(Restore(restriction.Id));
            }
            catch (RestrictionException ex)
            {
                warnings.Add($"{restriction.Title}: {ex.Message}");
            }
        }
        AppLog.Info("All restrictions restored");
        return warnings;
    }
}

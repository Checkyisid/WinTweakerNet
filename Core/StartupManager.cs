using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace WinTweakerNet.Core;

public sealed class StartupException : Exception
{
    public StartupException(string message) : base(message) { }
    public StartupException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>One entry in the Windows startup list.</summary>
public sealed record StartupItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Command { get; init; }
    public required string Source { get; init; }
    public required bool Enabled { get; init; }
    public required string Kind { get; init; }
    public RegHive Hive { get; init; } = RegHive.HKCU;
    public string KeyPath { get; init; } = string.Empty;
    public RegistryView View { get; init; } = RegistryView.Registry64;
    public RegHive ApprovedHive { get; init; } = RegHive.HKCU;
    public string ApprovedPath { get; init; } = string.Empty;
    public RegistryView ApprovedView { get; init; } = RegistryView.Registry64;
    public string FilePath { get; init; } = string.Empty;

    public bool IsFolder => Kind == "folder";
    public bool RequiresAdmin => ApprovedHive == RegHive.HKLM;
}

/// <summary>Windows startup items from Run keys and Startup folders.</summary>
public static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRoot = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";
    private const string ApprovedRun = ApprovedRoot + @"\Run";
    private const string ApprovedRun32 = ApprovedRoot + @"\Run32";
    private const string ApprovedStartupFolder = ApprovedRoot + @"\StartupFolder";

    private const string SourceHkcu = "HKCU";
    private const string SourceHklm = "HKLM";
    private const string SourceHklm32 = "HKLM (32)";
    private const string SourceUserFolder = "Папка";
    private const string SourceCommonFolder = "Общая папка";

    public static string UserStartupDir
    {
        get
        {
            string appData = Environment.GetEnvironmentVariable("APPDATA") is { Length: > 0 } value
                ? value
                : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup");
        }
    }

    public static string CommonStartupDir
    {
        get
        {
            string programData = Environment.GetEnvironmentVariable("ProgramData") is { Length: > 0 } value
                ? value
                : @"C:\ProgramData";
            return Path.Combine(programData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup");
        }
    }

    /// <summary>Return true when StartupApproved does not disable the item.</summary>
    public static bool ApprovalEnabled(RegHive hive, string path, string name, RegistryView view = RegistryView.Registry64)
    {
        RegValueInfo value;
        try
        {
            value = RegistryAccess.ReadValue(hive, path, name, view);
        }
        catch (RegistryException ex)
        {
            AppLog.Error($"Cannot read StartupApproved value {name}", ex);
            return true;
        }

        if (!value.Exists)
        {
            return true;
        }
        return StartupApproved.IsEnabledValue(value.Value);
    }

    private static List<StartupItem> RunItems(
        RegHive hive,
        RegistryView view,
        string approvedPath,
        RegistryView approvedView,
        string source,
        string prefix)
    {
        var items = new List<StartupItem>();
        foreach ((string name, object? value, int _) in RegistryAccess.ListValues(hive, RunKey, view))
        {
            items.Add(new StartupItem
            {
                Id = $"{prefix}:{name}",
                Name = name,
                Command = value as string ?? value?.ToString() ?? string.Empty,
                Source = source,
                Enabled = ApprovalEnabled(hive, approvedPath, name, approvedView),
                Kind = "registry",
                Hive = hive,
                KeyPath = RunKey,
                View = view,
                ApprovedHive = hive,
                ApprovedPath = approvedPath,
                ApprovedView = approvedView
            });
        }
        return items;
    }

    private static List<StartupItem> FolderItems(string folder, RegHive approvedHive, string source, string prefix)
    {
        var items = new List<StartupItem>();
        if (!Directory.Exists(folder))
        {
            return items;
        }

        string[] entries;
        try
        {
            entries = Directory.GetFiles(folder);
            Array.Sort(entries, static (left, right) =>
                StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(left), Path.GetFileName(right)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new StartupException($"Не удалось прочитать папку автозагрузки: {ErrorFormatter.Format(ex)}", ex);
        }

        foreach (string entry in entries)
        {
            string fileName = Path.GetFileName(entry);
            if (string.Equals(fileName, "desktop.ini", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            items.Add(new StartupItem
            {
                Id = $"{prefix}:{fileName}",
                Name = fileName,
                Command = entry,
                Source = source,
                Enabled = ApprovalEnabled(approvedHive, ApprovedStartupFolder, fileName, RegistryView.Registry64),
                Kind = "folder",
                FilePath = entry,
                ApprovedHive = approvedHive,
                ApprovedPath = ApprovedStartupFolder,
                ApprovedView = RegistryView.Registry64
            });
        }
        return items;
    }

    /// <summary>Read Run keys and both Startup folders.</summary>
    public static List<StartupItem> ListStartupItems(string? userStartup = null, string? commonStartup = null)
    {
        string userDir = string.IsNullOrEmpty(userStartup) ? UserStartupDir : userStartup;
        string commonDir = string.IsNullOrEmpty(commonStartup) ? CommonStartupDir : commonStartup;

        var items = new List<StartupItem>();
        items.AddRange(RunItems(RegHive.HKCU, RegistryView.Registry64, ApprovedRun, RegistryView.Registry64, SourceHkcu, "run-hkcu"));
        items.AddRange(RunItems(RegHive.HKLM, RegistryView.Registry64, ApprovedRun, RegistryView.Registry64, SourceHklm, "run-hklm"));
        items.AddRange(RunItems(RegHive.HKLM, RegistryView.Registry32, ApprovedRun32, RegistryView.Registry64, SourceHklm32, "run-hklm32"));
        items.AddRange(FolderItems(userDir, RegHive.HKCU, SourceUserFolder, "folder-user"));
        items.AddRange(FolderItems(commonDir, RegHive.HKLM, SourceCommonFolder, "folder-common"));

        items.Sort(static (left, right) =>
        {
            int byName = StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
            return byName != 0 ? byName : StringComparer.Ordinal.Compare(left.Source, right.Source);
        });
        return items;
    }

    /// <summary>Filter by name, command or source (case-insensitive).</summary>
    public static List<StartupItem> FilterStartupItems(IEnumerable<StartupItem> items, string? query)
    {
        string needle = (query ?? string.Empty).Trim().ToLowerInvariant();
        if (needle.Length == 0)
        {
            return items.ToList();
        }
        return items.Where(item =>
            item.Name.ToLowerInvariant().Contains(needle, StringComparison.Ordinal) ||
            item.Command.ToLowerInvariant().Contains(needle, StringComparison.Ordinal) ||
            item.Source.ToLowerInvariant().Contains(needle, StringComparison.Ordinal)).ToList();
    }

    private static void EnsureExists(StartupItem item)
    {
        if (item.IsFolder)
        {
            if (!File.Exists(item.FilePath))
            {
                throw new StartupException("Элемент автозагрузки больше не существует. Обновите список.");
            }
            return;
        }
        RegValueInfo result = RegistryAccess.ReadValue(item.Hive, item.KeyPath, item.Name, item.View);
        if (!result.Exists)
        {
            throw new StartupException("Запись автозагрузки больше не существует. Обновите список.");
        }
    }

    /// <summary>Enable or disable an item through StartupApproved.</summary>
    public static void SetStartupEnabled(StartupItem item, bool enabled)
    {
        EnsureExists(item);
        byte[] state = StartupApproved.Serialize(enabled);
        try
        {
            // RegistryAccess.WriteValue creates the StartupApproved subkey with writable: true when missing.
            RegistryAccess.WriteValue(item.ApprovedHive, item.ApprovedPath, item.Name, state, RegistryValueKind.Binary, item.ApprovedView);
        }
        catch (RegistryException ex)
        {
            int code = ErrorFormatter.GetErrorCode(ex);
            string codeText = code != 0 ? $"код Win32 {code}" : ErrorFormatter.Format(ex);
            string hint = item.RequiresAdmin ? " Запустите WinTweaker от имени администратора." : string.Empty;
            throw new StartupException(
                $"Не удалось {(enabled ? "включить" : "отключить")} элемент автозагрузки «{item.Name}»: " +
                $"не удалось записать значение StartupApproved ({codeText}).{hint}",
                ex);
        }
        AppLog.Info($"Startup item {item.Name} ({item.Source}) {(enabled ? "enabled" : "disabled")}");
    }

    private static string BackupKey(StartupItem item) => $"startup:{item.Id}";

    private static JsonObject ApprovalSnapshot(StartupItem item)
        => RegistryAccess.SnapshotValue(item.ApprovedHive, item.ApprovedPath, item.Name, item.ApprovedView);

    private static void DeleteApproval(StartupItem item)
    {
        try
        {
            RegistryAccess.DeleteValue(item.ApprovedHive, item.ApprovedPath, item.Name, item.ApprovedView);
        }
        catch (RegistryException ex)
        {
            AppLog.Error($"Cannot delete StartupApproved value {item.Name}", ex);
        }
    }

    /// <summary>Back up and permanently remove a startup item.</summary>
    public static void DeleteStartupItem(StartupItem item, BackupStore backup)
    {
        string key = BackupKey(item);

        if (item.IsFolder)
        {
            string path = item.FilePath;
            if (!File.Exists(path))
            {
                throw new StartupException("Элемент автозагрузки больше не существует. Обновите список.");
            }

            backup.Ensure(key, () =>
            {
                byte[] data;
                try
                {
                    data = File.ReadAllBytes(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new StartupException($"Не удалось прочитать файл автозагрузки: {ErrorFormatter.Format(ex)}", ex);
                }
                return new JsonObject
                {
                    ["kind"] = "folder",
                    ["path"] = path,
                    ["name"] = item.Name,
                    ["data"] = JsonHelpers.ValueToJson(data),
                    ["approved"] = ApprovalSnapshot(item)
                };
            });

            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new StartupException($"Не удалось удалить файл автозагрузки: {ErrorFormatter.Format(ex)}", ex);
            }
            DeleteApproval(item);
            AppLog.Info($"Deleted startup folder item {path}");
            return;
        }

        backup.Ensure(key, () => new JsonObject
        {
            ["kind"] = "registry",
            ["hive"] = item.Hive.ToString(),
            ["path"] = item.KeyPath,
            ["name"] = item.Name,
            ["view"] = (int)item.View,
            ["value"] = RegistryAccess.SnapshotValue(item.Hive, item.KeyPath, item.Name, item.View),
            ["approved"] = ApprovalSnapshot(item)
        });

        if (!RegistryAccess.DeleteValue(item.Hive, item.KeyPath, item.Name, item.View))
        {
            throw new StartupException("Запись автозагрузки уже была удалена.");
        }
        DeleteApproval(item);
        AppLog.Info($"Deleted startup registry item {item.Name}");
    }

    /// <summary>Best-effort extraction of an existing executable path from a command.</summary>
    public static string? CommandPath(string? command)
    {
        string text = Environment.ExpandEnvironmentVariables((command ?? string.Empty).Trim());
        if (text.Length == 0)
        {
            return null;
        }

        var candidates = new List<string>();
        if (text[0] is '"' or '\'')
        {
            char quote = text[0];
            int end = text.IndexOf(quote, 1);
            if (end != -1)
            {
                candidates.Add(text.Substring(1, end - 1));
            }
        }
        for (int index = text.Length; index > 0; index--)
        {
            string candidate = text.Substring(0, index).TrimEnd();
            if (candidate.Length > 0)
            {
                candidates.Add(candidate);
            }
        }

        foreach (string raw in candidates)
        {
            string candidate = raw.Trim().Trim('"').Trim('\'');
            if (candidate.Length == 0)
            {
                continue;
            }
            try
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // Try the next candidate.
            }
        }
        return null;
    }

    /// <summary>Open Explorer with the startup executable or shortcut selected.</summary>
    public static void OpenStartupLocation(StartupItem item)
    {
        string? target = item.IsFolder ? item.FilePath : CommandPath(item.Command);
        if (string.IsNullOrEmpty(target) || (!File.Exists(target) && !Directory.Exists(target)))
        {
            throw new StartupException("Не удалось определить файл автозагрузки. Возможно, программа была удалена.");
        }
        try
        {
            Processes.OpenInExplorer(target);
        }
        catch (ProcessException ex)
        {
            throw new StartupException(ErrorFormatter.Format(ex), ex);
        }
    }
}

/// <summary>Lists startup items and keeps deleted entries in a backup store.</summary>
public sealed class StartupManager
{
    public BackupStore Backup { get; }

    public StartupManager(BackupStore? backup = null)
    {
        Backup = backup ?? new BackupStore();
    }

    public List<StartupItem> Items(string? userStartup = null, string? commonStartup = null)
        => Startup.ListStartupItems(userStartup, commonStartup);

    public void SetEnabled(StartupItem item, bool enabled) => Startup.SetStartupEnabled(item, enabled);

    public void Delete(StartupItem item) => Startup.DeleteStartupItem(item, Backup);
}

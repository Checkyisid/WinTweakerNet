using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace WinTweakerNet.Core;

public enum RegHive
{
    HKCU,
    HKLM
}

public sealed record RegValueInfo(bool Exists, object? Value, int? ValueType);

public class RegistryException : Exception
{
    public RegistryException(string message) : base(message) { }
    public RegistryException(string message, Exception inner) : base(message, inner) { }
}

public sealed class RegistryAccessException : RegistryException
{
    public RegistryAccessException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Explicit, safe wrapper around the Windows registry (64-bit view by default).</summary>
public static class RegistryAccess
{
    private const uint ShcneAssocChanged = 0x08000000;

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    public static RegValueInfo ReadValue(RegHive hive, string path, string name = "", RegistryView? view = null)
    {
        string location = FormatLocation(hive, path, name);
        try
        {
            using RegistryKey baseKey = OpenBaseKey(hive, view);
            using RegistryKey? key = baseKey.OpenSubKey(path, writable: false);
            if (key is null)
            {
                return new RegValueInfo(false, null, null);
            }

            bool found = false;
            foreach (string valueName in key.GetValueNames())
            {
                if (string.Equals(valueName, name, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                return new RegValueInfo(false, null, null);
            }

            object? value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            int kind = (int)key.GetValueKind(name);
            return new RegValueInfo(true, value, kind);
        }
        catch (SecurityException ex)
        {
            throw AccessError("прочитать реестр", hive, path, name, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw AccessError("прочитать реестр", hive, path, name, ex);
        }
        catch (IOException ex)
        {
            throw new RegistryException($"Ошибка чтения реестра: {location}: {ErrorFormatter.Format(ex)}", ex);
        }
    }

    public static bool ValueExists(RegHive hive, string path, string name = "", RegistryView? view = null)
        => ReadValue(hive, path, name, view).Exists;

    public static List<(string Name, object? Value, int ValueType)> ListValues(RegHive hive, string path, RegistryView? view = null)
    {
        try
        {
            using RegistryKey baseKey = OpenBaseKey(hive, view);
            using RegistryKey? key = baseKey.OpenSubKey(path, writable: false);
            var result = new List<(string, object?, int)>();
            if (key is null)
            {
                return result;
            }
            foreach (string name in key.GetValueNames())
            {
                object? value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                int kind = (int)key.GetValueKind(name);
                result.Add((name, value, kind));
            }
            return result;
        }
        catch (SecurityException ex)
        {
            throw AccessError("прочитать значения реестра", hive, path, string.Empty, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw AccessError("прочитать значения реестра", hive, path, string.Empty, ex);
        }
        catch (IOException ex)
        {
            throw new RegistryException($"Ошибка чтения значений: {hive}\\{path}: {ErrorFormatter.Format(ex)}", ex);
        }
    }

    public static void WriteValue(RegHive hive, string path, string name, object? value, RegistryValueKind kind, RegistryView? view = null)
    {
        string location = FormatLocation(hive, path, name);
        try
        {
            using RegistryKey baseKey = OpenBaseKey(hive, view);
            using RegistryKey key = baseKey.CreateSubKey(path, writable: true);
            key.SetValue(name, value ?? string.Empty, kind);
        }
        catch (SecurityException ex)
        {
            throw AccessError("записать в реестр", hive, path, name, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw AccessError("записать в реестр", hive, path, name, ex);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
        {
            throw new RegistryException($"Ошибка записи реестра: {location}: {ErrorFormatter.Format(ex)}", ex);
        }
    }

    /// <summary>Delete a registry value. Returns false when it did not exist.</summary>
    public static bool DeleteValue(RegHive hive, string path, string name = "", RegistryView? view = null)
    {
        try
        {
            using RegistryKey baseKey = OpenBaseKey(hive, view);
            using RegistryKey? key = baseKey.OpenSubKey(path, writable: true);
            if (key is null)
            {
                return false;
            }
            if (!key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }
            key.DeleteValue(name, throwOnMissingValue: false);
            return true;
        }
        catch (SecurityException ex)
        {
            throw AccessError("удалить значение реестра", hive, path, name, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw AccessError("удалить значение реестра", hive, path, name, ex);
        }
        catch (IOException ex)
        {
            throw new RegistryException($"Ошибка удаления значения: {hive}\\{path}\\{name}: {ErrorFormatter.Format(ex)}", ex);
        }
    }

    public static bool KeyExists(RegHive hive, string path, RegistryView? view = null)
    {
        try
        {
            using RegistryKey baseKey = OpenBaseKey(hive, view);
            using RegistryKey? key = baseKey.OpenSubKey(path, writable: false);
            return key is not null;
        }
        catch (SecurityException ex)
        {
            throw AccessError("открыть ключ реестра", hive, path, string.Empty, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw AccessError("открыть ключ реестра", hive, path, string.Empty, ex);
        }
        catch (IOException ex)
        {
            throw new RegistryException($"Ошибка открытия ключа: {hive}\\{path}: {ErrorFormatter.Format(ex)}", ex);
        }
    }

    /// <summary>Return a JSON-friendly snapshot of one registry value.</summary>
    public static JsonObject SnapshotValue(RegHive hive, string path, string name = "", RegistryView? view = null)
    {
        RegValueInfo result = ReadValue(hive, path, name, view);
        return new JsonObject
        {
            ["exists"] = result.Exists,
            ["value_type"] = result.ValueType,
            ["value"] = JsonHelpers.ValueToJson(result.Value)
        };
    }

    /// <summary>Restore a value produced by <see cref="SnapshotValue"/>.</summary>
    public static void RestoreValue(RegHive hive, string path, string name, JsonNode? snapshot, RegistryView? view = null)
    {
        if (snapshot is not JsonObject obj)
        {
            throw new RegistryException("Повреждённая резервная копия значения реестра.");
        }

        if (JsonHelpers.GetBool(obj, "exists"))
        {
            int? valueType = JsonHelpers.ToInt(obj["value_type"]);
            if (valueType is null)
            {
                throw new RegistryException("В резервной копии отсутствует тип значения.");
            }
            var kind = (RegistryValueKind)valueType.Value;
            object? value = JsonHelpers.CoerceForRegistry(JsonHelpers.JsonToValue(obj["value"]), kind);
            WriteValue(hive, path, name, value, kind, view);
        }
        else
        {
            DeleteValue(hive, path, name, view);
        }
    }

    /// <summary>Recursively snapshot a key, its values and its subkeys.</summary>
    public static JsonObject SnapshotKey(RegHive hive, string path)
    {
        try
        {
            using RegistryKey baseKey = OpenBaseKey(hive, null);
            using RegistryKey? key = baseKey.OpenSubKey(path, writable: false);
            if (key is null)
            {
                return new JsonObject
                {
                    ["exists"] = false,
                    ["values"] = new JsonArray(),
                    ["subkeys"] = new JsonObject()
                };
            }
            return SnapshotKeyCore(key);
        }
        catch (SecurityException ex)
        {
            throw AccessError("прочитать ключ реестра", hive, path, string.Empty, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw AccessError("прочитать ключ реестра", hive, path, string.Empty, ex);
        }
        catch (IOException ex)
        {
            throw new RegistryException($"Ошибка чтения ключа реестра: {hive}\\{path}: {ErrorFormatter.Format(ex)}", ex);
        }
    }

    private static JsonObject SnapshotKeyCore(RegistryKey key)
    {
        var values = new JsonArray();
        foreach (string name in key.GetValueNames())
        {
            object? value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            int kind = (int)key.GetValueKind(name);
            values.Add(new JsonObject
            {
                ["name"] = name,
                ["value"] = JsonHelpers.ValueToJson(value),
                ["value_type"] = kind
            });
        }

        var subkeys = new JsonObject();
        foreach (string subName in key.GetSubKeyNames())
        {
            using RegistryKey? sub = key.OpenSubKey(subName, writable: false);
            if (sub is not null)
            {
                subkeys[subName] = SnapshotKeyCore(sub);
            }
        }

        return new JsonObject
        {
            ["exists"] = true,
            ["values"] = values,
            ["subkeys"] = subkeys
        };
    }

    /// <summary>Delete a key and all of its subkeys. Returns false when absent.</summary>
    public static bool DeleteTree(RegHive hive, string path, RegistryView? view = null)
    {
        string location = $"{hive}\\{path}";
        try
        {
            using RegistryKey baseKey = OpenBaseKey(hive, view);
            using (RegistryKey? key = baseKey.OpenSubKey(path, writable: true))
            {
                if (key is null)
                {
                    return false;
                }
                foreach (string subName in key.GetSubKeyNames())
                {
                    DeleteSubTree(key, subName);
                }
            }
            baseKey.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
            return true;
        }
        catch (SecurityException ex)
        {
            throw AccessError("удалить ключ реестра", hive, path, string.Empty, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw AccessError("удалить ключ реестра", hive, path, string.Empty, ex);
        }
        catch (IOException ex)
        {
            throw new RegistryException($"Ошибка удаления ключа: {location}: {ErrorFormatter.Format(ex)}", ex);
        }
    }

    private static void DeleteSubTree(RegistryKey parent, string name)
    {
        using (RegistryKey? child = parent.OpenSubKey(name, writable: true))
        {
            if (child is not null)
            {
                foreach (string grandChild in child.GetSubKeyNames())
                {
                    DeleteSubTree(child, grandChild);
                }
            }
        }
        parent.DeleteSubKeyTree(name, throwOnMissingSubKey: false);
    }

    /// <summary>Restore a key snapshot produced by <see cref="SnapshotKey"/>.</summary>
    public static void RestoreKey(RegHive hive, string path, JsonNode? snapshot, RegistryView? view = null)
    {
        if (snapshot is not JsonObject obj)
        {
            throw new RegistryException("Повреждённая резервная копия ключа реестра.");
        }

        if (!JsonHelpers.GetBool(obj, "exists"))
        {
            DeleteTree(hive, path, view);
            return;
        }

        try
        {
            using RegistryKey baseKey = OpenBaseKey(hive, view);
            using RegistryKey key = baseKey.CreateSubKey(path, writable: true);
            RestoreInto(key, obj);
        }
        catch (RegistryException)
        {
            throw;
        }
        catch (SecurityException ex)
        {
            throw AccessError("восстановить ключ реестра", hive, path, string.Empty, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw AccessError("восстановить ключ реестра", hive, path, string.Empty, ex);
        }
        catch (IOException ex)
        {
            throw new RegistryException($"Ошибка восстановления ключа: {hive}\\{path}: {ErrorFormatter.Format(ex)}", ex);
        }
    }

    private static void RestoreInto(RegistryKey key, JsonObject snapshot)
    {
        var values = snapshot["values"] as JsonArray;
        var subkeys = snapshot["subkeys"] as JsonObject;

        var wantedValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (values is not null)
        {
            foreach (JsonNode? entry in values)
            {
                if (entry is JsonObject entryObject)
                {
                    string? name = JsonHelpers.ToStr(entryObject["name"]);
                    if (name is not null)
                    {
                        wantedValues.Add(name);
                    }
                }
            }
        }

        var wantedSubkeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (subkeys is not null)
        {
            foreach (KeyValuePair<string, JsonNode?> pair in subkeys)
            {
                wantedSubkeys.Add(pair.Key);
            }
        }

        foreach (string existingName in key.GetValueNames())
        {
            if (!wantedValues.Contains(existingName))
            {
                key.DeleteValue(existingName, throwOnMissingValue: false);
            }
        }
        foreach (string existingSubkey in key.GetSubKeyNames())
        {
            if (!wantedSubkeys.Contains(existingSubkey))
            {
                key.DeleteSubKeyTree(existingSubkey, throwOnMissingSubKey: false);
            }
        }

        if (values is not null)
        {
            foreach (JsonNode? entry in values)
            {
                if (entry is not JsonObject entryObject)
                {
                    continue;
                }
                string name = JsonHelpers.ToStr(entryObject["name"]) ?? string.Empty;
                int? valueType = JsonHelpers.ToInt(entryObject["value_type"]);
                if (valueType is null)
                {
                    throw new RegistryException("В резервной копии ключа отсутствует тип значения.");
                }
                var kind = (RegistryValueKind)valueType.Value;
                object? value = JsonHelpers.CoerceForRegistry(JsonHelpers.JsonToValue(entryObject["value"]), kind);
                key.SetValue(name, value ?? string.Empty, kind);
            }
        }

        if (subkeys is not null)
        {
            foreach (KeyValuePair<string, JsonNode?> pair in subkeys)
            {
                if (pair.Value is not JsonObject childSnapshot)
                {
                    continue;
                }
                if (!JsonHelpers.GetBool(childSnapshot, "exists"))
                {
                    key.DeleteSubKeyTree(pair.Key, throwOnMissingSubKey: false);
                    continue;
                }
                using RegistryKey child = key.CreateSubKey(pair.Key, writable: true);
                RestoreInto(child, childSnapshot);
            }
        }
    }

    /// <summary>Ask Explorer to refresh shell settings such as hidden files.</summary>
    public static void NotifyShellChange()
    {
        try
        {
            SHChangeNotify(ShcneAssocChanged, 0, IntPtr.Zero, IntPtr.Zero);
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to notify Explorer about shell changes", ex);
        }
    }

    private static RegistryKey OpenBaseKey(RegHive hive, RegistryView? view)
    {
        RegistryHive registryHive = hive == RegHive.HKCU ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
        return RegistryKey.OpenBaseKey(registryHive, view ?? RegistryView.Registry64);
    }

    private static string FormatLocation(RegHive hive, string path, string name)
    {
        string location = $"{hive}\\{path}";
        return string.IsNullOrEmpty(name) ? location : $"{location} [{name}]";
    }

    private static RegistryAccessException AccessError(string action, RegHive hive, string path, string name, Exception inner)
    {
        int code = ErrorFormatter.GetErrorCode(inner);
        string suffix = code != 0 ? $" (код Win32 {code})" : string.Empty;
        return new($"Не удалось {action}: {FormatLocation(hive, path, name)}. Запустите WinTweaker от имени администратора.{suffix}", inner);
    }
}

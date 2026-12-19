using System.Text.Json.Nodes;

namespace WinTweakerNet.Core;

/// <summary>Conversions between registry values and JSON-friendly backup nodes.</summary>
public static class JsonHelpers
{
    public static JsonNode? ValueToJson(object? value)
    {
        switch (value)
        {
            case null:
                return null;
            case byte[] bytes:
                // Same shape as the original Python backup format.
                return new JsonObject { ["__bytes__"] = Convert.ToBase64String(bytes) };
            case string text:
                return JsonValue.Create(text);
            case int number:
                return JsonValue.Create(number);
            case long number:
                return JsonValue.Create(number);
            case string[] array:
            {
                var result = new JsonArray();
                foreach (string item in array)
                {
                    result.Add(JsonValue.Create(item));
                }
                return result;
            }
            default:
                return JsonValue.Create(value.ToString());
        }
    }

    public static object? JsonToValue(JsonNode? node)
    {
        switch (node)
        {
            case null:
                return null;
            case JsonObject obj:
                if (obj.Count == 1 && obj.TryGetPropertyValue("__bytes__", out JsonNode? encoded) && encoded is not null)
                {
                    string? base64 = ToStr(encoded);
                    if (base64 is not null)
                    {
                        try
                        {
                            return Convert.FromBase64String(base64);
                        }
                        catch (FormatException)
                        {
                            return Array.Empty<byte>();
                        }
                    }
                }
                return null;
            case JsonArray array:
            {
                var items = new List<string>();
                foreach (JsonNode? item in array)
                {
                    if (JsonToValue(item) is { } value)
                    {
                        items.Add(value.ToString() ?? string.Empty);
                    }
                }
                return items.ToArray();
            }
            case JsonValue value:
                if (value.TryGetValue<string>(out string? s))
                {
                    return s;
                }
                if (value.TryGetValue<bool>(out bool b))
                {
                    return b;
                }
                if (value.TryGetValue<int>(out int i))
                {
                    return i;
                }
                if (value.TryGetValue<long>(out long l))
                {
                    return l;
                }
                if (value.TryGetValue<double>(out double d))
                {
                    return d;
                }
                return value.ToJsonString().Trim('"');
            default:
                return null;
        }
    }

    public static bool? ToBool(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }
        if (node is JsonValue value)
        {
            if (value.TryGetValue<bool>(out bool b))
            {
                return b;
            }
            if (value.TryGetValue<int>(out int i))
            {
                return i != 0;
            }
            if (value.TryGetValue<string>(out string? s) && bool.TryParse(s, out bool parsed))
            {
                return parsed;
            }
        }
        return null;
    }

    public static int? ToInt(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }
        if (node is JsonValue value)
        {
            if (value.TryGetValue<int>(out int i))
            {
                return i;
            }
            if (value.TryGetValue<long>(out long l))
            {
                return unchecked((int)l);
            }
            if (value.TryGetValue<double>(out double d))
            {
                return (int)d;
            }
            if (value.TryGetValue<string>(out string? s) && int.TryParse(s, out int parsed))
            {
                return parsed;
            }
        }
        return null;
    }

    public static string? ToStr(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }
        if (node is JsonValue value)
        {
            if (value.TryGetValue<string>(out string? s))
            {
                return s;
            }
            if (value.TryGetValue<int>(out int i))
            {
                return i.ToString();
            }
            if (value.TryGetValue<long>(out long l))
            {
                return l.ToString();
            }
            if (value.TryGetValue<bool>(out bool b))
            {
                return b ? "true" : "false";
            }
        }
        return node.ToJsonString();
    }

    public static bool GetBool(JsonNode? obj, string property, bool fallback = false)
    {
        if (obj is JsonObject json && json.TryGetPropertyValue(property, out JsonNode? node))
        {
            return ToBool(node) ?? fallback;
        }
        return fallback;
    }

    /// <summary>Convert a JSON value to the CLR type expected by a registry value kind.</summary>
    public static object? CoerceForRegistry(object? value, Microsoft.Win32.RegistryValueKind kind)
    {
        switch (kind)
        {
            case Microsoft.Win32.RegistryValueKind.String:
            case Microsoft.Win32.RegistryValueKind.ExpandString:
                return value as string ?? value?.ToString() ?? string.Empty;
            case Microsoft.Win32.RegistryValueKind.DWord:
                return value switch
                {
                    int i => i,
                    long l => unchecked((int)l),
                    string s when int.TryParse(s, out int parsed) => parsed,
                    _ => 0
                };
            case Microsoft.Win32.RegistryValueKind.QWord:
                return value switch
                {
                    long l => l,
                    int i => (long)i,
                    string s when long.TryParse(s, out long parsed) => parsed,
                    _ => 0L
                };
            case Microsoft.Win32.RegistryValueKind.Binary:
                return value as byte[] ?? Array.Empty<byte>();
            case Microsoft.Win32.RegistryValueKind.MultiString:
                return value as string[] ?? Array.Empty<string>();
            default:
                return value;
        }
    }
}

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WinTweakerNet.Core;

public sealed class BackupException : Exception
{
    public BackupException(string message) : base(message) { }
    public BackupException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Stores the first-seen original state of every change in a JSON file.</summary>
public sealed class BackupStore
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly object _sync = new();
    private Dictionary<string, JsonNode?> _entries = new();

    public string FilePath { get; }

    public BackupStore(string? path = null)
    {
        FilePath = path ?? AppPaths.BackupFile;
        Load();
    }

    public void Load()
    {
        lock (_sync)
        {
            _entries = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            try
            {
                if (!File.Exists(FilePath))
                {
                    return;
                }

                string raw = File.ReadAllText(FilePath);
                JsonNode? root = JsonNode.Parse(raw);
                JsonNode? entriesNode;
                if (root is JsonObject rootObject && rootObject.TryGetPropertyValue("entries", out JsonNode? wrapped))
                {
                    entriesNode = wrapped;
                }
                else
                {
                    entriesNode = root;
                }

                if (entriesNode is not JsonObject entriesObject)
                {
                    throw new BackupException("entries must be a JSON object");
                }

                var loaded = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, JsonNode?> pair in entriesObject)
                {
                    loaded[pair.Key] = pair.Value?.DeepClone();
                }
                _entries = loaded;
            }
            catch (Exception ex)
            {
                AppLog.Error($"Backup file is corrupted: {FilePath}", ex);
                QuarantineCorruptedFile();
            }
        }
    }

    private void QuarantineCorruptedFile()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return;
            }
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string directory = Path.GetDirectoryName(FilePath) ?? ".";
            string name = Path.GetFileNameWithoutExtension(FilePath);
            string extension = Path.GetExtension(FilePath);
            string corrupted = Path.Combine(directory, $"{name}.corrupt-{stamp}{extension}");
            File.Move(FilePath, corrupted, overwrite: true);
            AppLog.Warning($"Corrupted backup moved to {corrupted}");
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to quarantine corrupted backup", ex);
        }
    }

    private void Save()
    {
        AppPaths.EnsureDataDirs();
        string? directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var entriesObject = new JsonObject();
        foreach (KeyValuePair<string, JsonNode?> pair in _entries)
        {
            entriesObject[pair.Key] = pair.Value?.DeepClone();
        }
        var payload = new JsonObject
        {
            ["version"] = 1,
            ["entries"] = entriesObject
        };

        string temporary = FilePath + ".tmp";
        try
        {
            File.WriteAllText(temporary, payload.ToJsonString(WriteOptions));
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            try
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
            catch
            {
                // Best effort cleanup.
            }
            throw new BackupException($"Не удалось сохранить резервную копию: {ex.Message}", ex);
        }
    }

    public bool Has(string key)
    {
        lock (_sync)
        {
            return _entries.ContainsKey(key);
        }
    }

    public JsonNode? Get(string key)
    {
        lock (_sync)
        {
            return _entries.TryGetValue(key, out JsonNode? payload) ? payload?.DeepClone() : null;
        }
    }

    /// <summary>Store factory() only when no snapshot exists yet.</summary>
    public JsonNode? Ensure(string key, Func<JsonNode?> factory)
    {
        lock (_sync)
        {
            if (_entries.TryGetValue(key, out JsonNode? existing))
            {
                return existing?.DeepClone();
            }

            JsonNode? payload = factory();
            _entries[key] = payload;
            try
            {
                Save();
            }
            catch
            {
                _entries.Remove(key);
                throw;
            }
            return payload?.DeepClone();
        }
    }

    public void Remove(string key)
    {
        lock (_sync)
        {
            if (!_entries.TryGetValue(key, out JsonNode? previous))
            {
                return;
            }
            _entries.Remove(key);
            try
            {
                Save();
            }
            catch
            {
                _entries[key] = previous;
                throw;
            }
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            Dictionary<string, JsonNode?> previous = _entries;
            _entries = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            try
            {
                Save();
            }
            catch
            {
                _entries = previous;
                throw;
            }
        }
    }

    public IReadOnlyList<string> Keys()
    {
        lock (_sync)
        {
            return _entries.Keys.ToList();
        }
    }
}

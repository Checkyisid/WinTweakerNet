using System.Text.Json.Nodes;
using WinTweakerNet.Core;

namespace WinTweakerNet.Tests;

[TestClass]
public sealed class BackupStoreTests
{
    private string _directory = string.Empty;
    private string _file = string.Empty;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "WinTweakerNet.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _file = Path.Combine(_directory, "backup.json");
    }

    [TestCleanup]
    public void Cleanup()
    {
        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch
        {
            // Best effort cleanup of test directory.
        }
    }

    [TestMethod]
    public void Ensure_WritesJsonAndReloads()
    {
        var store = new BackupStore(_file);
        var snapshot = new JsonObject
        {
            ["kind"] = "registry",
            ["value"] = 42
        };

        store.Ensure("registry:test", () => snapshot);

        Assert.IsTrue(File.Exists(_file));
        string raw = File.ReadAllText(_file);
        StringAssert.Contains(raw, "\"version\": 1");
        StringAssert.Contains(raw, "\"entries\"");

        var reloaded = new BackupStore(_file);
        Assert.IsTrue(reloaded.Has("registry:test"));
        var loaded = (JsonObject)reloaded.Get("registry:test")!;
        Assert.AreEqual("registry", (string?)loaded["kind"]);
        Assert.AreEqual(42, (int)loaded["value"]!);
    }

    [TestMethod]
    public void Ensure_KeepsFirstSnapshotAndDoesNotCallFactoryAgain()
    {
        var store = new BackupStore(_file);
        int calls = 0;

        store.Ensure("key", () =>
        {
            calls++;
            return JsonValue.Create("first");
        });
        store.Ensure("key", () =>
        {
            calls++;
            return JsonValue.Create("second");
        });

        Assert.AreEqual(1, calls);
        Assert.AreEqual("first", (string?)store.Get("key"));
    }

    [TestMethod]
    public void RemoveAndClear_UpdateFile()
    {
        var store = new BackupStore(_file);
        store.Ensure("a", () => JsonValue.Create(1));
        store.Ensure("b", () => JsonValue.Create(2));

        store.Remove("a");
        Assert.IsFalse(store.Has("a"));
        Assert.IsTrue(store.Has("b"));
        Assert.IsFalse(new BackupStore(_file).Has("a"));

        store.Clear();
        Assert.IsEmpty(store.Keys());
        Assert.IsEmpty(new BackupStore(_file).Keys());
    }

    [TestMethod]
    public void CorruptedFile_IsQuarantinedAndStoreStartsEmpty()
    {
        File.WriteAllText(_file, "{ not valid json");

        var store = new BackupStore(_file);

        Assert.IsEmpty(store.Keys());
        Assert.IsFalse(File.Exists(_file));
        Assert.HasCount(1, Directory.GetFiles(_directory, "backup.corrupt-*.json"));
    }

    [TestMethod]
    public void JsonHelpers_ByteArrayRoundTrip()
    {
        byte[] original = [0x02, 0x00, 0x01, 0xAB];
        JsonNode? json = JsonHelpers.ValueToJson(original);

        Assert.IsInstanceOfType<JsonObject>(json);
        object? restored = JsonHelpers.JsonToValue(json);

        CollectionAssert.AreEqual(original, (byte[])restored!);
    }
}

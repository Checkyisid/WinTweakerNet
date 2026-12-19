using System.Text.Json.Nodes;
using Microsoft.Win32;
using WinTweakerNet.Core;

namespace WinTweakerNet.Tests;

[TestClass]
public sealed class TweaksTests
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

    private TweakManager NewManager() => new(new BackupStore(_file));

    [TestMethod]
    public void DefaultTweaks_HaveUniqueIdsAndGroups()
    {
        TweakManager manager = NewManager();
        string[] ids = manager.Tweaks.Select(tweak => tweak.Id).ToArray();

        CollectionAssert.AllItemsAreUnique(ids);
        CollectionAssert.Contains(ids, "telemetry");
        CollectionAssert.Contains(ids, "classic_menu");
        CollectionAssert.Contains(ids, "hidden_files");
        CollectionAssert.Contains(ids, "file_extensions");
        CollectionAssert.Contains(ids, "sticky_keys");

        Dictionary<string, List<Tweak>> grouped = manager.Grouped();
        CollectionAssert.AreEqual(TweakGroups.Order, grouped.Keys.ToArray());
        Assert.IsTrue(grouped[TweakGroups.Privacy].Any(tweak => tweak.Id == "telemetry"));
        Assert.IsTrue(grouped[TweakGroups.Explorer].Any(tweak => tweak.Id == "file_extensions"));
        Assert.IsTrue(grouped[TweakGroups.Accessibility].Any(tweak => tweak.Id == "sticky_keys"));
    }

    [TestMethod]
    public void Get_UnknownId_ThrowsTweakException()
    {
        TweakManager manager = NewManager();

        Assert.ThrowsExactly<TweakException>(() => manager.Get("missing"));
    }

    [TestMethod]
    public void RegistryTweaks_MapExpectedRegistryValues()
    {
        TweakManager manager = NewManager();

        var extensions = (RegistryValueTweak)manager.Get("file_extensions");
        Assert.AreEqual(RegHive.HKCU, extensions.Hive);
        Assert.AreEqual("HideFileExt", extensions.Name);
        Assert.AreEqual(0, extensions.OnValue);
        Assert.AreEqual(1, extensions.OffValue);
        Assert.AreEqual(RegistryValueKind.DWord, extensions.ValueType);
        Assert.AreEqual(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", extensions.Path);

        var hidden = (RegistryValueTweak)manager.Get("hidden_files");
        Assert.AreEqual("Hidden", hidden.Name);
        Assert.AreEqual(1, hidden.OnValue);
        Assert.AreEqual(2, hidden.OffValue);
        Assert.IsTrue(hidden.NotifyShell);

        var sticky = (RegistryValueTweak)manager.Get("sticky_keys");
        Assert.AreEqual("Flags", sticky.Name);
        Assert.AreEqual("506", sticky.OnValue);
        Assert.AreEqual("510", sticky.OffValue);
        Assert.AreEqual(RegistryValueKind.String, sticky.ValueType);
        Assert.AreEqual(@"Control Panel\Accessibility\StickyKeys", sticky.Path);
    }

    [TestMethod]
    public void RegistryValueTweak_OriginalState_ReadsBackupSnapshot()
    {
        var store = new BackupStore(_file);
        var manager = new TweakManager(store);
        var tweak = (RegistryValueTweak)manager.Get("file_extensions");

        store.Ensure(tweak.BackupKey, () => new JsonObject
        {
            ["exists"] = true,
            ["value_type"] = (int)RegistryValueKind.DWord,
            ["value"] = 0
        });
        Assert.IsTrue(tweak.OriginalState(store));

        var missingStore = new BackupStore(Path.Combine(_directory, "missing.json"));
        missingStore.Ensure(tweak.BackupKey, () => new JsonObject
        {
            ["exists"] = false,
            ["value_type"] = null,
            ["value"] = null
        });
        Assert.IsFalse(tweak.OriginalState(missingStore));

        var oddStore = new BackupStore(Path.Combine(_directory, "odd.json"));
        oddStore.Ensure(tweak.BackupKey, () => new JsonObject
        {
            ["exists"] = true,
            ["value_type"] = (int)RegistryValueKind.DWord,
            ["value"] = 99
        });
        Assert.IsNull(tweak.OriginalState(oddStore));
    }

    [TestMethod]
    public void ValuesEqual_ComparesNumbersAndStrings()
    {
        Assert.IsTrue(Tweak.ValuesEqual(1, 1));
        Assert.IsTrue(Tweak.ValuesEqual((long)0, 0));
        Assert.IsTrue(Tweak.ValuesEqual("506", "506"));
        Assert.IsTrue(Tweak.ValuesEqual("1", 1));
        Assert.IsFalse(Tweak.ValuesEqual(2, 1));
        Assert.IsFalse(Tweak.ValuesEqual(null, 0));
    }

    [TestMethod]
    public void TelemetryTweak_HasExpectedBackupKeys()
    {
        Tweak tweak = NewManager().Get("telemetry");

        CollectionAssert.AreEquivalent(
            new[] { TelemetryTweak.AllowKey, TelemetryTweak.AdKey, TelemetryTweak.ServiceKey },
            tweak.BackupKeys().ToArray());
        Assert.IsTrue(tweak.RequiresAdmin);
    }
}

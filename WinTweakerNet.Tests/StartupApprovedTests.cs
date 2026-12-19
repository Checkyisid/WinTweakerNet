using System.Buffers.Binary;
using WinTweakerNet.Core;

namespace WinTweakerNet.Tests;

[TestClass]
public sealed class StartupApprovedTests
{
    [TestMethod]
    public void IsEnabled_HandlesNullEmptyAndFlags()
    {
        Assert.IsTrue(StartupApproved.IsEnabled(null));
        Assert.IsTrue(StartupApproved.IsEnabled(Array.Empty<byte>()));
        Assert.IsTrue(StartupApproved.IsEnabled([0x02, 0, 0, 0]));
        Assert.IsTrue(StartupApproved.IsEnabled([0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.IsFalse(StartupApproved.IsEnabled([0x03, 0, 0, 0]));
        Assert.IsFalse(StartupApproved.IsEnabled([0x07, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
    }

    [TestMethod]
    public void IsEnabledValue_HandlesLegacyIntegerValues()
    {
        Assert.IsTrue(StartupApproved.IsEnabledValue(2));
        Assert.IsFalse(StartupApproved.IsEnabledValue(3));
        Assert.IsTrue(StartupApproved.IsEnabledValue(6L));
        Assert.IsFalse(StartupApproved.IsEnabledValue(7L));
        Assert.IsTrue(StartupApproved.IsEnabledValue(null));
        Assert.IsFalse(StartupApproved.IsEnabledValue(new byte[] { 0x03 }));
    }

    [TestMethod]
    public void Serialize_ProducesTwelveBytesWithFlag()
    {
        byte[] enabled = StartupApproved.Serialize(true);
        byte[] disabled = StartupApproved.Serialize(false);

        Assert.HasCount(12, enabled);
        Assert.HasCount(12, disabled);
        Assert.AreEqual(StartupApproved.EnabledFlag, enabled[0]);
        Assert.AreEqual(StartupApproved.DisabledFlag, disabled[0]);
        Assert.AreEqual(0, enabled[1]);
        Assert.AreEqual(0, enabled[2]);
        Assert.AreEqual(0, enabled[3]);
        CollectionAssert.AreEqual(new byte[8], enabled[4..]);
        CollectionAssert.AreEqual(new byte[8], disabled[4..]);
        Assert.IsTrue(StartupApproved.IsEnabled(enabled));
        Assert.IsFalse(StartupApproved.IsEnabled(disabled));
    }

    [TestMethod]
    public void Serialize_WithTimestamp_WritesFileTimeLittleEndian()
    {
        var timestamp = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        byte[] data = StartupApproved.Serialize(false, timestamp);

        Assert.HasCount(12, data);
        Assert.AreEqual(StartupApproved.DisabledFlag, data[0]);
        long expected = timestamp.ToFileTimeUtc();
        Assert.AreEqual(expected, BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(4, 8)));
    }
}

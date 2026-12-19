using System.Buffers.Binary;

namespace WinTweakerNet.Core;

/// <summary>Parsing and serialization of the 12-byte StartupApproved registry value.</summary>
public static class StartupApproved
{
    public const int ValueLength = 12;
    public const byte EnabledFlag = 0x02;
    public const byte DisabledFlag = 0x03;

    /// <summary>Even first byte means enabled, odd means disabled.</summary>
    public static bool IsEnabled(byte[]? data)
    {
        return data is null || data.Length == 0 || (data[0] & 1) == 0;
    }

    public static bool IsEnabledValue(object? value)
    {
        return value switch
        {
            byte[] bytes => IsEnabled(bytes),
            int number => (number & 1) == 0,
            long number => (number & 1) == 0,
            _ => true
        };
    }

    /// <summary>Build a 12-byte StartupApproved value (state DWORD + FILETIME).</summary>
    public static byte[] Serialize(bool enabled, DateTime? timestampUtc = null)
    {
        byte[] data = new byte[ValueLength];
        data[0] = enabled ? EnabledFlag : DisabledFlag;
        if (timestampUtc.HasValue)
        {
            long fileTime = timestampUtc.Value.ToFileTimeUtc();
            BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(4, 8), fileTime);
        }
        return data;
    }
}

using System.Text;

namespace WinTweakerNet.Core;

public sealed class HostsException : Exception
{
    public HostsException(string message) : base(message) { }
    public HostsException(string message, Exception inner) : base(message, inner) { }
}

public sealed record HostsReport(
    string Path,
    bool Exists,
    int ActiveCount,
    int NonstandardCount,
    IReadOnlyList<string> NonstandardLines,
    string Error = "");

/// <summary>Inspect, back up and reset the Windows hosts file.</summary>
public static class HostsFile
{
    private static readonly HashSet<string> StandardEntries = new(StringComparer.Ordinal)
    {
        "127.0.0.1 localhost",
        "::1 localhost"
    };

    public const string HostsTemplate =
        "# Copyright (c) 1993-2009 Microsoft Corp.\n" +
        "#\n" +
        "# This is a sample HOSTS file used by Microsoft TCP/IP for Windows.\n" +
        "#\n" +
        "# This file contains the mappings of IP addresses to host names. Each\n" +
        "# entry should be kept on an individual line. The IP address should\n" +
        "# be placed in the first column followed by the corresponding host name.\n" +
        "# The IP address and the host name should be separated by at least one\n" +
        "# space.\n" +
        "#\n" +
        "# Additionally, comments (such as these) may be inserted on individual\n" +
        "# lines or following the machine name denoted by a '#' symbol.\n" +
        "#\n" +
        "# For example:\n" +
        "#\n" +
        "#      102.54.94.97     rhino.acme.com          # source server\n" +
        "#       38.25.63.10     x.acme.com              # x client host\n" +
        "\n" +
        "# localhost name resolution is handled within DNS itself.\n" +
        "#   127.0.0.1       localhost\n" +
        "#   ::1             localhost\n";

    // CP1251 mapping for 0x80..0xBF (Cyrillic and punctuation); 0xC0..0xFF map to U+0410..U+044F.
    private const string Cp1251High =
        "ЂЃ‚ѓ„…†‡€‰Љ‹ЊЌЋЏђ‘’“”•–—\u0098™љ›њќћџ\u00A0ЎўЈ¤Ґ¦§Ё©Є«¬\u00AD®Ї°±Ііґµ¶·ё№є»јЅѕї";

    /// <summary>Return (active line count, nonstandard active lines).</summary>
    public static (int ActiveCount, List<string> NonstandardLines) ParseHosts(string text)
    {
        int active = 0;
        var nonstandard = new List<string>();
        foreach (string raw in SplitLines(text))
        {
            int commentIndex = raw.IndexOf('#');
            string content = (commentIndex >= 0 ? raw.Substring(0, commentIndex) : raw).Trim();
            if (content.Length == 0)
            {
                continue;
            }
            active++;
            string normalized = string.Join(" ", content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
            if (!StandardEntries.Contains(normalized))
            {
                nonstandard.Add(content);
            }
        }
        return (active, nonstandard);
    }

    public static HostsReport InspectHosts(string? path = null)
    {
        string target = path ?? AppPaths.HostsFile;
        if (!File.Exists(target))
        {
            return new HostsReport(target, false, 0, 0, []);
        }
        string text;
        try
        {
            text = Decode(File.ReadAllBytes(target));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warning($"Cannot read hosts file: {ex.Message}");
            return new HostsReport(target, true, 0, 0, [], ex.Message);
        }

        (int active, List<string> nonstandard) = ParseHosts(text);
        return new HostsReport(target, true, active, nonstandard.Count, nonstandard);
    }

    /// <summary>Copy the current hosts file into the WinTweaker data directory.</summary>
    public static string BackupHosts(string? path = null, string? backupDir = null)
    {
        string source = path ?? AppPaths.HostsFile;
        string targetDir = backupDir ?? AppPaths.HostsBackupDir;
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string target;
        try
        {
            Directory.CreateDirectory(targetDir);
            target = Path.Combine(targetDir, $"hosts-{stamp}.bak");
            int counter = 2;
            while (File.Exists(target))
            {
                target = Path.Combine(targetDir, $"hosts-{stamp}-{counter}.bak");
                counter++;
            }
            File.Copy(source, target, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HostsException($"Не удалось сохранить копию hosts: {ex.Message}", ex);
        }
        AppLog.Info($"Hosts file backed up to {target}");
        return target;
    }

    /// <summary>Back up the current file and replace it with the standard template.</summary>
    public static string? ResetHosts(string? path = null, string? backupDir = null)
    {
        string target = path ?? AppPaths.HostsFile;
        string? backup = null;
        if (File.Exists(target))
        {
            backup = BackupHosts(target, backupDir);
        }

        try
        {
            string? directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            string template = HostsTemplate.Replace("\n", "\r\n");
            File.WriteAllText(target, template, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HostsException($"Не удалось записать hosts: {ex.Message}", ex);
        }

        AppLog.Info("Hosts file reset to the standard template");
        return backup;
    }

    private static IEnumerable<string> SplitLines(string text)
    {
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is '\r' or '\n')
            {
                yield return text.Substring(start, i - start);
                if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
                start = i + 1;
            }
        }
        if (start < text.Length)
        {
            yield return text.Substring(start);
        }
    }

    private static string Decode(byte[] data)
    {
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(data, 3, data.Length - 3);
        }

        try
        {
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return strictUtf8.GetString(data);
        }
        catch (DecoderFallbackException)
        {
            return DecodeCp1251(data);
        }
    }

    private static string DecodeCp1251(byte[] data)
    {
        var builder = new StringBuilder(data.Length);
        foreach (byte b in data)
        {
            if (b < 0x80)
            {
                builder.Append((char)b);
            }
            else if (b < 0xC0)
            {
                builder.Append(Cp1251High[b - 0x80]);
            }
            else
            {
                builder.Append((char)(0x0410 + (b - 0xC0)));
            }
        }
        return builder.ToString();
    }
}

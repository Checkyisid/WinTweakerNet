using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace WinTweakerNet.Core;

public sealed record CleanupReport(string Label, long FreedBytes, int Removed, int Skipped, int Errors);

public sealed record CleanupSizes(long UserTemp, long WindowsTemp, long RecycleBin);

/// <summary>Safe cleanup helpers: temporary files, Recycle Bin and DNS cache.</summary>
public static class CleanupManager
{
    private const uint SherbNoConfirmation = 0x00000001;
    private const uint SherbNoProgressUi = 0x00000002;
    private const uint SherbNoSound = 0x00000004;

    [StructLayout(LayoutKind.Sequential)]
    private struct ShQueryRbInfo
    {
        public uint cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? pszRootPath, ref ShQueryRbInfo pSHQueryRBInfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? pszRootPath, uint dwFlags);

    /// <summary>Format bytes as a short human-readable string.</summary>
    public static string FormatSize(long size)
    {
        double value = Math.Max(0, size);
        string[] units = ["Б", "КБ", "МБ", "ГБ", "ТБ"];
        foreach (string unit in units)
        {
            if (value < 1024 || unit == "ТБ")
            {
                if (unit == "Б")
                {
                    return $"{(long)value} {unit}";
                }
                return $"{value.ToString("0.0", CultureInfo.InvariantCulture)} {unit}";
            }
            value /= 1024;
        }
        return $"0 {units[0]}";
    }

    /// <summary>Calculate the size of a directory without following links.</summary>
    public static long DirectorySize(string path)
    {
        long total = 0;
        string[] entries;
        try
        {
            entries = Directory.GetFileSystemEntries(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return 0;
        }

        foreach (string entry in entries)
        {
            try
            {
                FileAttributes attributes = File.GetAttributes(entry);
                bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                bool isLink = (attributes & FileAttributes.ReparsePoint) != 0;
                if (isLink)
                {
                    if (!isDirectory)
                    {
                        total += new FileInfo(entry).Length;
                    }
                }
                else if (isDirectory)
                {
                    total += DirectorySize(entry);
                }
                else
                {
                    total += new FileInfo(entry).Length;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // Skip entries that vanished or cannot be accessed.
            }
        }
        return total;
    }

    /// <summary>Delete the contents of a directory, keeping the directory itself.</summary>
    public static CleanupReport ClearDirectory(string path, string? label = null)
    {
        string reportLabel = label ?? path;
        if (!Directory.Exists(path))
        {
            return new CleanupReport(reportLabel, 0, 0, 0, 0);
        }

        string[] entries;
        try
        {
            entries = Directory.GetFileSystemEntries(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            AppLog.Warning($"Cannot enumerate {path}: {ex.Message}");
            return new CleanupReport(reportLabel, 0, 0, 0, 1);
        }

        long freed = 0;
        int removed = 0;
        int skipped = 0;
        int errors = 0;

        foreach (string entry in entries)
        {
            try
            {
                FileAttributes attributes = File.GetAttributes(entry);
                bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                bool isLink = (attributes & FileAttributes.ReparsePoint) != 0;
                if (isLink)
                {
                    long size = isDirectory ? 0 : new FileInfo(entry).Length;
                    if (isDirectory)
                    {
                        Directory.Delete(entry, recursive: false);
                    }
                    else
                    {
                        File.Delete(entry);
                    }
                    freed += size;
                    removed++;
                }
                else if (isDirectory)
                {
                    long size = DirectorySize(entry);
                    Directory.Delete(entry, recursive: true);
                    freed += size;
                    removed++;
                }
                else
                {
                    long size = new FileInfo(entry).Length;
                    File.Delete(entry);
                    freed += size;
                    removed++;
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                skipped++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                skipped++;
                errors++;
            }
        }

        AppLog.Info($"Cleaned {path}: {freed} bytes, {removed} removed, {skipped} skipped, {errors} errors");
        return new CleanupReport(reportLabel, freed, removed, skipped, errors);
    }

    public static CleanupReport CleanupUserTemp()
    {
        CleanupReport report = ClearDirectory(AppPaths.UserTemp, "Временные файлы пользователя");
        return report;
    }

    public static CleanupReport CleanupWindowsTemp()
    {
        return ClearDirectory(AppPaths.WindowsTemp, "Временные файлы Windows");
    }

    /// <summary>Return (size_bytes, item_count) for the Recycle Bin.</summary>
    public static (long Size, long Count)? RecycleBinInfo()
    {
        var info = new ShQueryRbInfo { cbSize = (uint)Marshal.SizeOf<ShQueryRbInfo>() };
        try
        {
            int result = SHQueryRecycleBinW(null, ref info);
            if (result != 0)
            {
                AppLog.Warning($"SHQueryRecycleBinW returned HRESULT {result}");
                return null;
            }
            return (info.i64Size, info.i64NumItems);
        }
        catch (Exception ex)
        {
            AppLog.Error("SHQueryRecycleBinW failed", ex);
            return null;
        }
    }

    /// <summary>Permanently empty the Recycle Bin.</summary>
    public static CleanupReport EmptyRecycleBin()
    {
        (long Size, long Count)? before = RecycleBinInfo();
        long size = before?.Size ?? 0;
        long count = before?.Count ?? 0;
        uint flags = SherbNoConfirmation | SherbNoProgressUi | SherbNoSound;
        int result = SHEmptyRecycleBinW(IntPtr.Zero, null, flags);
        if (result != 0)
        {
            AppLog.Warning($"SHEmptyRecycleBinW returned HRESULT {result}");
            return new CleanupReport("Корзина", 0, 0, 0, 1);
        }
        (long Size, long Count)? after = RecycleBinInfo();
        long remaining = after?.Size ?? 0;
        long remainingCount = after?.Count ?? 0;
        long freed = Math.Max(0, size - remaining);
        long removed = Math.Max(0, count - remainingCount);
        AppLog.Info($"Recycle Bin emptied: {freed} bytes");
        return new CleanupReport("Корзина", freed, (int)Math.Min(removed, int.MaxValue), 0, 0);
    }

    /// <summary>Flush the Windows DNS resolver cache.</summary>
    public static string FlushDns()
    {
        Process? process;
        try
        {
            process = Process.Start(new ProcessStartInfo("ipconfig", "/flushdns")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            throw new InvalidOperationException($"Не удалось сбросить DNS-кэш: {ex.Message}", ex);
        }

        if (process is null)
        {
            throw new InvalidOperationException("Не удалось сбросить DNS-кэш: процесс ipconfig не запущен.");
        }

        using (process)
        {
            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
            Task<string> stderrTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(20000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Ignore kill failures for a timed out helper process.
                }
                throw new InvalidOperationException("Не удалось сбросить DNS-кэш: ipconfig /flushdns не завершился за 20 с.");
            }
            string stdout = stdoutTask.GetAwaiter().GetResult().Trim();
            string stderr = stderrTask.GetAwaiter().GetResult().Trim();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    stderr.Length > 0 ? stderr : stdout.Length > 0 ? stdout : "Ошибка ipconfig /flushdns");
            }
            AppLog.Info("DNS cache flushed");
            return stdout;
        }
    }

    /// <summary>Return sizes for cleanup targets in bytes.</summary>
    public static CleanupSizes ScanSizes()
    {
        (long Size, long Count)? recycle = RecycleBinInfo();
        return new CleanupSizes(
            DirectorySize(AppPaths.UserTemp),
            DirectorySize(AppPaths.WindowsTemp),
            recycle?.Size ?? 0);
    }
}

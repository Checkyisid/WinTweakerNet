using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WinTweakerNet.Core;

public class ProcessException : Exception
{
    public ProcessException(string message) : base(message) { }
    public ProcessException(string message, Exception inner) : base(message, inner) { }
}

public sealed class ProtectedProcessException : ProcessException
{
    public ProtectedProcessException(string message) : base(message) { }
}

/// <summary>One running process as shown in the task manager.</summary>
public sealed record ProcessInfo(int Pid, string Name, double? MemoryMb, string Path)
{
    public bool IsProtected => Processes.IsProtectedProcess(Pid, Name);
}

/// <summary>Enumerate and control running Windows processes (Toolhelp32 + PSAPI).</summary>
public static class Processes
{
    private const uint Th32CsSnapProcess = 0x00000002;
    private const int ErrorNoMoreFiles = 18;

    private const uint ProcessTerminate = 0x0001;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessQueryLimitedInformation = 0x1000;

    private static readonly IntPtr InvalidHandleValue = new(-1);

    // Shared by the task manager and the file unlocker.
    private static readonly HashSet<int> ProtectedPids = [0, 4];

    private static readonly HashSet<string> ProtectedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "system",
        "system idle process",
        "registry",
        "secure system",
        "memory compression",
        "smss.exe",
        "csrss.exe",
        "wininit.exe",
        "services.exe",
        "lsass.exe",
        "lsaiso.exe",
        "winlogon.exe",
        "dwm.exe",
        "svchost.exe",
        "fontdrvhost.exe",
        "audiodg.exe"
    };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCountersEx
    {
        public uint cb;
        public uint PageFaultCount;
        public UIntPtr PeakWorkingSetSize;
        public UIntPtr WorkingSetSize;
        public UIntPtr QuotaPeakPagedPoolUsage;
        public UIntPtr QuotaPagedPoolUsage;
        public UIntPtr QuotaPeakNonPagedPoolUsage;
        public UIntPtr QuotaNonPagedPoolUsage;
        public UIntPtr PagefileUsage;
        public UIntPtr PeakPagefileUsage;
        public UIntPtr PrivateUsage;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(IntPtr hSnapshot, ref ProcessEntry32W lppe);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(IntPtr hSnapshot, ref ProcessEntry32W lppe);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessMemoryInfo(IntPtr hProcess, out ProcessMemoryCountersEx counters, uint cb);

    public static bool IsProtectedPid(int pid) => ProtectedPids.Contains(pid);

    public static bool IsProtectedProcess(int pid, string? name = "")
    {
        if (ProtectedPids.Contains(pid))
        {
            return true;
        }
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }
        string image = System.IO.Path.GetFileName(name);
        return ProtectedProcessNames.Contains(image);
    }

    public static string GetProcessName(int pid)
    {
        foreach ((int entryPid, string name) in SnapshotProcesses())
        {
            if (entryPid == pid)
            {
                return name;
            }
        }
        return string.Empty;
    }

    public static string GetProcessPath(int pid)
    {
        IntPtr handle = OpenProcess(ProcessQueryLimitedInformation, false, (uint)pid);
        if (handle == IntPtr.Zero)
        {
            return string.Empty;
        }
        try
        {
            var buffer = new StringBuilder(32768);
            uint size = (uint)buffer.Capacity;
            if (QueryFullProcessImageNameW(handle, 0, buffer, ref size))
            {
                return buffer.ToString();
            }
        }
        finally
        {
            CloseHandle(handle);
        }
        return string.Empty;
    }

    public static List<ProcessInfo> ListProcesses()
    {
        var result = new List<ProcessInfo>();
        foreach ((int pid, string name) in SnapshotProcesses())
        {
            result.Add(new ProcessInfo(pid, name, QueryMemoryMb(pid), GetProcessPath(pid)));
        }
        result.Sort(static (left, right) =>
        {
            int byName = StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
            return byName != 0 ? byName : left.Pid.CompareTo(right.Pid);
        });
        return result;
    }

    /// <summary>Filter by a case-insensitive name or PID substring.</summary>
    public static List<ProcessInfo> FilterProcesses(IEnumerable<ProcessInfo> processes, string? query)
    {
        string needle = (query ?? string.Empty).Trim().ToLowerInvariant();
        var items = processes.ToList();
        if (needle.Length == 0)
        {
            return items;
        }
        return items.Where(item =>
            item.Name.ToLowerInvariant().Contains(needle, StringComparison.Ordinal) ||
            item.Pid.ToString().Contains(needle, StringComparison.Ordinal)).ToList();
    }

    /// <summary>Sort processes by memory or name, keeping unknown memory last.</summary>
    public static List<ProcessInfo> SortProcesses(IEnumerable<ProcessInfo> processes, string key = "memory", bool descending = true)
    {
        var items = processes.ToList();
        if (key == "name")
        {
            var ordered = items
                .OrderBy(item => item.Name.ToLowerInvariant(), StringComparer.Ordinal)
                .ThenBy(item => item.Pid);
            return descending ? ordered.Reverse().ToList() : ordered.ToList();
        }
        if (key != "memory")
        {
            throw new ArgumentException($"Unknown process sort key: {key}");
        }

        var withMemory = items.Where(item => item.MemoryMb is not null).ToList();
        var withoutMemory = items
            .Where(item => item.MemoryMb is null)
            .OrderBy(item => item.Name.ToLowerInvariant(), StringComparer.Ordinal)
            .ThenBy(item => item.Pid)
            .ToList();

        var sortedWithMemory = descending
            ? withMemory
                .OrderByDescending(item => item.MemoryMb)
                .ThenByDescending(item => item.Name.ToLowerInvariant(), StringComparer.Ordinal)
                .ThenByDescending(item => item.Pid)
            : withMemory
                .OrderBy(item => item.MemoryMb)
                .ThenBy(item => item.Name.ToLowerInvariant(), StringComparer.Ordinal)
                .ThenBy(item => item.Pid);

        return sortedWithMemory.Concat(withoutMemory).ToList();
    }

    /// <summary>Terminate a process, refusing critical and the current process.</summary>
    public static void TerminateProcess(int pid, string? expectedName = null)
    {
        if (pid == Environment.ProcessId)
        {
            throw new ProcessException("Нельзя завершить собственный процесс WinTweaker.");
        }
        if (ProtectedPids.Contains(pid))
        {
            throw new ProtectedProcessException($"Процесс с PID {pid} защищён системой — завершение запрещено.");
        }

        string name = GetProcessName(pid);
        if (name.Length == 0)
        {
            throw new ProcessException($"Процесс с PID {pid} не найден.");
        }
        if (expectedName is not null && !string.Equals(name, expectedName, StringComparison.OrdinalIgnoreCase))
        {
            throw new ProcessException(
                $"PID {pid} теперь принадлежит другому процессу ({name}). Обновите список и повторите попытку.");
        }
        if (IsProtectedProcess(pid, name))
        {
            throw new ProtectedProcessException(
                $"Процесс «{name}» (PID {pid}) защищён системой — завершение запрещено.");
        }

        IntPtr handle = OpenProcess(ProcessTerminate, false, (uint)pid);
        if (handle == IntPtr.Zero)
        {
            throw new ProcessException(
                $"Не удалось открыть процесс «{name}» (PID {pid}): {ErrorText(Marshal.GetLastWin32Error())}");
        }
        try
        {
            if (!TerminateProcess(handle, 1))
            {
                throw new ProcessException(
                    $"Не удалось завершить процесс «{name}» (PID {pid}): {ErrorText(Marshal.GetLastWin32Error())}");
            }
        }
        finally
        {
            CloseHandle(handle);
        }
        AppLog.Info($"Terminated process {name} (PID {pid})");
    }

    /// <summary>Open Explorer with the given file selected.</summary>
    public static void OpenInExplorer(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ProcessException("Путь к исполняемому файлу недоступен.");
        }
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            throw new ProcessException($"Файл не найден: {path}");
        }
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe")
            {
                Arguments = $"/select,\"{path}\"",
                UseShellExecute = false
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            throw new ProcessException($"Не удалось открыть проводник: {ex.Message}", ex);
        }
        AppLog.Info($"Opened Explorer at {path}");
    }

    /// <summary>Open the folder of a running process in Explorer.</summary>
    public static void OpenProcessLocation(int pid)
    {
        string path = GetProcessPath(pid);
        if (path.Length == 0)
        {
            throw new ProcessException(
                "Путь к исполняемому файлу недоступен (процесс завершён или нет прав на чтение).");
        }
        OpenInExplorer(path);
    }

    private static List<(int Pid, string Name)> SnapshotProcesses()
    {
        IntPtr handle = CreateToolhelp32Snapshot(Th32CsSnapProcess, 0);
        if (handle == IntPtr.Zero || handle == InvalidHandleValue)
        {
            throw new ProcessException($"Не удалось получить список процессов: {ErrorText(Marshal.GetLastWin32Error())}");
        }

        var processes = new List<(int, string)>();
        try
        {
            var entry = new ProcessEntry32W { dwSize = (uint)Marshal.SizeOf<ProcessEntry32W>() };
            if (!Process32FirstW(handle, ref entry))
            {
                int code = Marshal.GetLastWin32Error();
                if (code == ErrorNoMoreFiles)
                {
                    return processes;
                }
                throw new ProcessException($"Не удалось прочитать список процессов: {ErrorText(code)}");
            }
            while (true)
            {
                processes.Add(((int)entry.th32ProcessID, entry.szExeFile ?? string.Empty));
                if (!Process32NextW(handle, ref entry))
                {
                    int code = Marshal.GetLastWin32Error();
                    if (code == ErrorNoMoreFiles)
                    {
                        break;
                    }
                    throw new ProcessException($"Не удалось читать список процессов дальше: {ErrorText(code)}");
                }
            }
        }
        finally
        {
            CloseHandle(handle);
        }
        return processes;
    }

    private static double? QueryMemoryMb(int pid)
    {
        IntPtr handle = OpenProcess(ProcessQueryInformation | ProcessVmRead, false, (uint)pid);
        if (handle == IntPtr.Zero)
        {
            handle = OpenProcess(ProcessQueryLimitedInformation | ProcessVmRead, false, (uint)pid);
        }
        if (handle == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            uint size = (uint)Marshal.SizeOf<ProcessMemoryCountersEx>();
            if (!GetProcessMemoryInfo(handle, out ProcessMemoryCountersEx counters, size))
            {
                return null;
            }
            return counters.WorkingSetSize.ToUInt64() / (1024d * 1024d);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static string ErrorText(int code)
    {
        string detail;
        try
        {
            detail = new Win32Exception(code).Message.Trim();
        }
        catch
        {
            detail = string.Empty;
        }
        return detail.Length > 0 ? $"код {code} ({detail})" : $"код {code}";
    }
}

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace WinTweakerNet.Core;

public class FileUnlockException : Exception
{
    public FileUnlockException(string message) : base(message) { }
    public FileUnlockException(string message, Exception inner) : base(message, inner) { }
}

public sealed class RestartManagerException : FileUnlockException
{
    public RestartManagerException(string message) : base(message) { }
}

public sealed record LockingProcess(int Pid, string Name, string Service = "", bool Restartable = false);

public sealed record UnlockScan(IReadOnlyList<LockingProcess> Processes, int ScannedFiles, bool Truncated = false);

public sealed record KillReport(IReadOnlyList<int> Killed, IReadOnlyList<(int Pid, string Reason)> Failed);

/// <summary>Find and stop processes that lock files, using the Restart Manager API.</summary>
public static class FileUnlocker
{
    public const int MaxScanFiles = 3000;

    private const int CchRmSessionKey = 32;
    private const int CchRmMaxAppName = 255;
    private const int CchRmMaxSvcName = 63;
    private const int ErrorSuccess = 0;
    private const int ErrorMoreData = 234;

    private const uint ProcessTerminate = 0x0001;

    [StructLayout(LayoutKind.Sequential)]
    private struct RmUniqueProcess
    {
        public uint dwProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RmProcessInfo
    {
        public RmUniqueProcess Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CchRmMaxAppName + 1)]
        public string strAppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CchRmMaxSvcName + 1)]
        public string strServiceShortName;
        public int ApplicationType;
        public uint AppStatus;
        public uint TSSessionId;
        [MarshalAs(UnmanagedType.Bool)]
        public bool bRestartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, StringBuilder strSessionKey);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(
        uint pSessionHandle,
        uint nFiles,
        string[]? rgsFilenames,
        uint nApplications,
        IntPtr rgApplications,
        uint nServices,
        IntPtr rgsServiceNames);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmGetList(
        uint dwSessionHandle,
        out uint pnProcInfoNeeded,
        ref uint pnProcInfo,
        [In, Out] RmProcessInfo[]? rgAffectedApps,
        out uint lpdwRebootReasons);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint pSessionHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    /// <summary>Return processes that hold handles for a file or files inside a folder.</summary>
    public static UnlockScan FindLockingProcesses(string path)
    {
        string target;
        try
        {
            target = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            throw new FileUnlockException($"Не удалось открыть путь: {ex.Message}", ex);
        }

        bool isFile = File.Exists(target);
        bool isDirectory = !isFile && Directory.Exists(target);
        if (!isFile && !isDirectory)
        {
            throw new FileUnlockException("Выбранный путь больше не существует.");
        }

        (List<string> files, bool truncated) = CollectFiles(target, isFile);
        if (files.Count == 0)
        {
            return new UnlockScan([], 0, truncated);
        }

        uint session = StartSession();
        RmProcessInfo[] infos;
        try
        {
            RegisterFiles(session, files);
            infos = GetProcessInfos(session);
        }
        finally
        {
            RmEndSession(session);
        }

        var processes = new Dictionary<int, LockingProcess>();
        int ownPid = Environment.ProcessId;
        foreach (RmProcessInfo info in infos)
        {
            int pid = (int)info.Process.dwProcessId;
            if (Processes.IsProtectedPid(pid) || pid == ownPid)
            {
                continue;
            }
            string service = (info.strServiceShortName ?? string.Empty).Trim();
            string appName = (info.strAppName ?? string.Empty).Trim();
            string name = appName.Length > 0 ? appName : service.Length > 0 ? service : ImageName(pid);
            if (name.Length == 0)
            {
                name = $"PID {pid}";
            }
            if (processes.TryGetValue(pid, out LockingProcess? existing) && existing.Name != $"PID {pid}")
            {
                continue;
            }
            processes[pid] = new LockingProcess(pid, name, service, info.bRestartable);
        }

        List<LockingProcess> ordered = processes.Values
            .OrderBy(item => item.Name.ToLowerInvariant(), StringComparer.Ordinal)
            .ThenBy(item => item.Pid)
            .ToList();
        AppLog.Info($"Restart Manager scanned {files.Count} files for {target}; processes: [{string.Join(", ", ordered.Select(item => item.Pid))}]");
        return new UnlockScan(ordered, files.Count, truncated);
    }

    /// <summary>Terminate processes, refusing to kill critical or the current process.</summary>
    public static KillReport TerminateProcesses(IEnumerable<int> pids)
    {
        var killed = new List<int>();
        var failed = new List<(int Pid, string Reason)>();
        int ownPid = Environment.ProcessId;

        foreach (int pid in pids.Distinct())
        {
            if (Processes.IsProtectedPid(pid) || pid == ownPid)
            {
                failed.Add((pid, "защищённый процесс"));
                continue;
            }

            string name = ImageName(pid).ToLowerInvariant();
            if (name.Length == 0)
            {
                try
                {
                    name = Processes.GetProcessName(pid).ToLowerInvariant();
                }
                catch (ProcessException ex)
                {
                    AppLog.Error($"Cannot resolve process name for PID {pid}", ex);
                }
            }
            if (name.Length == 0)
            {
                failed.Add((pid, "не удалось определить имя процесса"));
                continue;
            }
            if (Processes.IsProtectedProcess(pid, name))
            {
                failed.Add((pid, $"защищённый системный процесс {name}"));
                continue;
            }

            IntPtr handle = OpenProcess(ProcessTerminate, false, (uint)pid);
            if (handle == IntPtr.Zero)
            {
                failed.Add((pid, $"нет доступа: {ErrorText(Marshal.GetLastWin32Error())}"));
                continue;
            }
            try
            {
                if (TerminateProcess(handle, 1))
                {
                    killed.Add(pid);
                }
                else
                {
                    failed.Add((pid, $"ошибка завершения: {ErrorText(Marshal.GetLastWin32Error())}"));
                }
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        AppLog.Info($"Terminated processes: [{string.Join(", ", killed)}]; failed: [{string.Join(", ", failed.Select(item => $"{item.Pid}: {item.Reason}"))}]");
        return new KillReport(killed, failed);
    }

    public static bool IsProtectedPath(string path)
    {
        string target = NormalizePath(Path.GetFullPath(path));
        string? root = NormalizePath(Path.GetPathRoot(target) ?? string.Empty);
        if (target.Length == 0 || string.Equals(target, root, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (string protectedRoot in ProtectedPaths())
        {
            if (string.Equals(target, protectedRoot, StringComparison.OrdinalIgnoreCase) ||
                protectedRoot.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Permanently delete a file or folder after safety checks.</summary>
    public static void DeletePath(string path)
    {
        string target = Path.GetFullPath(path);
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(target);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new FileUnlockException("Выбранный путь больше не существует.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            throw new FileUnlockException($"Не удалось удалить файл или папку: {ex.Message}", ex);
        }

        if (IsProtectedPath(target))
        {
            throw new FileUnlockException("Удаление этого расположения запрещено: системная или корневая папка.");
        }

        try
        {
            bool isDirectory = (attributes & FileAttributes.Directory) != 0;
            bool isLink = (attributes & FileAttributes.ReparsePoint) != 0;
            if (isLink)
            {
                if (isDirectory)
                {
                    Directory.Delete(target, recursive: false);
                }
                else
                {
                    File.Delete(target);
                }
            }
            else if (isDirectory)
            {
                Directory.Delete(target, recursive: true);
            }
            else
            {
                File.Delete(target);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            throw new FileUnlockException($"Не удалось удалить файл или папку: {ex.Message}", ex);
        }

        AppLog.Info($"Deleted path: {target}");
    }

    private static (List<string> Files, bool Truncated) CollectFiles(string target, bool isFile)
    {
        if (isFile)
        {
            return ([target], false);
        }

        var files = new List<string>();
        var pending = new Stack<string>();
        pending.Push(target);
        while (pending.Count > 0)
        {
            string directory = pending.Pop();
            IEnumerable<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(directory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                continue;
            }

            try
            {
                foreach (string entry in entries)
                {
                    FileAttributes attributes;
                    try
                    {
                        attributes = File.GetAttributes(entry);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        continue;
                    }

                    bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                    bool isLink = (attributes & FileAttributes.ReparsePoint) != 0;
                    if (isDirectory)
                    {
                        if (!isLink)
                        {
                            pending.Push(entry);
                        }
                        continue;
                    }

                    if (files.Count >= MaxScanFiles)
                    {
                        return (files, true);
                    }
                    files.Add(entry);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // Directory enumeration was interrupted; keep what was collected.
            }
        }
        return (files, false);
    }

    private static uint StartSession()
    {
        var key = new StringBuilder(CchRmSessionKey + 1);
        int result = RmStartSession(out uint session, 0, key);
        if (result != ErrorSuccess)
        {
            throw new RestartManagerException($"Не удалось запустить Restart Manager: {ErrorText(result)}");
        }
        return session;
    }

    private static void RegisterFiles(uint session, List<string> files)
    {
        int result = RmRegisterResources(session, (uint)files.Count, files.ToArray(), 0, IntPtr.Zero, 0, IntPtr.Zero);
        if (result != ErrorSuccess)
        {
            throw new RestartManagerException($"Не удалось передать файлы Restart Manager: {ErrorText(result)}");
        }
    }

    private static RmProcessInfo[] GetProcessInfos(uint session)
    {
        uint count0 = 0;
        int result = RmGetList(session, out uint needed, ref count0, null, out uint reasons);
        if (result == ErrorSuccess)
        {
            return [];
        }
        if (result != ErrorMoreData)
        {
            throw new RestartManagerException($"Не удалось получить список процессов: {ErrorText(result)}");
        }

        uint capacity = Math.Max(1u, needed);
        while (true)
        {
            var buffer = new RmProcessInfo[capacity];
            uint count = capacity;
            result = RmGetList(session, out needed, ref count, buffer, out reasons);
            if (result == ErrorSuccess)
            {
                var infos = new RmProcessInfo[count];
                Array.Copy(buffer, infos, (int)count);
                return infos;
            }
            if (result != ErrorMoreData)
            {
                throw new RestartManagerException($"Не удалось прочитать список процессов: {ErrorText(result)}");
            }
            capacity = Math.Max(needed, capacity * 2);
        }
    }

    private static string ImageName(int pid)
    {
        string path = Processes.GetProcessPath(pid);
        return path.Length > 0 ? Path.GetFileName(path) : string.Empty;
    }

    private static string NormalizePath(string path)
        => path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static List<string> ProtectedPaths()
    {
        var roots = new List<string>();
        foreach (string variable in new[] { "SystemRoot", "ProgramFiles", "ProgramFiles(x86)", "ProgramData", "USERPROFILE" })
        {
            string? value = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrEmpty(value))
            {
                roots.Add(value);
            }
        }
        roots.Add(Path.Combine(AppPaths.SystemRoot, "System32"));
        roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        var normalized = new List<string>();
        foreach (string root in roots)
        {
            try
            {
                normalized.Add(NormalizePath(Path.GetFullPath(root)));
            }
            catch
            {
                normalized.Add(NormalizePath(root));
            }
        }
        return normalized;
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

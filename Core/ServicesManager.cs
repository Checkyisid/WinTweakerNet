using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace WinTweakerNet.Core;

public enum ServiceState
{
    Unknown,
    Stopped,
    StartPending,
    StopPending,
    Running,
    ContinuePending,
    PausePending,
    Paused
}

public enum ServiceStartMode
{
    Boot,
    System,
    Automatic,
    DelayedAutomatic,
    Manual,
    Disabled
}

/// <summary>One Win32 service as shown in the service manager.</summary>
public sealed record ServiceInfo(
    string ServiceName,
    string DisplayName,
    ServiceState State,
    ServiceStartMode StartMode,
    string ImagePath,
    bool IsProtected)
{
    public bool IsActive => State is ServiceState.Running or ServiceState.StartPending or
        ServiceState.StopPending or ServiceState.ContinuePending or ServiceState.PausePending or ServiceState.Paused;

    public string StatusText => State switch
    {
        ServiceState.Running => "Работает",
        ServiceState.StartPending => "Запускается",
        ServiceState.StopPending => "Останавливается",
        ServiceState.ContinuePending => "Возобновляется",
        ServiceState.PausePending => "Приостанавливается",
        ServiceState.Paused => "Приостановлена",
        ServiceState.Stopped => "Остановлена",
        _ => "Неизвестно"
    };

    public string StartModeText => StartMode switch
    {
        ServiceStartMode.Automatic => "Автоматически",
        ServiceStartMode.DelayedAutomatic => "Авто (отложенный запуск)",
        ServiceStartMode.Manual => "Вручную",
        ServiceStartMode.Disabled => "Отключена",
        ServiceStartMode.Boot => "Загрузочный",
        _ => "Системный"
    };

    public string? ExecutablePath => ServicesManager.ExecutablePath(ImagePath);
}

/// <summary>Lists and controls Win32 services without the ServiceProcess package.</summary>
public sealed class ServicesManager
{
    private const string ServicesKeyPath = @"SYSTEM\CurrentControlSet\Services";

    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryStatus = 0x0004;

    private const int ScStatusProcessInfo = 0;
    private const uint ServiceStopped = 1;
    private const uint ServiceStartPending = 2;
    private const uint ServiceStopPending = 3;
    private const uint ServiceRunning = 4;
    private const uint ServiceContinuePending = 5;
    private const uint ServicePausePending = 6;
    private const uint ServicePaused = 7;

    // Names of services Windows itself relies on. Stopping or disabling them is blocked.
    private static readonly HashSet<string> ProtectedServiceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "SamSs", "WinDefend", "BFE", "EventLog",
        "Schedule", "PlugPlay", "Power", "ProfSvc", "UserManager", "gpsvc", "CryptSvc",
        "Dnscache", "Dhcp", "LanmanServer", "LanmanWorkstation", "MpsSvc", "netprofm", "NlaSvc",
        "nsi", "SENS", "SystemEventsBroker", "BrokerInfrastructure", "CoreMessagingRegistrar",
        "StateRepository", "TokenBroker", "Wcmsvc", "Winmgmt", "WlanSvc", "Audiosrv",
        "AudioEndpointBuilder", "Themes", "FontCache"
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatusProcess
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
        public uint dwProcessId;
        public uint dwServiceFlags;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint desiredAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenServiceW(IntPtr scManager, string serviceName, uint desiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryServiceStatusEx(
        IntPtr service,
        int infoLevel,
        out ServiceStatusProcess status,
        uint bufferSize,
        out uint bytesNeeded);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseServiceHandle(IntPtr handle);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int SHLoadIndirectString(string source, StringBuilder buffer, int bufferSize, IntPtr reserved);

    public BackupStore Backup { get; }

    public ServicesManager(BackupStore? backup = null)
    {
        Backup = backup ?? new BackupStore();
    }

    public List<ServiceInfo> List()
    {
        var result = new List<ServiceInfo>();
        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using RegistryKey? servicesKey = baseKey.OpenSubKey(ServicesKeyPath, writable: false);
            if (servicesKey is null)
            {
                throw new ServiceException("Не удалось открыть ветку реестра служб Windows.");
            }

            IntPtr manager = OpenSCManagerW(null, null, ScManagerConnect);
            try
            {
                foreach (string name in servicesKey.GetSubKeyNames())
                {
                    using RegistryKey? key = servicesKey.OpenSubKey(name, writable: false);
                    if (key is null || !IsWin32ServiceType(GetInt(key, "Type")))
                    {
                        continue;
                    }

                    int start = GetInt(key, "Start");
                    int delayed = GetInt(key, "DelayedAutostart");
                    string displayName = ResolveDisplayName(GetString(key, "DisplayName"), name);
                    string imagePath = ExpandImagePath(GetString(key, "ImagePath"));
                    ServiceState state = manager == IntPtr.Zero
                        ? ServiceState.Unknown
                        : QueryState(manager, name);

                    result.Add(new ServiceInfo(
                        name,
                        displayName,
                        state,
                        ToStartMode(start, delayed),
                        imagePath,
                        IsProtectedService(name)));
                }
            }
            finally
            {
                if (manager != IntPtr.Zero)
                {
                    CloseServiceHandle(manager);
                }
            }
        }
        catch (ServiceException)
        {
            throw;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
        {
            throw new ServiceException($"Не удалось прочитать список служб: {ErrorFormatter.Format(ex)}", ex);
        }

        result.Sort(static (left, right) =>
        {
            int byDisplay = StringComparer.OrdinalIgnoreCase.Compare(left.DisplayName, right.DisplayName);
            return byDisplay != 0
                ? byDisplay
                : StringComparer.OrdinalIgnoreCase.Compare(left.ServiceName, right.ServiceName);
        });
        return result;
    }

    /// <summary>Filter by system/display name and by the segmented control index.</summary>
    public static List<ServiceInfo> FilterServices(IEnumerable<ServiceInfo> services, string? query, int filterIndex)
    {
        var items = services.ToList();
        items = filterIndex switch
        {
            1 => items.Where(item => item.IsActive).ToList(),
            2 => items.Where(item => !item.IsProtected).ToList(),
            3 => items.Where(item => item.StartMode == ServiceStartMode.Disabled).ToList(),
            _ => items
        };

        string needle = (query ?? string.Empty).Trim().ToLowerInvariant();
        if (needle.Length == 0)
        {
            return items;
        }
        return items.Where(item =>
            item.ServiceName.ToLowerInvariant().Contains(needle, StringComparison.Ordinal) ||
            item.DisplayName.ToLowerInvariant().Contains(needle, StringComparison.Ordinal)).ToList();
    }

    public static bool IsProtectedService(string serviceName)
        => ProtectedServiceNames.Contains(serviceName);

    public void Start(ServiceInfo service) => ServiceControl.StartService(service.ServiceName);

    public void Stop(ServiceInfo service)
    {
        EnsureNotProtected(service, "остановка");
        ServiceControl.StopService(service.ServiceName);
    }

    public void Restart(ServiceInfo service)
    {
        EnsureNotProtected(service, "перезапуск");
        ServiceControl.StopService(service.ServiceName);
        ServiceControl.StartService(service.ServiceName);
    }

    public void SetStartType(ServiceInfo service, ServiceStartMode mode)
    {
        EnsureNotProtected(service, "изменение типа запуска");
        int startType = mode switch
        {
            ServiceStartMode.Automatic => ServiceControl.ServiceAutoStart,
            ServiceStartMode.Manual => ServiceControl.ServiceDemandStart,
            ServiceStartMode.Disabled => ServiceControl.ServiceDisabled,
            _ => throw new ServiceException("Неподдерживаемый тип запуска службы.")
        };

        string keyPath = $@"{ServicesKeyPath}\{service.ServiceName}";
        Backup.Ensure($"service:{service.ServiceName}", () => new JsonObject
        {
            ["kind"] = "service",
            ["name"] = service.ServiceName,
            ["display_name"] = service.DisplayName,
            ["start"] = RegistryAccess.SnapshotValue(RegHive.HKLM, keyPath, "Start"),
            ["delayed_autostart"] = RegistryAccess.SnapshotValue(RegHive.HKLM, keyPath, "DelayedAutostart")
        });

        ServiceControl.SetStartType(service.ServiceName, startType);

        // Choosing plain "Automatic" must not keep the old delayed-start flag.
        if (mode == ServiceStartMode.Automatic)
        {
            try
            {
                RegistryAccess.WriteValue(RegHive.HKLM, keyPath, "DelayedAutostart", 0, RegistryValueKind.DWord);
            }
            catch (RegistryException ex)
            {
                AppLog.Warning($"Cannot reset DelayedAutostart for {service.ServiceName}: {ex.Message}");
            }
        }
    }

    public static void OpenLocation(ServiceInfo service)
    {
        string? executable = ExecutablePath(service.ImagePath);
        string? folder = executable is null ? null : Path.GetDirectoryName(executable);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            throw new ServiceException("Не удалось определить папку службы: путь к исполняемому файлу недоступен.");
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe")
            {
                Arguments = $"\"{folder}\"",
                UseShellExecute = false
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            throw new ServiceException($"Не удалось открыть проводник: {ErrorFormatter.Format(ex)}", ex);
        }
        AppLog.Info($"Opened service folder {folder}");
    }

    /// <summary>Best-effort executable path from a service ImagePath.</summary>
    public static string? ExecutablePath(string? imagePath)
    {
        string text = ExpandImagePath(imagePath);
        if (text.Length == 0)
        {
            return null;
        }

        var candidates = new List<string>();
        if (text[0] == '"')
        {
            int end = text.IndexOf('"', 1);
            if (end > 1)
            {
                candidates.Add(text.Substring(1, end - 1));
            }
        }
        int exeIndex = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIndex > 0)
        {
            candidates.Add(text[..(exeIndex + 4)].Trim().Trim('"'));
        }
        int spaceIndex = text.IndexOf(' ');
        if (spaceIndex > 0)
        {
            candidates.Add(text[..spaceIndex].Trim('"'));
        }
        candidates.Add(text.Trim('"'));

        string? first = null;
        foreach (string candidate in candidates)
        {
            string trimmed = candidate.Trim().Trim('"');
            if (trimmed.Length == 0)
            {
                continue;
            }
            first ??= trimmed;
            try
            {
                if (File.Exists(trimmed))
                {
                    return trimmed;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Try the next candidate.
            }
        }
        return first;
    }

    public static string ExpandImagePath(string? imagePath)
    {
        string text = (imagePath ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return string.Empty;
        }

        try
        {
            text = Environment.ExpandEnvironmentVariables(text);
        }
        catch (ArgumentException)
        {
            // Keep the raw value when it contains a malformed variable.
        }

        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (windows.Length > 0)
        {
            if (text.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase))
            {
                text = Path.Combine(windows, text.Substring(@"\SystemRoot\".Length));
            }
            else if (text.StartsWith(@"System32\", StringComparison.OrdinalIgnoreCase) ||
                     text.StartsWith(@"SysWOW64\", StringComparison.OrdinalIgnoreCase))
            {
                text = Path.Combine(windows, text);
            }
        }
        return text;
    }

    private static void EnsureNotProtected(ServiceInfo service, string action)
    {
        if (service.IsProtected)
        {
            throw new ServiceException(
                $"Системная служба «{service.DisplayName}» ({service.ServiceName}) защищена — {action} запрещено.");
        }
    }

    private static bool IsWin32ServiceType(int type)
    {
        // Accept SERVICE_WIN32_OWN_PROCESS (0x10) and SERVICE_WIN32_SHARE_PROCESS (0x20),
        // ignoring the interactive flag (0x100). Kernel drivers and per-user services are skipped.
        int baseType = type & 0xFF;
        return baseType is 0x10 or 0x20;
    }

    private static ServiceStartMode ToStartMode(int start, int delayedAutostart) => start switch
    {
        0 => ServiceStartMode.Boot,
        1 => ServiceStartMode.System,
        2 => delayedAutostart != 0 ? ServiceStartMode.DelayedAutomatic : ServiceStartMode.Automatic,
        3 => ServiceStartMode.Manual,
        4 => ServiceStartMode.Disabled,
        _ => ServiceStartMode.Manual
    };

    private static ServiceState QueryState(IntPtr manager, string name)
    {
        IntPtr service = OpenServiceW(manager, name, ServiceQueryStatus);
        if (service == IntPtr.Zero)
        {
            return ServiceState.Unknown;
        }
        try
        {
            uint size = (uint)Marshal.SizeOf<ServiceStatusProcess>();
            if (!QueryServiceStatusEx(service, ScStatusProcessInfo, out ServiceStatusProcess status, size, out _))
            {
                return ServiceState.Unknown;
            }
            return status.dwCurrentState switch
            {
                ServiceStopped => ServiceState.Stopped,
                ServiceStartPending => ServiceState.StartPending,
                ServiceStopPending => ServiceState.StopPending,
                ServiceRunning => ServiceState.Running,
                ServiceContinuePending => ServiceState.ContinuePending,
                ServicePausePending => ServiceState.PausePending,
                ServicePaused => ServiceState.Paused,
                _ => ServiceState.Unknown
            };
        }
        finally
        {
            CloseServiceHandle(service);
        }
    }

    private static string ResolveDisplayName(string raw, string fallback)
    {
        string text = raw.Trim();
        if (text.Length == 0)
        {
            return fallback;
        }
        if (!text.StartsWith('@'))
        {
            return text;
        }

        try
        {
            var buffer = new StringBuilder(1024);
            if (SHLoadIndirectString(text, buffer, buffer.Capacity, IntPtr.Zero) == 0)
            {
                string resolved = buffer.ToString().Trim();
                if (resolved.Length > 0)
                {
                    return resolved;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warning($"Cannot resolve service display name {text}: {ex.Message}");
        }
        return fallback;
    }

    private static int GetInt(RegistryKey key, string name)
    {
        object? value = key.GetValue(name);
        return value switch
        {
            int number => number,
            long number => unchecked((int)number),
            string text when int.TryParse(text, out int parsed) => parsed,
            _ => 0
        };
    }

    private static string GetString(RegistryKey key, string name)
        => key.GetValue(name) as string ?? string.Empty;
}

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinTweakerNet.Core;

public sealed class ServiceException : Exception
{
    public int? Code { get; }

    public ServiceException(string message, int? code = null) : base(message)
    {
        Code = code;
    }

    public ServiceException(string message, Exception inner) : base(message, inner)
    {
    }
}

/// <summary>Minimal Windows service control through the Service Control Manager.</summary>
public static class ServiceControl
{
    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryStatus = 0x0004;
    private const uint ServiceStart = 0x0010;
    private const uint ServiceStop = 0x0020;
    private const uint ServiceChangeConfig = 0x0002;

    private const uint ServiceNoChange = 0xFFFFFFFF;
    private const uint ServiceControlStop = 0x00000001;

    private const uint ServiceStopped = 1;
    private const uint ServiceStartPending = 2;
    private const uint ServiceStopPending = 3;
    private const uint ServiceRunning = 4;
    private const uint ServiceContinuePending = 5;

    public const int ServiceBootStart = 0;
    public const int ServiceSystemStart = 1;
    public const int ServiceAutoStart = 2;
    public const int ServiceDemandStart = 3;
    public const int ServiceDisabled = 4;

    private const double DefaultTimeoutSeconds = 18.0;
    private const double MaxWaitHintTimeoutSeconds = 20.0;
    private const int PollIntervalMs = 200;

    private const int ErrorAccessDenied = 5;
    private const int ErrorDependentServicesRunning = 1051;
    private const int ErrorServiceAlreadyRunning = 1056;
    private const int ErrorServiceDisabled = 1058;
    private const int ErrorServiceDoesNotExist = 1060;
    private const int ErrorServiceNotActive = 1062;

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint desiredAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenServiceW(IntPtr scManager, string serviceName, uint desiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseServiceHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryServiceStatus(IntPtr service, out ServiceStatus status);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ControlService(IntPtr service, uint control, out ServiceStatus status);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool StartServiceW(IntPtr service, uint numServiceArgs, IntPtr serviceArgVectors);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChangeServiceConfigW(
        IntPtr service,
        uint serviceType,
        uint startType,
        uint errorControl,
        string? binaryPathName,
        string? loadOrderGroup,
        IntPtr tagId,
        string? dependencies,
        string? serviceStartName,
        string? password,
        string? displayName);

    public static int? ReadStartType(string name)
    {
        try
        {
            RegValueInfo result = RegistryAccess.ReadValue(RegHive.HKLM, $@"SYSTEM\CurrentControlSet\Services\{name}", "Start");
            if (result.Exists && result.Value is not null)
            {
                return Convert.ToInt32(result.Value);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error($"Failed to read service start type: {name}", ex);
        }
        return null;
    }

    public static bool? IsRunning(string name)
    {
        try
        {
            using var handle = OpenService(name, ServiceQueryStatus);
            ServiceStatus status = QueryStatus(handle);
            return status.dwCurrentState is ServiceRunning or ServiceStartPending or ServiceContinuePending;
        }
        catch (ServiceException ex)
        {
            if (ex.Code == ErrorServiceDoesNotExist)
            {
                return null;
            }
            AppLog.Warning($"Cannot query service {name}: {ex.Message}");
            return null;
        }
    }

    public static void SetStartType(string name, int startType)
    {
        using ServiceHandle service = OpenService(name, ServiceChangeConfig);
        if (!ChangeServiceConfigW(service.Handle, ServiceNoChange, (uint)startType, ServiceNoChange, null, null, IntPtr.Zero, null, null, null, null))
        {
            int code = Marshal.GetLastWin32Error();
            throw new ServiceException(LastErrorMessage($"Не удалось изменить тип запуска службы «{name}»", code), code);
        }
        AppLog.Info($"Service {name} start type changed to {startType}");
    }

    /// <summary>Stop a service and wait until it reaches SERVICE_STOPPED.</summary>
    public static void StopService(string name, double timeoutSeconds = DefaultTimeoutSeconds)
    {
        double timeout = NormalizeTimeout(timeoutSeconds);
        try
        {
            using ServiceHandle service = OpenService(name, ServiceQueryStatus | ServiceStop);
            ServiceStatus status = QueryStatus(service);
            if (status.dwCurrentState == ServiceStopped)
            {
                AppLog.Info($"Service {name} already stopped");
                return;
            }
            if (status.dwCurrentState != ServiceStopPending)
            {
                if (!ControlService(service.Handle, ServiceControlStop, out status))
                {
                    int code = Marshal.GetLastWin32Error();
                    if (code == ErrorServiceNotActive)
                    {
                        // The service finished stopping between query and control.
                        if (!WaitForState(service, ServiceStopped, timeout))
                        {
                            throw new ServiceException($"Служба «{name}» не остановилась за {timeout:0} с.");
                        }
                        AppLog.Info($"Service {name} stopped");
                        return;
                    }
                    throw new ServiceException(StopErrorMessage(name, code), code);
                }
            }
            if (!WaitForState(service, ServiceStopped, timeout))
            {
                throw new ServiceException($"Служба «{name}» не остановилась за {timeout:0} с.");
            }
        }
        catch (ServiceException ex) when (ex.Code == ErrorServiceDoesNotExist)
        {
            return;
        }
        AppLog.Info($"Service {name} stopped");
    }

    /// <summary>Start a service and wait until it reaches SERVICE_RUNNING.</summary>
    public static void StartService(string name, double timeoutSeconds = DefaultTimeoutSeconds)
    {
        double timeout = NormalizeTimeout(timeoutSeconds);
        try
        {
            using ServiceHandle service = OpenService(name, ServiceQueryStatus | ServiceStart);
            ServiceStatus status = QueryStatus(service);
            if (status.dwCurrentState == ServiceRunning)
            {
                AppLog.Info($"Service {name} already running");
                return;
            }
            if (status.dwCurrentState == ServiceStopPending)
            {
                if (!WaitForState(service, ServiceStopped, timeout))
                {
                    throw new ServiceException($"Служба «{name}» не остановилась за {timeout:0} с перед запуском.");
                }
                status = QueryStatus(service);
            }
            if (status.dwCurrentState != ServiceStartPending)
            {
                if (!StartServiceW(service.Handle, 0, IntPtr.Zero))
                {
                    int code = Marshal.GetLastWin32Error();
                    if (code == ErrorServiceAlreadyRunning)
                    {
                        AppLog.Info($"Service {name} already running");
                        return;
                    }
                    throw new ServiceException(StartErrorMessage(name, code), code);
                }
            }
            if (!WaitForState(service, ServiceRunning, timeout))
            {
                throw new ServiceException($"Служба «{name}» не запустилась за {timeout:0} с.");
            }
        }
        catch (ServiceException ex) when (ex.Code == ErrorServiceDoesNotExist)
        {
            return;
        }
        AppLog.Info($"Service {name} started");
    }

    private static ServiceHandle OpenService(string name, uint access)
    {
        IntPtr manager = OpenSCManagerW(null, null, ScManagerConnect);
        if (manager == IntPtr.Zero)
        {
            int code = Marshal.GetLastWin32Error();
            throw new ServiceException(LastErrorMessage("Не удалось открыть менеджер служб", code), code);
        }
        try
        {
            IntPtr service = OpenServiceW(manager, name, access);
            if (service == IntPtr.Zero)
            {
                int code = Marshal.GetLastWin32Error();
                if (code == ErrorServiceDoesNotExist)
                {
                    throw new ServiceException($"Служба «{name}» не найдена.", code);
                }
                throw new ServiceException(LastErrorMessage($"Не удалось открыть службу «{name}»", code), code);
            }
            return new ServiceHandle(service);
        }
        finally
        {
            CloseServiceHandle(manager);
        }
    }

    private static ServiceStatus QueryStatus(ServiceHandle service)
    {
        if (!QueryServiceStatus(service.Handle, out ServiceStatus status))
        {
            int code = Marshal.GetLastWin32Error();
            throw new ServiceException(LastErrorMessage("Не удалось получить состояние службы", code), code);
        }
        return status;
    }

    private static bool WaitForState(ServiceHandle service, uint target, double timeoutSeconds)
    {
        double baseTimeout = NormalizeTimeout(timeoutSeconds);
        // A service may report a longer WaitHint while stopping/starting; allow it up to 20 seconds.
        double maxTimeout = Math.Max(baseTimeout, MaxWaitHintTimeoutSeconds);
        var watch = Stopwatch.StartNew();
        while (true)
        {
            ServiceStatus status = QueryStatus(service);
            if (status.dwCurrentState == target)
            {
                return true;
            }
            if (status.dwCurrentState is ServiceStopped or ServiceRunning)
            {
                return status.dwCurrentState == target;
            }

            double waitHint = status.dwWaitHint > 0 ? status.dwWaitHint / 1000.0 : 0;
            double deadline = Math.Clamp(waitHint, baseTimeout, maxTimeout);
            if (watch.Elapsed.TotalSeconds >= deadline)
            {
                return false;
            }
            Thread.Sleep(PollIntervalMs);
        }
    }

    private static double NormalizeTimeout(double timeoutSeconds)
        => timeoutSeconds > 0 ? timeoutSeconds : DefaultTimeoutSeconds;

    private static string StopErrorMessage(string name, int code)
    {
        string detail = Win32Detail(code);
        return code switch
        {
            ErrorDependentServicesRunning =>
                $"Не удалось остановить службу «{name}»: от неё зависят запущенные службы. " +
                $"Сначала остановите зависимые службы. (Win32 {code}: {detail})",
            ErrorAccessDenied =>
                $"Не удалось остановить службу «{name}»: недостаточно прав. " +
                $"Запустите WinTweaker от имени администратора. (Win32 {code}: {detail})",
            _ => $"{LastErrorMessage($"Не удалось остановить службу «{name}»", code)}"
        };
    }

    private static string StartErrorMessage(string name, int code)
    {
        string detail = Win32Detail(code);
        return code switch
        {
            ErrorServiceDisabled =>
                $"Не удалось запустить службу «{name}»: служба отключена. " +
                $"Сначала измените тип запуска. (Win32 {code}: {detail})",
            ErrorAccessDenied =>
                $"Не удалось запустить службу «{name}»: недостаточно прав. " +
                $"Запустите WinTweaker от имени администратора. (Win32 {code}: {detail})",
            _ => LastErrorMessage($"Не удалось запустить службу «{name}»", code)
        };
    }

    private static string LastErrorMessage(string prefix, int code)
        => $"{prefix} (код {code}: {Win32Detail(code)})";

    private static string Win32Detail(int code)
    {
        try
        {
            string message = new Win32Exception(code).Message.Trim();
            return message.Length > 0 ? message : "неизвестная ошибка";
        }
        catch
        {
            return "неизвестная ошибка";
        }
    }

    private sealed class ServiceHandle : IDisposable
    {
        public IntPtr Handle { get; }
        public ServiceHandle(IntPtr handle) => Handle = handle;
        public void Dispose() => CloseServiceHandle(Handle);
    }
}

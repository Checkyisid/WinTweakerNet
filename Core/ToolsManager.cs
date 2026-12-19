using System.ComponentModel;
using System.Diagnostics;

namespace WinTweakerNet.Core;

public sealed class ToolException : Exception
{
    public ToolException(string message) : base(message) { }
    public ToolException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Launching Windows tools and restarting Explorer.</summary>
public static class ToolsManager
{
    public static void OpenRegedit() => RunElevated("regedit.exe");

    public static void OpenTaskManager() => RunElevated("taskmgr.exe");

    public static void OpenMsconfig() => RunElevated("msconfig.exe");

    public static void OpenCommandPrompt()
    {
        string profile = Environment.GetEnvironmentVariable("USERPROFILE") ?? string.Empty;
        RunElevated("cmd.exe", $"/k cd /d \"{profile}\"");
    }

    private static void RunElevated(string executable, string parameters = "")
    {
        if (!Admin.IsAdmin())
        {
            throw new ToolException("Нужны права администратора. Перезапустите WinTweaker от имени администратора.");
        }
        (bool success, int code) = Admin.ShellExecuteRunas(executable, parameters);
        if (!success)
        {
            throw new ToolException(
                $"Не удалось запустить {executable} (код {code}). Возможно, запрос UAC был отклонён.");
        }
        AppLog.Info($"Launched elevated: {executable} {parameters}");
    }

    private static bool ExplorerRunning()
    {
        try
        {
            Process[] processes = Process.GetProcessesByName("explorer");
            foreach (Process process in processes)
            {
                process.Dispose();
            }
            return processes.Length > 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to query explorer.exe", ex);
            return false;
        }
    }

    /// <summary>Restart explorer.exe and verify that the process is back.</summary>
    public static void RestartExplorer()
    {
        if (!Admin.IsAdmin())
        {
            throw new ToolException("Для перезапуска проводника нужны права администратора.");
        }

        AppLog.Info("Restarting explorer.exe");
        try
        {
            foreach (Process process in Process.GetProcessesByName("explorer"))
            {
                try
                {
                    process.Kill();
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    AppLog.Warning($"Failed to stop explorer.exe (PID {process.Id}): {ex.Message}");
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new ToolException($"Не удалось завершить explorer.exe: {ex.Message}", ex);
        }

        Thread.Sleep(800);
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Error("Direct explorer.exe start failed", ex);
        }

        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed.TotalSeconds < 8.0)
        {
            if (ExplorerRunning())
            {
                AppLog.Info("explorer.exe restarted");
                return;
            }
            Thread.Sleep(400);
        }

        throw new ToolException(
            "Проводник не запустился автоматически. Нажмите Ctrl+Shift+Esc, запустите explorer.exe вручную или перезайдите в систему.");
    }
}

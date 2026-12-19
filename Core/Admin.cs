using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace WinTweakerNet.Core;

/// <summary>Administrator checks and UAC relaunch helpers.</summary>
public static class Admin
{
    private const int ShellExecuteSuccessThreshold = 32;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr ShellExecuteW(
        IntPtr hwnd,
        string? lpOperation,
        string lpFile,
        string? lpParameters,
        string? lpDirectory,
        int nShowCmd);

    public static bool IsAdmin()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception ex)
        {
            AppLog.Warning($"Failed to check administrator rights: {ex.Message}");
            return false;
        }
    }

    /// <summary>Start a process elevated through the Windows UAC prompt.</summary>
    public static (bool Success, int Code) ShellExecuteRunas(string executable, string parameters = "", string? workingDir = null)
    {
        IntPtr result = ShellExecuteW(
            IntPtr.Zero,
            "runas",
            executable,
            string.IsNullOrEmpty(parameters) ? null : parameters,
            workingDir,
            1);
        long raw = result.ToInt64();
        bool success = raw > ShellExecuteSuccessThreshold;
        if (!success)
        {
            AppLog.Warning($"ShellExecuteW(runas) failed for {executable}: code {raw}");
        }
        int code = raw > int.MaxValue || raw < int.MinValue ? -1 : (int)raw;
        return (success, code);
    }

    public static (bool Success, int Code) RelaunchAsAdmin()
    {
        string executable = Environment.ProcessPath
            ?? Process.GetCurrentProcess().MainModule?.FileName
            ?? string.Empty;
        string parameters = string.Join(" ", Environment.GetCommandLineArgs().Skip(1).Select(QuoteArgument));
        string workingDir = AppContext.BaseDirectory;
        AppLog.Info($"Relaunching elevated: {executable} {parameters}");
        return ShellExecuteRunas(executable, parameters, workingDir);
    }

    public static string FormatShellExecuteError(int code)
    {
        return code switch
        {
            0 => "Недостаточно памяти или ресурсов.",
            2 => "Файл не найден.",
            3 => "Не найден путь.",
            5 => "Доступ запрещён.",
            31 => "Не удалось открыть связанное приложение.",
            _ when code <= ShellExecuteSuccessThreshold =>
                $"Запрос прав администратора был отклонён или завершился ошибкой (код {code}).",
            _ => $"Неизвестная ошибка запуска (код {code})."
        };
    }

    private static string QuoteArgument(string argument)
    {
        if (argument.Length == 0)
        {
            return "\"\"";
        }
        if (!argument.Any(char.IsWhiteSpace) && !argument.Contains('"'))
        {
            return argument;
        }
        return "\"" + argument.Replace("\"", "\\\"") + "\"";
    }
}

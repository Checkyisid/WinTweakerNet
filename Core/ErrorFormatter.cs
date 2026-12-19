using System.ComponentModel;

namespace WinTweakerNet.Core;

/// <summary>Formats exceptions for user-facing dialogs so the text is never empty.</summary>
public static class ErrorFormatter
{
    public const string DefaultMessage = "Неизвестная ошибка.";

    public static string Format(Exception? exception, string fallback = DefaultMessage)
    {
        if (exception is null)
        {
            return fallback;
        }

        string message = Clean(exception.Message);
        if (message.Length > 0)
        {
            return message;
        }

        Exception root = exception.GetBaseException() ?? exception;
        if (!ReferenceEquals(root, exception))
        {
            message = Clean(root.Message);
            if (message.Length > 0)
            {
                return message;
            }
        }

        string typeName = root.GetType().Name;
        if (typeName.Length == 0)
        {
            typeName = root.GetType().FullName ?? nameof(Exception);
        }

        if (root is Win32Exception win32)
        {
            return $"{typeName} (код Win32 {win32.NativeErrorCode})";
        }

        int hresult = root.HResult;
        return hresult != 0
            ? $"{typeName} (HRESULT 0x{hresult:X8})"
            : $"{typeName} (код неизвестен)";
    }

    /// <summary>Best-effort Win32 error code from a Win32 or HRESULT-based exception chain.</summary>
    public static int GetErrorCode(Exception? exception)
    {
        if (exception is null)
        {
            return 0;
        }

        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is Win32Exception win32)
            {
                return win32.NativeErrorCode;
            }
            int hresult = current.HResult;
            if ((hresult & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000))
            {
                return hresult & 0xFFFF;
            }
        }

        return 0;
    }

    private static string Clean(string? text) => (text ?? string.Empty).Trim();
}

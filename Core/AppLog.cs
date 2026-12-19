using System.Text;

namespace WinTweakerNet.Core;

/// <summary>Small rotating file logger: %LOCALAPPDATA%\WinTweaker\logs\app.log.</summary>
public static class AppLog
{
    private const long MaxBytes = 1_000_000;
    private const int BackupCount = 3;
    private static readonly object Sync = new();
    private static bool _configured;

    public static void Configure()
    {
        lock (Sync)
        {
            try
            {
                AppPaths.EnsureDataDirs();
            }
            catch
            {
                // Logging must never crash the application.
            }
            _configured = true;
        }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warning(string message) => Write("WARNING", message);
    public static void Error(string message) => Write("ERROR", message);
    public static void Debug(string message) => Write("DEBUG", message);

    public static void Error(string message, Exception ex) =>
        Write("ERROR", $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Sync)
            {
                if (!_configured)
                {
                    AppPaths.EnsureDataDirs();
                    _configured = true;
                }

                string path = Path.Combine(AppPaths.LogDir, "app.log");
                RotateIfNeeded(path);
                string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | {level,-8} | WinTweakerNet | {message}{Environment.NewLine}";
                File.AppendAllText(path, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Ignore logging failures (for example, a locked log file).
        }
    }

    private static void RotateIfNeeded(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length < MaxBytes)
        {
            return;
        }

        for (int i = BackupCount; i >= 1; i--)
        {
            string source = i == 1 ? path : $"{path}.{i - 1}";
            string destination = $"{path}.{i}";
            if (File.Exists(source))
            {
                File.Move(source, destination, overwrite: true);
            }
        }
    }
}

namespace WinTweakerNet.Core;

/// <summary>Paths used by WinTweaker.</summary>
public static class AppPaths
{
    public const string AppName = "WinTweaker";
    public const string AppVersion = "1.0.0";

    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        AppName);

    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string BackupFile => Path.Combine(DataDir, "backup.json");
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string HostsBackupDir => Path.Combine(DataDir, "hosts-backups");

    public static string SystemRoot { get; } =
        Environment.GetEnvironmentVariable("SystemRoot") is { Length: > 0 } root ? root : @"C:\Windows";

    public static string HostsFile => Path.Combine(SystemRoot, "System32", "drivers", "etc", "hosts");

    public static string WindowsTemp => Path.Combine(SystemRoot, "Temp");

    public static string UserTemp => Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public static void EnsureDataDirs()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(LogDir);
    }
}

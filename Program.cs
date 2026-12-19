using WinTweakerNet.Core;
using WinTweakerNet.UI;

namespace WinTweakerNet;

static class Program
{
    /// <summary>The main entry point for the application.</summary>
    [STAThread]
    static void Main(string[] args)
    {
        AppLog.Configure();
        ApplicationConfiguration.Initialize();
#pragma warning disable WFO5001
        Application.SetColorMode(SystemColorMode.Dark);
#pragma warning restore WFO5001

        Application.ThreadException += (_, e) =>
        {
            AppLog.Error("Unhandled UI exception", e.Exception);
            MessageBox.Show(
                $"Произошла непредвиденная ошибка:\n\n{ErrorFormatter.Format(e.Exception)}",
                "WinTweaker — ошибка",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                AppLog.Error("Unhandled exception", ex);
            }
        };

        bool smoke = false;
        string? smokePath = null;
        int smokePage = 0;
        int smokeHeight = 0;
        bool smokeBottom = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--smoke-bottom")
            {
                smokeBottom = true;
                continue;
            }
            if (args[i] == "--smoke" && i + 1 < args.Length)
            {
                smoke = true;
                smokePath = args[++i];
            }
            else if (args[i] == "--smoke-page" && i + 1 < args.Length)
            {
                _ = int.TryParse(args[++i], out smokePage);
            }
            else if (args[i] == "--smoke-height" && i + 1 < args.Length)
            {
                _ = int.TryParse(args[++i], out smokeHeight);
            }
        }

        AppLog.Info($"Starting WinTweaker {AppPaths.AppVersion} (admin={Admin.IsAdmin()})");
        Application.Run(new MainForm(smoke, smokePath, smokePage, smokeHeight, smokeBottom));
    }
}

using System.Security.Principal;

namespace Unimportable;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--verify"])
            return Setup.VerifyPayload() ? 0 : 1;

        ApplicationConfiguration.Initialize();
        try
        {
            if (args is ["--elevated", var sid, ..])
            {
                using var identity = WindowsIdentity.GetCurrent();
                if (identity.User?.Value != sid)
                    throw new InvalidOperationException("Use the same Windows account to complete setup.");
                if (args is [_, _, "menu"])
                    return Setup.RegisterUnsignedPackage(AppContext.BaseDirectory) ? 0 : 1;
                if (args is [_, _, "install", var folder, var mode, var cleanup, var videos])
                    return Setup.Install(folder, mode == "modern", bool.Parse(cleanup), bool.Parse(videos), true) ? 0 : 2;
                if (args is [_, _, "settings", var archives, var skipVideos])
                {
                    Setup.SaveSettings(bool.Parse(archives), bool.Parse(skipVideos), true);
                    return 0;
                }
                if (args is [_, _, "remove"])
                {
                    Setup.Uninstall(true);
                    return 0;
                }
                return 1;
            }

            if (args is ["--uninstall"])
            {
                if (AppWindow.ConfirmRemoval())
                    Setup.Uninstall();
                return 0;
            }

            if (args is ["--import", _, ..])
            {
                var songs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "D-CELL GAMES", "UNBEATABLE", "CustomSongs");
                var result = DesktopImport.Run(args[1..], songs, AppConfig.Read(AppContext.BaseDirectory));
                using var report = AppWindow.Report(result);
                report.ShowDialog();
                return result.Skipped.Count == 0 ? 0 : 1;
            }

            using var window = Setup.IsInstalledCopy ? AppWindow.About() : AppWindow.Installer();
            if (args is ["--setup", var installer])
                window.Icon = Icon.ExtractAssociatedIcon(installer);
            window.ShowDialog();
            return 0;
        }
        catch (Exception error)
        {
            using var notice = AppWindow.Notice("Something went wrong", error.Message);
            notice.ShowDialog();
            return 1;
        }
    }
}

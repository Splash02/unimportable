using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

internal static class SetupLauncher
{
    [STAThread]
    private static int Main(string[] args)
    {
        var verify = args.Length == 1 && args[0] == "--verify";
        var folder = Path.Combine(Path.GetTempPath(), "unimportable-" + Guid.NewGuid().ToString("N"));
        var app = Path.Combine(folder, "unimportable.exe");
        var created = false;
        try
        {
            Directory.CreateDirectory(folder);
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("unimportable.exe"))
            using (var output = new FileStream(app, FileMode.CreateNew, FileAccess.Write))
            {
                created = true;
                input.CopyTo(output);
            }

            var arguments = verify ? "--verify" : "--setup \"" + Application.ExecutablePath + "\"";
            using (var process = Process.Start(new ProcessStartInfo(app, arguments)
            {
                UseShellExecute = false,
                WorkingDirectory = folder
            }))
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }
        catch (Exception error)
        {
            if (!verify)
                MessageBox.Show(error.Message, "unimportable", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        finally
        {
            try
            {
                if (created)
                {
                    File.Delete(app);
                    Directory.Delete(folder);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

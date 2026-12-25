using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Unimportable;

internal static class ExplorerRestart
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct ProcessIdentity
    {
        internal int Id;
        internal long Started;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RmStartSession(out uint session, uint flags, [Out] char[] key);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmRegisterResources(uint session, uint files, nint paths,
        uint count, ProcessIdentity[] processes, uint services, nint names);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmShutdown(uint session, uint flags, nint callback);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmRestart(uint session, uint flags, nint callback);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint session);

    private static ProcessIdentity[] FindOwners(string path)
    {
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        using var current = Process.GetCurrentProcess();
        var owners = new List<ProcessIdentity>();
        foreach (var process in Process.GetProcessesByName("explorer"))
        {
            using (process)
            {
                try
                {
                    if (process.SessionId == current.SessionId &&
                        string.Equals(process.MainModule?.FileName, explorer, StringComparison.OrdinalIgnoreCase) &&
                        process.Modules.Cast<ProcessModule>().Any(m => string.Equals(m.FileName, path, StringComparison.OrdinalIgnoreCase)))
                        owners.Add(new ProcessIdentity { Id = process.Id, Started = process.StartTime.ToFileTimeUtc() });
                }
                catch (Exception error) when (error is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    continue;
                }
            }
        }
        return owners.OrderBy(owner => owner.Id).ToArray();
    }

    internal static bool Retry(string path, bool updating = false)
    {
        var owners = FindOwners(path);
        if (owners.Length == 0)
            return AppWindow.RetryRemoval(updating);
        if (!AppWindow.ConfirmExplorerRestart(updating))
            return false;
        if (!FindOwners(path).SequenceEqual(owners))
            return true;

        const uint onlyRestartable = 0x10;
        if (RmStartSession(out var session, 0, new char[33]) != 0)
            return AppWindow.RetryRemoval(updating);
        int shutdown;
        int restart;
        try
        {
            if (RmRegisterResources(session, 0, 0, (uint)owners.Length, owners, 0, 0) != 0)
                return AppWindow.RetryRemoval(updating);
            try
            {
                shutdown = RmShutdown(session, onlyRestartable, 0);
            }
            finally
            {
                restart = RmRestart(session, 0, 0);
            }
        }
        finally
        {
            RmEndSession(session);
        }
        if (restart != 0 && shutdown == 0)
            throw new IOException("Windows could not restart File Explorer. Open Task Manager and run explorer.exe.");
        return shutdown == 0 || AppWindow.RetryRemoval(updating);
    }
}

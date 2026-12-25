using Microsoft.Win32;
using System.Diagnostics;
using System.Text.Json;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Unimportable;

internal sealed record AppConfig(bool DeleteSourceArchive = false, bool DeleteVideoFiles = false,
    bool ExplorerPackage = true, bool Shortcut = false, bool CreatedFolder = false)
{
    internal const string FileName = "config.json";

    internal static AppConfig Read(string folder)
    {
        var path = Path.Combine(folder, FileName);
        if (!File.Exists(path))
            return new AppConfig();
        return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Invalid config.json.");
    }

    internal void Save(string folder)
    {
        var file = Path.Combine(folder, FileName);
        var temp = Path.Combine(folder, Path.GetRandomFileName());
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream))
                writer.Write(json);
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
}

internal static class Setup
{
    internal const string Publisher = "Splash!";
    internal static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Splash02.unimportable";
    private const string Verb = @"Software\Classes\*\shell\Splash02.unimportable";
    private const string CommandId = "{831F5068-9FFE-48A7-A47A-5A2FD64BA5D9}";
    private const string ComKey = @"Software\Classes\CLSID\" + CommandId;
    private const string Package = "Splash02.Unimportable.Menu";
    private const string App = "unimportable.exe";
    private const string ExplorerDll = "ExplorerCommand.dll";
    private static readonly string[] Resources = [ExplorerDll, "Logo.png", "AppxManifest.xml", "ContextMenu.msix"];
    private static readonly string PowerShell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
    private static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "unimportable.lnk");
    private static object? Setting(string name) => Registry.GetValue(@"HKEY_CURRENT_USER\" + UninstallKey, name, null);
    private static string? Installed => Setting("InstallLocation") is string path && File.Exists(Path.Combine(path, App))
        ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) : null;
    internal static string DefaultDirectory => Installed ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "unimportable");
    internal static bool IsInstalledCopy => Installed is string folder && SamePath(Environment.ProcessPath!, Path.Combine(folder, App));
    internal static bool ModernAvailable => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);
    internal static bool IsInstallation(string folder)
    {
        var exe = Path.Combine(folder, App);
        if (!Path.IsPathFullyQualified(folder) || !File.Exists(exe) ||
            (File.GetAttributes(exe) & FileAttributes.ReparsePoint) != 0)
            return false;
        var info = FileVersionInfo.GetVersionInfo(exe);
        return info.ProductName is "unimportable" or "unimportable-setup" &&
            (info.CompanyName == Publisher || Installed is string registered && SamePath(folder, registered));
    }

    internal static AppConfig ReadConfig(string folder)
    {
        if (!File.Exists(Path.Combine(folder, AppConfig.FileName)) && Installed is string registered &&
            SamePath(folder, registered) && Setting("ExplorerPackage") is int modern)
            return new AppConfig(Setting("DeleteSourceArchive") is 1, false, modern == 1,
                Setting("Shortcut") is 1, Setting("CreatedFolder") is 1);
        return AppConfig.Read(folder);
    }

    internal static void SaveSettings(bool archives, bool videos, bool elevated = false)
    {
        if (!IsInstalledCopy)
            throw new IOException("Open unimportable from the Start menu.");
        var folder = DefaultDirectory;
        ArchiveImport.CheckParents(folder);
        var config = AppConfig.Read(folder) with { DeleteSourceArchive = archives, DeleteVideoFiles = videos };
        try { config.Save(folder); }
        catch (UnauthorizedAccessException) when (!elevated)
        {
            if (Elevate(Environment.ProcessPath!, "settings", archives.ToString(), videos.ToString()) != 0)
                throw new IOException("Could not save config.json.");
        }
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int change, uint flags, nint first, nint second);

    private static bool SamePath(string path, string other) => string.Equals(path, other, StringComparison.OrdinalIgnoreCase);

    internal static bool VerifyPayload()
    {
        var assembly = Assembly.GetExecutingAssembly();
        foreach (var resource in Resources)
        {
            using var input = assembly.GetManifestResourceStream(resource);
            if (input == null || input.Length == 0)
                return false;
        }
        using var package = new System.IO.Compression.ZipArchive(assembly.GetManifestResourceStream("ContextMenu.msix")!);
        return package.GetEntry("AppxManifest.xml") != null && package.GetEntry("Logo.png") != null
            && Poster.Regular.Name == "Londrina Solid";
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            using var probe = new FileStream(Path.Combine(folder, Path.GetRandomFileName()), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static int Elevate(string executable, params string[] args)
    {
        using var user = WindowsIdentity.GetCurrent();
        var start = new ProcessStartInfo(executable) { UseShellExecute = true, Verb = "runas" };
        start.ArgumentList.Add("--elevated");
        start.ArgumentList.Add(user.User!.Value);
        foreach (var arg in args)
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Could not start setup.");
        process.WaitForExit();
        return process.ExitCode;
    }

    internal static bool Install(string path, bool modern, bool deleteArchives, bool deleteVideos, bool elevated = false)
    {
        if (!Path.IsPathFullyQualified(path))
            throw new IOException("Choose a full installation path.");
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var exe = Path.Combine(folder, App);
        if (Installed is string previous && !SamePath(folder, previous))
            throw new IOException("Uninstall the existing copy before moving it to a different folder.");
        ArchiveImport.CheckParents(folder);
        var created = !Directory.Exists(folder);
        if (!CanWrite(folder))
        {
            if (elevated)
                throw new UnauthorizedAccessException("Cannot write to the selected folder.");
            var result = Elevate(Environment.ProcessPath!, "install", folder, modern ? "modern" : "classic",
                deleteArchives.ToString(), deleteVideos.ToString());
            return result switch { 0 => true, 2 => false, _ => throw new IOException("Installation did not finish.") };
        }

        if (!VerifyPayload())
            throw new InvalidDataException("Setup is incomplete. Download it again.");
        var update = IsInstallation(folder);
        var configPath = Path.Combine(folder, AppConfig.FileName);
        if (Directory.Exists(configPath) || File.Exists(configPath) &&
            (!update || (File.GetAttributes(configPath) & FileAttributes.ReparsePoint) != 0))
            throw new IOException("The selected folder already contains config.json. Choose another folder.");
        var old = update ? ReadConfig(folder) : new AppConfig();
        var recoverFolder = !update && !created && SamePath(folder, DefaultDirectory) &&
            Directory.EnumerateFileSystemEntries(folder).SequenceEqual([Path.Combine(folder, ExplorerDll)], StringComparer.OrdinalIgnoreCase);
        var shortcutCreated = false;
        var writes = new List<string>();
        var backups = new Dictionary<string, string>();
        var removedPackage = false;
        var registered = false;
        var registering = false;
        try
        {
            if (update)
            {
                foreach (var name in Resources.Prepend(App).Append(AppConfig.FileName))
                {
                    var target = Path.Combine(folder, name);
                    if (!File.Exists(target))
                        continue;
                    if ((File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException($"Cannot update a linked file: {name}");
                    var backup = Path.Combine(folder, Path.GetRandomFileName());
                    File.Copy(target, backup);
                    backups.Add(target, backup);
                }
            }
            CopyFiles(folder, update, writes);
            if (!File.Exists(Shortcut))
            {
                CreateShortcut(exe, Shortcut);
                shortcutCreated = true;
            }

            if (update && old.ExplorerPackage && ModernAvailable)
            {
                RemovePackage();
                removedPackage = true;
            }
            registered = modern && ModernAvailable && RegisterPackage(folder);
            var config = new AppConfig(deleteArchives, deleteVideos, registered, shortcutCreated || old.Shortcut,
                created || recoverFolder || old.CreatedFolder);
            config.Save(folder);
            writes.Add(configPath);
            registering = true;
            Register(Registry.CurrentUser, exe, registered);
            SHChangeNotify(0x08000000, 0, 0, 0);
            return !modern || registered;
        }
        catch
        {
            if (registering && !update)
                Unregister(Registry.CurrentUser);
            if (registered)
                RemovePackage();
            if (shortcutCreated)
                File.Delete(Shortcut);
            foreach (var file in writes)
            {
                if (backups.Remove(file, out var backup))
                    File.Move(backup, file, true);
                else
                    File.Delete(file);
            }
            if (removedPackage)
                RegisterPackage(folder);
            if (!update && created && !Directory.EnumerateFileSystemEntries(folder).Any())
                Directory.Delete(folder);
            throw;
        }
        finally
        {
            foreach (var backup in backups.Values)
                File.Delete(backup);
        }
    }

    internal static void CopyFiles(string folder, bool update, List<string> writes)
    {
        var files = Resources.Append(App).ToList();
        var command = Path.Combine(folder, ExplorerDll);
        if (File.Exists(command) && MatchesCommand(command))
            files.Remove(ExplorerDll);
        foreach (var name in files)
        {
            var target = Path.Combine(folder, name);
            if (Directory.Exists(target) || (!update && File.Exists(target)))
                throw new IOException($"The selected folder already contains {name}. Choose another folder.");
        }

        foreach (var name in files)
        {
            using var input = name == App ? File.OpenRead(Environment.ProcessPath!) :
                Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!;
            var target = Path.Combine(folder, name);
            var temp = Path.Combine(folder, Path.GetRandomFileName());
            var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output)
                    input.CopyTo(output);
                try
                {
                    File.Move(temp, target, update);
                }
                catch (Exception error) when (update && name is App or ExplorerDll && error is IOException or UnauthorizedAccessException &&
                    (error.HResult & 0xffff) is 5 or 32 or 33)
                {
                    if (name == App)
                        throw new IOException("Close unimportable and any import results, then try the update again.", error);
                    if (!ExplorerRestart.Retry(target, updating: true))
                        throw new IOException("Update cancelled. Close any open context menus and try again.", error);
                    File.Move(temp, target, true);
                }
                writes.Add(target);
            }
            finally
            {
                File.Delete(temp);
            }
        }
    }

    private static bool MatchesCommand(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            return false;
        using var embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream(ExplorerDll)!;
        using var existing = File.OpenRead(path);
        if (existing.Length != embedded.Length)
            return false;
        var bytes = new byte[checked((int)embedded.Length)];
        embedded.ReadExactly(bytes);
        var installed = new byte[bytes.Length];
        existing.ReadExactly(installed);
        return installed.AsSpan().SequenceEqual(bytes);
    }

    internal static void CreateShortcut(string exe, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var type = Type.GetTypeFromProgID("WScript.Shell", true)!;
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic link = shell.CreateShortcut(destination);
        link.TargetPath = exe;
        link.WorkingDirectory = Path.GetDirectoryName(exe);
        link.IconLocation = exe + ",0";
        link.Description = "unimportable";
        link.Save();
        if (!File.Exists(destination))
            throw new IOException("Could not create the Start menu shortcut.");
    }

    internal static void Register(RegistryKey root, string exe, bool modern)
    {
        var folder = Path.GetDirectoryName(exe)!;
        using var key = root.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", "unimportable");
        key.SetValue("DisplayVersion", Version);
        key.SetValue("Publisher", Publisher);
        key.SetValue("InstallLocation", folder);
        key.SetValue("DisplayIcon", $"\"{exe}\",0");
        key.SetValue("UninstallString", $"\"{exe}\" --uninstall");
        key.SetValue("NoModify", 1);
        key.SetValue("NoRepair", 1);
        foreach (var legacy in new[] { "DeleteSourceArchive", "ExplorerPackage", "Shortcut", "CreatedFolder" })
            key.DeleteValue(legacy, false);
        RemoveVerbs(root);
        if (!modern)
        {
            using var server = root.CreateSubKey(ComKey + @"\InprocServer32");
            server.SetValue("", Path.Combine(folder, ExplorerDll));
            server.SetValue("ThreadingModel", "Apartment");
            using var verb = root.CreateSubKey(Verb);
            verb.SetValue("", "Add to UNBEATABLE");
            verb.SetValue("Icon", $"\"{exe}\",0");
            verb.SetValue("MultiSelectModel", "Player");
            verb.SetValue("ExplorerCommandHandler", CommandId);
        }
    }

    private static void RemoveVerbs(RegistryKey root)
    {
        root.DeleteSubKeyTree(Verb, false);
        root.DeleteSubKeyTree(ComKey, false);
        foreach (var extension in DesktopImport.Extensions)
            root.DeleteSubKeyTree($@"Software\Classes\SystemFileAssociations\{Path.GetExtension(extension)}\shell\Splash02.unimportable", false);
    }

    internal static void Unregister(RegistryKey root)
    {
        RemoveVerbs(root);
        root.DeleteSubKeyTree(UninstallKey, false);
    }

    private static bool RegisterPackage(string folder)
    {
        try
        {
            var manifest = File.ReadAllText(Path.Combine(folder, "AppxManifest.xml"));
            var install = "Add-AppxPackage -Path (Join-Path $root 'ContextMenu.msix') -ExternalLocation $root";
            if (!manifest.Contains("OID.2.25.", StringComparison.Ordinal))
                return RunPackageCommand(folder, install) == null;

            using var user = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator)
                ? RegisterUnsignedPackage(folder)
                : Elevate(Path.Combine(folder, App), "menu") == 0;
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static bool RegisterUnsignedPackage(string folder) =>
        RunPackageCommand(folder, "Add-AppxPackage -Path (Join-Path $root 'ContextMenu.msix') -ExternalLocation $root -AllowUnsigned") == null;

    private static ProcessStartInfo Command(string script)
    {
        var start = new ProcessStartInfo(PowerShell)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", script })
            start.ArgumentList.Add(argument);
        return start;
    }

    private static string? RunPackageCommand(string folder, string operation)
    {
        using var user = WindowsIdentity.GetCurrent();
        var start = Command("$ErrorActionPreference='Stop'; " +
            $"if ([Security.Principal.WindowsIdentity]::GetCurrent().User.Value -ne '{user.User!.Value}') {{ exit 1 }}; " +
            $"$root=[Uri]::UnescapeDataString('{Uri.EscapeDataString(folder)}'); " + operation);
        start.RedirectStandardError = true;
        using var process = Process.Start(start) ?? throw new IOException("Unable to start Windows package management.");
        var error = process.StandardError.ReadToEnd().Trim();
        process.WaitForExit();
        if (process.ExitCode == 0)
            return null;
        return error.Length == 0 ? "Package registration failed." : error.Split('\n')[0];
    }

    private static void RemovePackage()
    {
        var error = RunPackageCommand(DefaultDirectory, $"Get-AppxPackage -Name '{Package}' | Remove-AppxPackage");
        if (error != null)
            throw new IOException(error);
    }

    internal static void Uninstall(bool elevated = false)
    {
        if (!IsInstalledCopy)
            throw new InvalidOperationException("Use Installed apps in Windows Settings to uninstall unimportable.");
        var folder = DefaultDirectory;
        ArchiveImport.CheckParents(folder);
        if (!CanWrite(folder))
        {
            if (elevated || Elevate(Environment.ProcessPath!, "remove") != 0)
                throw new IOException("Could not remove unimportable.");
            return;
        }
        var config = ReadConfig(folder);
        if (config.ExplorerPackage)
            RemovePackage();
        RemoveVerbs(Registry.CurrentUser);
        SHChangeNotify(0x08000000, 0, 0, 0);
        var removed = false;
        try
        {
            var offeredRestart = false;
            removed = RemoveExplorerCommand(folder, () =>
            {
                if (offeredRestart)
                    return AppWindow.RetryRemoval();
                offeredRestart = true;
                return ExplorerRestart.Retry(Path.Combine(folder, ExplorerDll));
            });
            if (!removed)
                return;
        }
        finally
        {
            if (!removed)
            {
                var registered = config.ExplorerPackage && RegisterPackage(folder);
                Register(Registry.CurrentUser, Environment.ProcessPath!, registered);
                if (registered != config.ExplorerPackage)
                    (config with { ExplorerPackage = registered }).Save(folder);
                SHChangeNotify(0x08000000, 0, 0, 0);
            }
        }

        if (config.Shortcut)
            File.Delete(Shortcut);
        using var helper = StartCleanup(folder, config.CreatedFolder, Environment.ProcessId);
        Unregister(Registry.CurrentUser);
    }

    internal static bool RemoveExplorerCommand(string folder, Func<bool> retry)
    {
        var path = Path.Combine(folder, ExplorerDll);
        do
        {
            ArchiveImport.CheckParents(folder);
            for (var attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    File.Delete(path);
                    return true;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException &&
                    (error.HResult & 0xffff) is 5 or 32 or 33)
                {
                    if (Directory.Exists(path) || File.Exists(path) &&
                        (File.GetAttributes(path) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
                        throw;
                    Thread.Sleep(150);
                }
            }
        } while (retry());
        return false;
    }

    internal static Process StartCleanup(string folder, bool created, int processId)
    {
        ArchiveImport.CheckParents(folder);
        File.Delete(Path.Combine(folder, ExplorerDll));
        var cleanup = Command((processId > 0 ? $"Wait-Process -Id {processId} -ErrorAction SilentlyContinue; " : "") +
            "$root=$env:UNIMPORTABLE_CLEANUP_ROOT; " +
            "$files=@(" + string.Join(",", Resources.Prepend(App).Append(AppConfig.FileName).Where(name => name != ExplorerDll).Select(name => $"'{name}'")) + "); " +
            "foreach ($file in $files) { $path=Join-Path $root $file; " +
            "for ($i=0; $i -lt 60; $i++) { try { [IO.File]::Delete($path); break } catch { Start-Sleep -Milliseconds 500 } } }; " +
            (created ? "if (!(Get-ChildItem -LiteralPath $root -Force)) { [IO.Directory]::Delete($root) }" : ""));
        cleanup.Environment["UNIMPORTABLE_CLEANUP_ROOT"] = folder;
        cleanup.WorkingDirectory = Environment.SystemDirectory;
        return Process.Start(cleanup) ?? throw new IOException("Could not start cleanup.");
    }
}

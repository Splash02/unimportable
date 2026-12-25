using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using SharpCompress.Archives;
using SharpCompress.Readers;
using SharpCompress.Common;

namespace Unimportable;

internal static class SongImport
{
    internal static readonly string[] Extensions = { ".zip", ".rar", ".7z", ".tar", ".tar.gz", ".tgz" };
    internal const string NoMap = "This is not a beatmap.";
    private static readonly char[] Invalid = Path.GetInvalidFileNameChars();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateDirectoryW(string path, IntPtr security);

    internal static string[] Import(string source, string songs, bool removeVideos, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        source = Path.GetFullPath(source);
        songs = Path.GetFullPath(songs);
        var extension = Extensions.FirstOrDefault(ext => source.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
        if (extension == null || (File.GetAttributes(source) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new InvalidDataException("Not a supported archive.");

        CheckParents(songs);
        Directory.CreateDirectory(songs);
        var work = CreateWorkspace(Path.GetDirectoryName(songs)!);
        try
        {
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var input = File.OpenRead(source))
            {
                if (input.Length == 0 || input.Length > 2_147_483_648)
                    throw new InvalidDataException("Archive is empty or larger than 2 GiB.");

                var info = ArchiveFactory.GetArchiveInformation(input);
                input.Position = 0;
                using var archive = info?.SupportsRandomAccess == true ? ArchiveFactory.OpenArchive(input) : null;
                var options = ExtractionOptions.SafeExtract;
                if (archive != null && !archive.IsSolid && archive.Type != ArchiveType.SevenZip)
                {
                    foreach (var entry in archive.Entries)
                        Extract(entry, file => entry.WriteToFile(file, options));
                }
                else
                {
                    using var reader = archive?.ExtractAllEntries() ?? ReaderFactory.OpenReader(input);
                    while (reader.MoveToNextEntry())
                        Extract(reader.Entry, file => reader.WriteEntryToFile(file, options));
                }

                void Extract(IEntry entry, Action<string> write)
                {
                    token.ThrowIfCancellationRequested();
                    if (entry.LinkTarget != null)
                        throw new InvalidDataException("Archive links are not supported.");
                    if (entry.IsDirectory)
                        return;

                    var name = EntryName(entry.Key ?? string.Empty);
                    var separator = name.LastIndexOf('\\');
                    var ext = Path.GetExtension(name.Substring(separator + 1)).ToLowerInvariant();
                    if (name.Length == 0 || removeVideos && (ext == ".mp4" || ext == ".webm"))
                        return;
                    var file = Path.Combine(work, files.Count.ToString());
                    if (!files.TryAdd(name, file))
                        throw new InvalidDataException("Duplicate archive entry: " + name);
                    write(file);

                    if ((ext == ".txt" || ext == ".osu") && File.ReadLines(file).Any(line => line.Trim() == "[Metadata]"))
                        roots.Add(separator < 0 ? "" : name.Substring(0, separator));
                }
            }

            if (roots.Count == 0)
                throw new InvalidDataException(NoMap);

            var title = Path.GetFileName(source);
            return Install(files, roots, title.Substring(0, title.Length - extension.Length), work, songs, token);
        }
        finally
        {
            Directory.Delete(work, true);
        }
    }

    private static string CreateWorkspace(string parent)
    {
        for (var index = 0; ; index++)
        {
            var path = Path.Combine(parent, index == 0 ? ".u" : ".u" + index);
            if (CreateDirectoryW(path, IntPtr.Zero))
                return path;
            var error = Marshal.GetLastWin32Error();
            if (error != 183 && error != 80)
                throw new IOException("Cannot create the import folder.", new System.ComponentModel.Win32Exception(error));
        }
    }

    private static string EntryName(string key)
    {
        var path = key.Replace('/', '\\');
        if (path.StartsWith("\\", StringComparison.Ordinal) || path.Contains(':'))
            throw new InvalidDataException("Unsafe archive path.");
        var parts = path.Split('\\').Where(p => p.Length != 0 && p != ".").ToArray();
        foreach (var part in parts)
        {
            if (part.IndexOfAny(Invalid) >= 0 || part.TrimEnd(' ', '.') != part || IsDevice(part))
                throw new InvalidDataException("Unsafe archive path.");
            if (part.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase))
                return "";
        }
        return string.Join("\\", parts);
    }

    private static bool IsDevice(string name)
    {
        var stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is "CON" or "NUL" or "PRN" or "AUX" or "CONIN$" or "CONOUT$" ||
            stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && "0123456789¹²³".Contains(stem[3]);
    }

    internal static void CheckParents(string path)
    {
        for (var folder = new DirectoryInfo(path); folder != null; folder = folder.Parent)
            if (folder.Exists && (folder.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The destination uses a link.");
    }

    private static string[] Install(Dictionary<string, string> files, HashSet<string> roots, string title,
        string work, string songs, CancellationToken token)
    {
        var groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in files.Keys)
        {
            var root = "";
            if (!roots.Contains(root))
            {
                var split = name.IndexOf('\\');
                while (split >= 0 && !roots.Contains(name.Substring(0, split)))
                    split = name.IndexOf('\\', split + 1);
                if (split < 0)
                    continue;
                root = name.Substring(0, split);
            }
            if (!groups.TryGetValue(root, out var group))
                groups[root] = group = new List<string>();
            group.Add(name);
        }

        var installed = new List<string>();
        var stage = Path.Combine(work, "s");
        try
        {
            foreach (var group in groups)
            {
                var root = group.Key;
                var longest = "";
                foreach (var key in group.Value)
                {
                    token.ThrowIfCancellationRequested();
                    var relative = root.Length == 0 ? key : key.Substring(root.Length + 1);
                    var target = Path.Combine(stage, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Move(files[key], target);
                    if (relative.Length > longest.Length)
                        longest = relative;
                }

                var name = root.Length == 0 ? title : root.Substring(root.LastIndexOf('\\') + 1);
                installed.Add(MoveSong(stage, songs, name, longest));
            }
            return installed.ToArray();
        }
        catch
        {
            for (var i = 0; i < installed.Count; i++)
                Directory.Move(installed[i], Path.Combine(work, "undo" + i));
            throw;
        }
    }

    private static string MoveSong(string stage, string songs, string name, string longest)
    {
        if (string.IsNullOrWhiteSpace(name) || name.TrimEnd('.', ' ') != name)
            throw new InvalidDataException("Invalid song folder name.");

        var limit = 255;
        for (var index = 1; ; index++)
        {
            var suffix = index == 1 ? "" : " (" + index + ")";
            var length = Math.Min(name.Length, limit - suffix.Length);
            if (length > 0 && char.IsHighSurrogate(name[length - 1]))
                length--;
            if (length <= 0)
                throw new PathTooLongException("The song files exceed the Windows path limit.");

            var stem = name.Substring(0, length).TrimEnd('.', ' ');
            if (stem.Length == 0 || IsDevice(stem + suffix))
                throw new PathTooLongException("The song folder name does not fit.");
            var target = Path.Combine(songs, stem + suffix);
            if (Directory.Exists(target) || File.Exists(target))
                continue;
            try
            {
                Directory.Move(stage, target);
            }
            catch (IOException) when (Directory.Exists(target) || File.Exists(target))
            {
                continue;
            }
            catch (IOException ex) when (target.Length > 247 && (ex is PathTooLongException || ex is DirectoryNotFoundException))
            {
                limit = 247 - songs.Length - 1;
                index = 0;
                continue;
            }
            var file = Path.Combine(target, longest);
            if (file.Length <= 259 || File.Exists(file))
                return target;

            Directory.Move(target, stage);
            limit = 259 - songs.Length - longest.Length - 2;
            index = 0;
        }
    }
}

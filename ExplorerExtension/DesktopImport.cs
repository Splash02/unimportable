namespace Unimportable;

internal sealed class ImportResult
{
    internal List<string> Added { get; } = [];
    internal List<string> Skipped { get; } = [];
    internal List<string> Kept { get; } = [];
}

internal static class DesktopImport
{
    internal static readonly string[] Extensions = ArchiveImport.Extensions;
    internal const string NoMap = ArchiveImport.NoMap;

    internal static ImportResult Run(IEnumerable<string> paths, string songs, AppConfig config)
    {
        var result = new ImportResult();
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(path);
            try
            {
                var folders = ArchiveImport.Import(path, songs, config.DeleteVideoFiles);
                result.Added.AddRange(folders.Select(folder => Path.GetFileName(folder)!));
            }
            catch (Exception error) when (error is SharpCompress.Common.InvalidFormatException or SharpCompress.Common.ArchiveException)
            {
                result.Skipped.Add($"{name} — Invalid or damaged archive.");
                continue;
            }
            catch (Exception error)
            {
                result.Skipped.Add($"{name} — {error.Message.Split('\n')[0].Trim()}");
                continue;
            }

            if (!config.DeleteSourceArchive)
                continue;
            try
            {
                File.Delete(path);
            }
            catch (Exception error)
            {
                result.Kept.Add($"{name} — {error.Message.Split('\n')[0].Trim()}");
            }
        }
        return result;
    }
}

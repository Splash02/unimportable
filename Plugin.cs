using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Arcade.UI.MenuStates;
using Arcade.UI.SongSelect;
using BepInEx;
using BepInEx.Configuration;
using Rhythm;
using HarmonyLib;
using UnityEngine;

namespace Unimportable;

[BepInPlugin(Id, "unimportable", Version)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string Id = "splash02.unimportable";
    public const string Version = "1.2.0";

    private readonly ConcurrentQueue<string[]> drops = new();
    private readonly ConcurrentQueue<string> errors = new();
    private readonly CancellationTokenSource cancellation = new();
    private ConfigEntry<bool> deleteSource = null!;
    private ConfigEntry<bool> deleteVideos = null!;
    private ConfigEntry<bool> selectImportedSong = null!;
    private FileDrop? fileDrop;
    private Harmony? patches;
    private Task<List<string>>? importing;
    private string songs = string.Empty;
    private bool hookFailed;

    private void Awake()
    {
        Dependencies.Initialize();
        deleteSource = Config.Bind("Import", "DeleteSourceArchive", true, "Delete the dropped source archive after a successful import");
        deleteVideos = Config.Bind("Import", "DeleteVideoFiles", false, "Skip MP4 and WebM files when importing songs");
        selectImportedSong = Config.Bind("Import", "SelectImportedSong", true, "Select the first imported song in the Arcade menu after each drop");
        songs = Path.Combine(Application.persistentDataPath, "CustomSongs");
        patches = new Harmony(Id);
        patches.PatchAll(typeof(Plugin).Assembly);
        if (Application.platform == RuntimePlatform.WindowsPlayer)
        {
            fileDrop = new FileDrop(drops, errors);
        }
        else
        {
            Logger.LogWarning("file drop requires windows");
        }

        Logger.LogInfo("unimportable loaded");
    }

    private static bool CanImport => ArcadeMenuStateMachine.Instance != null
        && ArcadeMenuStateMachine.Instance.isActiveAndEnabled
        && ArcadeMenuStateMachine.Instance.CurrentState?.StateName == EArcadeMenuStates.SongSelect
        && ArcadeSongDatabase.Instance != null && ArcadeSongList.Instance != null
        && ArcadeSongList.Instance.gameObject.activeInHierarchy;

    private void Update()
    {
        var ready = CanImport;
        if (!hookFailed)
        {
            try
            {
                fileDrop?.Update(ready);
            }
            catch (Exception error)
            {
                hookFailed = true;
                Logger.LogError("cannot enable file drop: " + error.Message);
            }
        }

        while (errors.TryDequeue(out var error))
        {
            Logger.LogWarning("cannot read dropped files: " + error);
        }

        if (!ready || importing is { IsCompleted: false })
            return;

        if (importing != null)
        {
            try
            {
                var imported = importing.GetAwaiter().GetResult();
                if (imported.Count > 0)
                {
                    Logger.LogInfo("imported " + imported.Count + " songs");
                    var database = ArcadeSongDatabase.Instance;
                    database.LoadDatabase();
                    database.RefreshSongList();
                    if (selectImportedSong.Value)
                        SelectImportedSong(database, imported);
                }
            }
            catch (Exception failure)
            {
                Logger.LogWarning("cannot finish import: " + failure.Message);
            }
            importing = null;
        }

        if (!drops.TryDequeue(out var files))
            return;

        var delete = deleteSource.Value;
        var skipVideos = deleteVideos.Value;
        var token = cancellation.Token;
        importing = Task.Run(() => ImportDrop(files, delete, skipVideos, token), token);
    }

    private List<string> ImportDrop(string[] files, bool delete, bool skipVideos, CancellationToken token)
    {
        var imported = new List<string>();
        foreach (var path in files)
        {
            token.ThrowIfCancellationRequested();
            Logger.LogInfo("importing " + Path.GetFileName(path));
            try
            {
                imported.AddRange(SongImport.Import(path, songs, skipVideos, token));
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                Logger.LogWarning("cannot import " + Path.GetFileName(path) + ": " + failure.Message);
                continue;
            }
            if (!delete)
                continue;
            try { File.Delete(path); }
            catch (Exception error) { Logger.LogWarning("source archive kept: " + error.Message); }
        }
        return imported;
    }

    private static void SelectImportedSong(ArcadeSongDatabase database, List<string> imported)
    {
        var songsByFolder = database.SongDatabase.Values
            .Where(item => item.CustomSong && !string.IsNullOrEmpty(item.Song.CustomPath))
            .ToLookup(item => Path.GetFullPath(item.Song.CustomPath), StringComparer.OrdinalIgnoreCase);
        var matches = imported.Select(folder => songsByFolder[folder]).FirstOrDefault(group => group.Any());
        if (matches == null)
            return;

        var target = matches.FirstOrDefault(item => item.BeatmapInfo.difficulty == ArcadeSongDatabase.SelectedDifficulty)
            ?? matches.First();
        if (target.BeatmapInfo.difficulty != ArcadeSongDatabase.SelectedDifficulty)
            database.SetDifficulty(target.BeatmapInfo.difficulty);
        if (database.IndexOfSong(target.Song) < 0)
            database.SetCategory(target.Song.Category);

        var index = database.IndexOfSong(target.Song);
        if (index >= 0)
            ArcadeSongList.Instance.SetSelectedSongIndex(index);
    }

    private void OnDestroy()
    {
        fileDrop?.Dispose();
        cancellation.Cancel();
        patches?.UnpatchSelf();
    }

    [HarmonyPatch(typeof(ArcadeSongDatabase), nameof(ArcadeSongDatabase.LoadDatabase))]
    private static class CustomSongsPatch
    {
        private static void Prefix(ArcadeSongDatabase __instance, ref bool ____loadCustomSongs, BeatmapIndex.Category ___customCategory)
        {
            if (Directory.Exists(Path.Combine(Application.persistentDataPath, "CustomSongs")))
            {
                ____loadCustomSongs = true;
                if (!__instance.SelectableCategories.Contains(___customCategory))
                {
                    __instance.SelectableCategories.Add(___customCategory);
                }
            }
        }
    }
}

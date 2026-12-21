using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ParadiseGameLauncher;


// Runs the startup flow and keeps the current game list, so the pages never have to know
// how games are found, cached or given art:
//   1. LoadFromCache()  – games.json, instant, so the library shows right away
//   2. RefreshAsync()   – scan every launcher, merge, save; then download missing art, save again
// GamesChanged fires after each step, so the UI can redraw with the newest list.
// The "Rescan games" button in settings just calls RefreshAsync() again.
public class LibraryLoader
{
    private readonly AppSettings settings;
    private readonly GameCache cache = new();
    private bool refreshing;
    // Set when RefreshAsync is called while one is already running.
    private bool refreshAgain;

    // Every game in games.json, including ones from launchers that are switched off in settings.
    // Those are kept (with their art) so switching a launcher back on brings them straight back.
    private List<CachedGame> allGames = [];

    // The games to show: alphabetical, without games from launchers switched off in settings
    // and without games the user hid.
    public List<CachedGame> Games => allGames.Where(g => settings.IsLauncherEnabled(g.Source) && !g.IsHidden).ToList();

    // Like Games, but including hidden ones (for Settings > Games, where they can be unhidden).
    public List<CachedGame> GamesIncludingHidden => allGames.Where(g => settings.IsLauncherEnabled(g.Source)).ToList();

    // True while a scan or art download is running (e.g. to show a "Scanning..." message).
    public bool IsRefreshing => refreshing;

    // Fires whenever Games changes. When RefreshAsync is called from the UI (as it normally is),
    // this fires on the UI thread, so handlers can update the screen directly.
    public event Action? GamesChanged;

    // Settings decide which launchers are scanned and hold the SteamGridDB key.
    // They're read each time, so changes made on the settings page apply on the next refresh.
    public LibraryLoader(AppSettings settings)
    {
        this.settings = settings;
    }

    // Step 1: shows what was saved last time, instantly.
    public List<CachedGame> LoadFromCache()
    {
        allGames = cache.Load();
        GamesChanged?.Invoke();
        return Games;
    }

    // Call after a launcher is switched on or off in settings, so the screen updates right away.
    // Switching one ON also needs RefreshAsync() if it was never scanned before.
    public void LaunchersChanged() => GamesChanged?.Invoke();

    // Step 2: scans for changes and fills in missing art.
    // If it's called while one is already running (e.g. an API key saved during the startup scan),
    // that call returns straight away and the running refresh goes round once more when it's done,
    // so the change isn't missed.
    public async Task RefreshAsync()
    {
        if (refreshing)
        {
            refreshAgain = true;
            return;
        }
        refreshing = true;

        try
        {
            do
            {
                refreshAgain = false;
                await RescanAsync();
                await FillMissingArtAsync();
            }
            while (refreshAgain);
        }
        catch (Exception ex)
        {
            // Nothing here should throw, but if it does, the app keeps the list it already has.
            Debug.WriteLine($"[LibraryLoader] Refresh failed: {ex}");
        }
        finally
        {
            refreshing = false;
        }
    }

    // Runs every enabled launcher's scanner and merges the results into the list.
    private async Task RescanAsync()
    {
        var timer = Stopwatch.StartNew();
        List<GameInfoInterface> found = await new CombinedScanner(settings).ScanAllAsync();

        // Only merge games from launchers that were scanned. Games from switched-off launchers
        // are set aside untouched; otherwise Merge would think they'd been uninstalled.
        List<CachedGame> switchedOff = allGames.Where(g => !settings.IsLauncherEnabled(g.Source)).ToList();
        List<CachedGame> scanned = allGames.Where(g => settings.IsLauncherEnabled(g.Source)).ToList();

        allGames = cache.Merge(scanned, found)
            .Concat(switchedOff)
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        TrySave();

        Debug.WriteLine($"[LibraryLoader] Scan found {found.Count} games in {timer.ElapsedMilliseconds} ms");
        GamesChanged?.Invoke();
    }

    // Downloads covers for games that still don't have one (skipped if there's no API key).
    private async Task FillMissingArtAsync()
    {
        if (string.IsNullOrWhiteSpace(settings.SteamGridDbApiKey))
        {
            Debug.WriteLine("[LibraryLoader] No SteamGridDB API key in settings.json, skipping art");
            return;
        }

        // Only for games from launchers that are on; those get art if their launcher is switched back on.
        // Games the user hid are included, so they show up in Settings > Games with a cover.
        using var art = new SteamGridDbService(settings.SteamGridDbApiKey);
        int added = await art.FillMissingArtAsync(GamesIncludingHidden);

        Debug.WriteLine($"[LibraryLoader] SteamGridDB added art for {added} games");
        if (added > 0)
        {
            TrySave();
            GamesChanged?.Invoke();
        }
    }

    // ---- Edits from Settings > Games. Saved right away, and kept across rescans. ----

    public void SetHidden(CachedGame game, bool hidden)
    {
        game.IsHidden = hidden;
        TrySave();
        GamesChanged?.Invoke();
    }

    // Uses an image from the PC as the game's cover. The image is copied into the art folder,
    // so moving or deleting the original later doesn't break the cover.
    // Returns false if it couldn't be copied.
    public bool SetCustomArt(CachedGame game, string imageFile)
    {
        string extension = Path.GetExtension(imageFile).ToLowerInvariant();
        string newPath = Path.Combine(SteamGridDbService.ArtFolder,
            $"{SteamGridDbService.FileNameFor(game)}_Custom{extension}");

        try
        {
            Directory.CreateDirectory(SteamGridDbService.ArtFolder);

            // Picking the custom cover that's already in use: nothing to copy.
            if (!SamePath(imageFile, newPath))
                File.Copy(imageFile, newPath, overwrite: true);

            // An older custom cover of another file type (.png -> .jpg) would be left behind otherwise.
            if (game.CustomArtPath != null && !SamePath(game.CustomArtPath, newPath))
                DeleteArtFile(game.CustomArtPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[LibraryLoader] Couldn't copy cover {imageFile}: {ex.Message}");
            return false;
        }

        game.CustomArtPath = newPath;
        TrySave();
        GamesChanged?.Invoke();
        return true;
    }

    // Goes back to the automatic cover (Steam's cache or SteamGridDB).
    public void ResetArt(CachedGame game)
    {
        if (game.CustomArtPath != null)
            DeleteArtFile(game.CustomArtPath);

        game.CustomArtPath = null;
        TrySave();
        GamesChanged?.Invoke();
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    // Deletes a cover image, but only if it's in the app's own art folder: games.json could have
    // been edited by hand, and the app should never delete a file somewhere else on the PC.
    private static void DeleteArtFile(string path)
    {
        try
        {
            string artFolder = Path.GetFullPath(SteamGridDbService.ArtFolder) + Path.DirectorySeparatorChar;
            if (Path.GetFullPath(path).StartsWith(artFolder, StringComparison.OrdinalIgnoreCase))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[LibraryLoader] Couldn't delete {path}: {ex.Message}");
        }
    }

    // Saves games.json. A failed save is logged, not thrown: the list on screen is still right,
    // and it'll be saved again after the next scan.
    private void TrySave()
    {
        try
        {
            cache.Save(allGames); // everything, including hidden games, so nothing is lost
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[LibraryLoader] Couldn't save games.json: {ex.Message}");
        }
    }
}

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

    // Every game in games.json, including ones from launchers that are switched off in settings.
    // Those are kept (with their art) so switching a launcher back on brings them straight back.
    private List<CachedGame> allGames = [];

    // The games to show: alphabetical, without games from launchers switched off in settings.
    public List<CachedGame> Games => allGames.Where(g => settings.IsLauncherEnabled(g.Source)).ToList();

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

    // Step 2: scans for changes and fills in missing art. Safe to call while one is already
    // running (e.g. Rescan pressed during the startup scan) – the second call is just ignored.
    public async Task RefreshAsync()
    {
        if (refreshing)
            return;
        refreshing = true;

        try
        {
            await RescanAsync();
            await FillMissingArtAsync();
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

        // Only for games that are shown; hidden ones get art if their launcher is switched back on.
        using var art = new SteamGridDbService(settings.SteamGridDbApiKey);
        int added = await art.FillMissingArtAsync(Games);

        Debug.WriteLine($"[LibraryLoader] SteamGridDB added art for {added} games");
        if (added > 0)
        {
            TrySave();
            GamesChanged?.Invoke();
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

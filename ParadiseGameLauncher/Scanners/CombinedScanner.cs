using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace ParadiseGameLauncher;


// The main scanner: runs every launcher's scanner and combines all their games into one list.
// If one launcher fails (not installed, broken files, etc.), it's skipped and the rest still run.
public class CombinedScanner
{
    // Runs all the launcher scanners.
    private readonly List<GameLibraryInterface> libraries =
    [
        new SteamLibrary(),
        new EpicLibrary(),
        new GogLibrary(),
        new UbisoftLibrary(),
        new MicrosoftLibrary(),
    ];

    private readonly AppSettings settings;

    // Settings decide which launchers get scanned (ScanLaunchers in settings.json),
    // and where the Manual shortcut folder is.
    public CombinedScanner(AppSettings settings)
    {
        this.settings = settings;

        // Manual: shortcuts in the folder picked on the settings page (finds nothing if none is set).
        libraries.Add(new ManualLibrary(settings.ManualShortcutFolder));
    }

    // Runs every scanner at the same time on background threads
    // Call it with: var games = await scanner.ScanAllAsync();
    public async Task<List<GameInfoInterface>> ScanAllAsync()
    {
        // Start one background task per launcher that's turned on in settings.
        List<GameLibraryInterface> enabled = libraries
            .Where(library => settings.IsLauncherEnabled(library.Source))
            .ToList();

        // Wait for all of them. A scan that failed gives null.
        List<GameInfoInterface>?[] results = await Task.WhenAll(
            enabled.Select(library => Task.Run(() => ScanOne(library))));

        // The launchers whose scan worked (a failed scan says nothing about which games are installed).
        HashSet<GameSource> scanned = enabled
            .Where((library, i) => results[i] != null)
            .Select(library => library.Source)
            .ToHashSet();

        List<GameInfoInterface> games = results.SelectMany(found => found ?? []).ToList();

        // Shortcuts can open games in launchers that are switched off. Those launchers' games stay
        // hidden, but their records are still read (only when a shortcut needs them), so those
        // shortcuts get the real installed status instead of always counting as installed.
        List<GameLibraryInterface> neededForShortcuts = libraries
            .Where(library => !settings.IsLauncherEnabled(library.Source)
                && games.OfType<ManualGame>().Any(shortcut => shortcut.LinkedSource == library.Source))
            .ToList();

        List<GameInfoInterface>?[] checkResults = await Task.WhenAll(
            neededForShortcuts.Select(library => Task.Run(() => ScanOne(library))));

        List<GameInfoInterface> checkOnlyGames = checkResults.SelectMany(found => found ?? []).ToList();
        scanned.UnionWith(neededForShortcuts
            .Where((library, i) => checkResults[i] != null)
            .Select(library => library.Source));

        // Check the shortcuts against the launcher games: duplicates of shown launcher games are
        // left out, and shortcuts to uninstalled games are marked. Only shown games are returned.
        return ManualLibrary.MatchToLaunchers(games, checkOnlyGames, scanned);
    }

    // Runs one launcher's scanner. Any error is caught here so it can't stop the other launchers.
    // Returns null if the scan failed.
    private static List<GameInfoInterface>? ScanOne(GameLibraryInterface library)
    {
        try
        {
            List<GameInfoInterface> games = library.GetGames().ToList();
            Debug.WriteLine($"[GameScanner] {library.Source}: found {games.Count} games");
            return games;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GameScanner] {library.Source} failed: {ex.Message}");
            return null;
        }
    }
}

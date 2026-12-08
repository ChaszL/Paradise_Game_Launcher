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
        Task<List<GameInfoInterface>>[] scans = libraries
            .Where(library => settings.IsLauncherEnabled(library.Source))
            .Select(library => Task.Run(() => ScanOne(library)))
            .ToArray();

        // Wait for all of them, then put every launcher's games into one list.
        List<GameInfoInterface>[] results = await Task.WhenAll(scans);
        return results.SelectMany(games => games).ToList();
    }

    // Runs one launcher's scanner. Any error is caught here so it can't stop the other launchers.
    private static List<GameInfoInterface> ScanOne(GameLibraryInterface library)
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
            return [];
        }
    }
}

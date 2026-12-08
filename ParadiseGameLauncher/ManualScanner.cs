using System;
using System.Collections.Generic;
using System.IO;

namespace ParadiseGameLauncher;


// GameInfoInterface implementation for a single manually added game.
// What a manual game looks like in ParadiseGameLauncher.
public class ManualGame : GameInfoInterface
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public GameSource Source => GameSource.Manual;
    public required string GameLaunchPath { get; init; }
    public string? ArtPath { get; init; }
    public bool IsInstalled { get; init; }
}


// GameLibraryInterface implementation for manually added games.
// Optional: the user picks a folder of shortcuts, and every shortcut in it becomes a game.
// The shortcut file itself is used as the launch path, so Windows opens it exactly
// like double-clicking it (works for .exe shortcuts, steam:// links, anything).
public class ManualLibrary : GameLibraryInterface
{
    // Shortcut types to pick up: normal Windows shortcuts and internet/launcher shortcuts.
    private static readonly string[] ShortcutPatterns = ["*.lnk", "*.url"];

    private readonly string? shortcutFolder;

    // shortcutFolder can be null or empty if the user hasn't set one up; then no games are returned.
    public ManualLibrary(string? shortcutFolder)
    {
        this.shortcutFolder = shortcutFolder;
    }

    public GameSource Source => GameSource.Manual;

    public IEnumerable<GameInfoInterface> GetGames()
    {
        var games = new List<GameInfoInterface>();

        if (string.IsNullOrWhiteSpace(shortcutFolder) || !Directory.Exists(shortcutFolder))
            return games; // feature not set up, or the folder was moved/deleted

        foreach (string pattern in ShortcutPatterns)
        {
            foreach (string shortcut in Directory.EnumerateFiles(shortcutFolder, pattern))
            {
                games.Add(new ManualGame
                {
                    // The shortcut's full path is unique, so it works as the ID.
                    Id = shortcut,
                    // "Hollow Knight.lnk" -> "Hollow Knight"
                    Title = Path.GetFileNameWithoutExtension(shortcut),
                    GameLaunchPath = shortcut,
                    ArtPath = null,
                    IsInstalled = true, // it was just found on disk
                });
            }
        }

        return games;
    }
}

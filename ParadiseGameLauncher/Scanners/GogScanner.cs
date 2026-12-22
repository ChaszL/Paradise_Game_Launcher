using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace ParadiseGameLauncher;


// GameInfoInterface implementation for a single GOG game.
// What a GOG game looks like in ParadiseGameLauncher.
public class GogGame : GameInfoInterface
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public GameSource Source => GameSource.Gog;
    public required string GameLaunchPath { get; init; }
    public string? ArtPath { get; init; }
    public bool IsInstalled { get; init; }
}


// GameLibraryInterface implementation for GOG.
// Scans the computer for installed GOG games and returns them as GameInfoInterface objects.
public class GogLibrary : GameLibraryInterface
{
    public GameSource Source => GameSource.Gog;

    // Scans the computer for installed GOG games. GOG writes one registry key per installed game under
    public IEnumerable<GameInfoInterface> GetGames()
    {
        var games = new List<GameInfoInterface>();

        // GOG writes to the 32-bit part of the registry (WOW6432Node), so open that view.
        using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using RegistryKey? gamesKey = baseKey.OpenSubKey(@"SOFTWARE\GOG.com\Games");
        if (gamesKey == null)
            return games; // GOG isn't installed, or no games are

        foreach (string gameId in gamesKey.GetSubKeyNames())
        {
            using RegistryKey? gameKey = gamesKey.OpenSubKey(gameId);
            if (gameKey == null)
                continue;

            GogGame? game = ReadGame(gameKey, gameId);
            if (game != null)
                games.Add(game);
        }

        return games;
    }

    // Reads one game's registry key and turns it into a GogGame.
    private static GogGame? ReadGame(RegistryKey gameKey, string gameId)
    {
        string? title = gameKey.GetValue("gameName") as string;
        string? installFolder = gameKey.GetValue("path") as string;
        string? exe = gameKey.GetValue("exe") as string;
        string? dependsOn = gameKey.GetValue("dependsOn") as string;

        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(exe))
            return null;

        // DLC has its own key too, with "dependsOn" pointing at the main game, so skip it.
        if (!string.IsNullOrWhiteSpace(dependsOn))
            return null;

        return new GogGame
        {
            Id = gameId,
            Title = title,
            // GOG games are DRM-free, so the .exe can be started directly without GOG Galaxy.
            GameLaunchPath = exe,
            ArtPath = null,
            IsInstalled = File.Exists(exe) && installFolder != null && Directory.Exists(installFolder),
        };
    }
}

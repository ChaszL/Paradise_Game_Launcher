using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace ParadiseGameLauncher;


// GameInfoInterface implementation for a single Ubisoft Connect game.
// What a Ubisoft game looks like in ParadiseGameLauncher.
public class UbisoftGame : GameInfoInterface
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public GameSource Source => GameSource.Ubisoft;
    public required string GameLaunchPath { get; init; }
    public string? ArtPath { get; init; }
    public bool IsInstalled { get; init; }
}


// GameLibraryInterface implementation for Ubisoft Connect.
// Scans the computer for installed Ubisoft games and returns them as GameInfoInterface objects.
public class UbisoftLibrary : GameLibraryInterface
{
    private const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public GameSource Source => GameSource.Ubisoft;

    // Scans the computer for installed Ubisoft games and returns them as GameInfoInterface objects.
    public IEnumerable<GameInfoInterface> GetGames()
    {
        var games = new List<GameInfoInterface>();

        // Ubisoft writes to the 32-bit part of the registry (WOW6432Node), so open that view.
        using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using RegistryKey? installsKey = baseKey.OpenSubKey(@"SOFTWARE\Ubisoft\Launcher\Installs");
        if (installsKey == null)
            return games; // Ubisoft Connect isn't installed, or no games are

        foreach (string gameId in installsKey.GetSubKeyNames())
        {
            using RegistryKey? gameKey = installsKey.OpenSubKey(gameId);
            if (gameKey?.GetValue("InstallDir") is not string installDir || string.IsNullOrWhiteSpace(installDir))
                continue;

            // InstallDir uses forward slashes and a trailing slash, so tidy it up.
            installDir = Path.GetFullPath(installDir).TrimEnd('\\');

            games.Add(new UbisoftGame
            {
                Id = gameId,
                Title = FindTitle(baseKey, gameId) ?? Path.GetFileName(installDir),
                // Asks Ubisoft Connect to start the game (it's needed for login/DRM).
                GameLaunchPath = $"uplay://launch/{gameId}/0",
                ArtPath = null,
                IsInstalled = Directory.Exists(installDir),
            });
        }

        return games;
    }

    // Looks up the game's display name in Windows' installed-programs list.
    // Returns null if it isn't there; the caller then falls back to the folder name.
    private static string? FindTitle(RegistryKey baseKey, string gameId)
    {
        using RegistryKey? uninstallKey = baseKey.OpenSubKey($@"{UninstallPath}\Uplay Install {gameId}");
        string? name = uninstallKey?.GetValue("DisplayName") as string;
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }
}

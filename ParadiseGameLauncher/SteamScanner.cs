using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ParadiseGameLauncher;

// GameInfoInterface implementation for a single Steam game.
// What a Steam game looks like in ParadiseGameLauncher.
public class SteamGame : GameInfoInterface
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public GameSource Source => GameSource.Steam;
    public required string GameLaunchPath { get; init; }
    public string? ArtPath { get; init; }
    public bool IsInstalled { get; init; }
}

// GameLibraryInterface implementation for Steam.
// Scans the computer for installed Steam games and returns them as GameInfoInterface objects.
public class SteamLibrary : GameLibraryInterface
{
    // App IDs on Steam that aren't real games.
    private static readonly HashSet<string> IgnoredAppIds =
    [
        "228980", // Steamworks Common Redistributables
        "431960", // Wallpaper Engine
    ];

    // Matches a "key"  "value" line in Steam's .vdf/.acf files. 
    private static readonly Regex KeyValueRegex = new(@"""(\w+)""\s+""([^""]*)""");

    public GameSource Source => GameSource.Steam;

    // Scans computer to see if steam exist or not. if it does not, return an empty list.
    // if it does, find all the game library and steam app folders, and in each folder, find all manifiest files,
    // read them, and return a list of GameInfoInterface objects for each game found.
    public IEnumerable<GameInfoInterface> GetGames()
    {
        var games = new List<GameInfoInterface>();

        string? steamPath = FindSteamPath();
        if (steamPath == null)
            return games; // Steam isn't installed

        foreach (string library in FindLibraryFolders(steamPath))
        {
            string steamApps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamApps))
                continue;

            foreach (string manifestFile in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
            {
                SteamGame? game = ReadManifest(manifestFile, steamPath);
                if (game != null)
                    games.Add(game);
            }
        }

        return games;
    }

    // Method to find if and where Steam is installed, using the registry.
    private static string? FindSteamPath()
    {
        string? path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                    ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;

        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            return null;

        // SteamPath uses forward slashes (c:/program files (x86)/steam), so tidy it up.
        return Path.GetFullPath(path);
    }

    // Method to find every Steam library folder even across different drives.
    private static List<string> FindLibraryFolders(string steamPath)
    {
        var folders = new List<string> { steamPath };

        string vdfFile = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdfFile))
            return folders;

        foreach (Match match in KeyValueRegex.Matches(File.ReadAllText(vdfFile)))
        {
            if (match.Groups[1].Value != "path")
                continue;

            // Paths are stored with doubled backslashes: "D:\\SteamLibrary"
            string folder = Path.GetFullPath(match.Groups[2].Value.Replace(@"\\", @"\"));

            if (!folders.Contains(folder, StringComparer.OrdinalIgnoreCase))
                folders.Add(folder);
        }

        return folders;
    }

    // Method to read one appmanifest_<appid>.acf file and turn it into a SteamGame.
    private static SteamGame? ReadManifest(string manifestFile, string steamPath)
    {
        Dictionary<string, string> values;
        try
        {
            values = ParseKeyValues(File.ReadAllText(manifestFile));
        }
        catch (IOException)
        {
            return null; // file is locked or unreadable (Steam may be updating it)
        }

        if (!values.TryGetValue("appid", out string? appId) ||
            !values.TryGetValue("name", out string? name) ||
            IgnoredAppIds.Contains(appId))
        {
            return null;
        }

        // StateFlags is a set of bit flags; 4 means "fully installed".
        bool isInstalled = values.TryGetValue("StateFlags", out string? flags)
                        && int.TryParse(flags, out int stateFlags)
                        && (stateFlags & 4) != 0;

        return new SteamGame
        {
            Id = appId,
            Title = name,
            GameLaunchPath = $"steam://rungameid/{appId}",
            ArtPath = FindArt(steamPath, appId),
            IsInstalled = isInstalled,
        };
    }

    // Finds the game's cover art in Steam's local cache, if it has been downloaded.
    private static string? FindArt(string steamPath, string appId)
    {
        string cacheFolder = Path.Combine(steamPath, "appcache", "librarycache");

        // Older Steam versions: librarycache\<appid>_library_600x900.jpg
        string oldStyle = Path.Combine(cacheFolder, $"{appId}_library_600x900.jpg");
        if (File.Exists(oldStyle))
            return oldStyle;

        // Newer Steam versions: librarycache\<appid>\...\library_600x900.jpg
        string newStyleFolder = Path.Combine(cacheFolder, appId);
        if (Directory.Exists(newStyleFolder))
        {
            return Directory
                .EnumerateFiles(newStyleFolder, "library_600x900*.jpg", SearchOption.AllDirectories)
                .FirstOrDefault();
        }

        return null;
    }

    // Reads every "key" "value" pair in the file. The first time a key
    // appears wins, which keeps the top-level appid/name/StateFlags values.
    private static Dictionary<string, string> ParseKeyValues(string text)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in KeyValueRegex.Matches(text))
            values.TryAdd(match.Groups[1].Value, match.Groups[2].Value);
        return values;
    }
}

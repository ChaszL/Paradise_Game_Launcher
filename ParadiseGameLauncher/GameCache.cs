using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ParadiseGameLauncher;


// GameInfoInterface implementation used only for saving/loading games.json.
public class CachedGame : GameInfoInterface
{
    public required string Id { get; set; }
    public required string Title { get; set; }
    public GameSource Source { get; set; }
    public required string GameLaunchPath { get; set; }
    public string? ArtPath { get; set; }
    public bool IsInstalled { get; set; }

    // Set by the user in Settings. Kept across rescans.
    public bool IsHidden { get; set; }
    public string? CustomArtPath { get; set; }
    [JsonIgnore]
    
    public string? CoverPath => CustomArtPath != null && File.Exists(CustomArtPath) ? CustomArtPath : ArtPath;

    // Copies any game (SteamGame, EpicGame, ...) into a CachedGame.
    public static CachedGame From(GameInfoInterface game) => new()
    {
        Id = game.Id,
        Title = game.Title,
        Source = game.Source,
        GameLaunchPath = game.GameLaunchPath,
        ArtPath = game.ArtPath,
        IsInstalled = game.IsInstalled,
    };
}


// Saves the game list to games.json and loads it back, so the app can show games instantly
// at startup. Also merges fresh scan results into what was saved.
public class GameCache
{
    public static readonly string AppDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ParadiseGameLauncher");

    private static readonly string CacheFile = Path.Combine(AppDataFolder, "games.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,                           
        Converters = { new JsonStringEnumConverter() }, 
    };

    // Reads games.json. Returns an empty list if it doesn't exist yet or is broken.
    public List<CachedGame> Load()
    {
        if (!File.Exists(CacheFile))
            return [];

        try
        {
            string json = File.ReadAllText(CacheFile);
            return JsonSerializer.Deserialize<List<CachedGame>>(json, JsonOptions) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[GameCache] Couldn't read {CacheFile}: {ex.Message}");
            return []; // a fresh scan will rebuild it
        }
    }

    // Writes the game list to games.json.
    public void Save(IEnumerable<GameInfoInterface> games)
    {
        Directory.CreateDirectory(AppDataFolder);

        // CachedGames are saved as they are, so the user's edits (hidden, custom cover) aren't lost.
        List<CachedGame> toSave = games.Select(g => g as CachedGame ?? CachedGame.From(g)).ToList();
        string json = JsonSerializer.Serialize(toSave, JsonOptions);

        // Write to a temp file first, then swap it in. If the app closes mid-write,
        // the old games.json is still intact instead of half-written.
        string tempFile = CacheFile + ".tmp";
        File.WriteAllText(tempFile, json);
        File.Move(tempFile, CacheFile, overwrite: true);
    }

    // Combines what was saved last time with what a new scan just found:
    //   - new games are added
    //   - games found again are updated (title, launch path, installed) but keep their saved art
    //     and the user's edits (hidden, custom cover)
    //   - games not found this time are kept, marked as not installed (except shortcut games, see below)
    public List<CachedGame> Merge(IEnumerable<CachedGame> cached, IEnumerable<GameInfoInterface> found)
    {
        // Same Id can exist in two launchers, so the key is Source + Id.
        var result = new Dictionary<string, CachedGame>();
        var foundKeys = new HashSet<string>();

        foreach (CachedGame game in cached)
        {
            game.IsInstalled = false;
            result[KeyFor(game)] = game;
        }

        foreach (GameInfoInterface game in found)
        {
            CachedGame fresh = CachedGame.From(game);

            if (result.TryGetValue(KeyFor(game), out CachedGame? old))
            {
                // Keep art that's already been found/downloaded, as long as the file still exists.
                if (old.ArtPath != null && File.Exists(old.ArtPath))
                    fresh.ArtPath = old.ArtPath;

                fresh.IsHidden = old.IsHidden;
                fresh.CustomArtPath = old.CustomArtPath;
            }

            result[KeyFor(game)] = fresh;
            foundKeys.Add(KeyFor(game));
        }

        // Shortcut games are read again from the folder on every scan. One that wasn't found this time
        // had its shortcut deleted, or is now a duplicate of a launcher game (see
        // ManualLibrary.MatchToLaunchers), so it's dropped instead of kept as not installed.
        return result.Values
            .Where(g => g.Source != GameSource.Manual || foundKeys.Contains(KeyFor(g)))
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string KeyFor(GameInfoInterface game) => $"{game.Source}:{game.Id}";
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ParadiseGameLauncher;


// One entry in recent.json. Only stores which game it was and when it was played;
public class RecentGame
{
    public GameSource Source { get; set; }
    public required string Id { get; set; } 
    public DateTime LastPlayed { get; set; }
}


// Remembers the most recently launched games in recent.json, newest first,
// so the app can show a "Recently played" row.
public class RecentlyPlayed
{
    // How many games to remember.
    // The row doesn't scroll, so it only shows as many as fit across the window.
    // 15 fills a full-width 1920px window at the Small size; narrower windows just show fewer.
    public const int MaxGames = 15;

    private static readonly string RecentFile = Path.Combine(GameCache.AppDataFolder, "recent.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    // Reads recent.json, newest first. Returns an empty list if it doesn't exist yet or is broken.
    public List<RecentGame> Load()
    {
        if (!File.Exists(RecentFile))
            return [];

        try
        {
            string json = File.ReadAllText(RecentFile);
            return JsonSerializer.Deserialize<List<RecentGame>>(json, JsonOptions) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[RecentlyPlayed] Couldn't read {RecentFile}: {ex.Message}");
            return [];
        }
    }

    // Call after a game launches successfully. Puts it at the top of the list and keeps the newest games, and saves.
    public void Add(GameInfoInterface game)
    {
        List<RecentGame> recent = Load();

        recent.RemoveAll(r => r.Source == game.Source && r.Id == game.Id);
        recent.Insert(0, new RecentGame
        {
            Source = game.Source,
            Id = game.Id,
            LastPlayed = DateTime.Now,
        });

        if (recent.Count > MaxGames)
            recent.RemoveRange(MaxGames, recent.Count - MaxGames);

        try
        {
            Save(recent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not being able to save this should never stop a game from launching.
            Debug.WriteLine($"[RecentlyPlayed] Couldn't save {RecentFile}: {ex.Message}");
        }
    }

    // Turns the recent list into the actual games from the library, newest first.
    // Games that aren't in the library anymore are skipped.
    public List<CachedGame> GetRecentGames(IEnumerable<CachedGame> library)
    {
        // Same Source + Id key the game cache uses.
        Dictionary<string, CachedGame> byKey = library.ToDictionary(g => $"{g.Source}:{g.Id}");

        var result = new List<CachedGame>();
        foreach (RecentGame entry in Load())
        {
            if (byKey.TryGetValue($"{entry.Source}:{entry.Id}", out CachedGame? game))
                result.Add(game);
        }
        return result;
    }

    private static void Save(List<RecentGame> recent)
    {
        Directory.CreateDirectory(GameCache.AppDataFolder);

        // Temp file + swap, same as the game cache, so a crash mid-write can't break the file.
        string tempFile = RecentFile + ".tmp";
        File.WriteAllText(tempFile, JsonSerializer.Serialize(recent, JsonOptions));
        File.Move(tempFile, RecentFile, overwrite: true);
    }
}

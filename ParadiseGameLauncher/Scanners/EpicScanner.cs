using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Win32;

namespace ParadiseGameLauncher;


// GameInfoInterface implementation for a single Epic game.
// What a Epic game looks like in ParadiseGameLauncher.
public class EpicGame : GameInfoInterface
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public GameSource Source => GameSource.Epic;
    public required string GameLaunchPath { get; init; }
    public string? ArtPath { get; init; } 
    public bool IsInstalled { get; init; }
}


// GameLibraryInterface implementation for Epic.
// Scans the computer for installed Epic games and returns them as GameInfoInterface objects.
//
// Epic comes in two versions, and a PC can have either one (or both):
//   - Classic launcher (from epicgames.com): one .item file per game in
//     C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests
//   - New launcher (e.g. from the Microsoft Store, "eglv2"): installed per user, keeps
//     every install in one installations.jsonl file in %LOCALAPPDATA%\com.epicgames.eglv2
public class EpicLibrary : GameLibraryInterface
{
    public GameSource Source => GameSource.Epic;

    public IEnumerable<GameInfoInterface> GetGames()
    {
        // Keyed by AppName so a game known to both launchers shows up once.
        var games = new Dictionary<string, EpicGame>(StringComparer.OrdinalIgnoreCase);

        string? manifestsFolder = FindManifestsFolder();
        if (manifestsFolder != null)
        {
            foreach (string itemFile in Directory.EnumerateFiles(manifestsFolder, "*.item"))
            {
                EpicGame? game = ReadManifest(itemFile);
                if (game != null)
                    games[game.Id] = game;
            }
        }

        string? newLauncherFolder = FindNewLauncherFolder();
        if (newLauncherFolder != null)
        {
            foreach (EpicGame game in ReadInstallations(newLauncherFolder))
            {
                // If both launchers list it, keep the installed one.
                if (!games.TryGetValue(game.Id, out EpicGame? existing) || (!existing.IsInstalled && game.IsInstalled))
                    games[game.Id] = game;
            }
        }

        return games.Values.ToList();
    }

    // Method to find Epic's Manifests folder, using the registry if possible.
    private static string? FindManifestsFolder()
    {
        // The registry value points at "...\EpicGamesLauncher\Data\"
        if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher", "AppDataPath", null) is string dataPath)
        {
            string fromRegistry = Path.Combine(dataPath, "Manifests");
            if (Directory.Exists(fromRegistry))
                return fromRegistry;
        }

        // Default location: C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests
        string defaultPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");

        return Directory.Exists(defaultPath) ? defaultPath : null;
    }

    // Method to read one .item file and turn it into an EpicGame.
    private static EpicGame? ReadManifest(string itemFile)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(itemFile));
            JsonElement root = doc.RootElement;

            string? appName = GetString(root, "AppName");
            string? title = GetString(root, "DisplayName");
            string? catalogNamespace = GetString(root, "CatalogNamespace");
            string? catalogItemId = GetString(root, "CatalogItemId");
            string? mainGameAppName = GetString(root, "MainGameAppName");
            string? installLocation = GetString(root, "InstallLocation");

            if (appName == null || title == null || catalogNamespace == null || catalogItemId == null)
                return null;

            // DLC gets its own .item file too; it points at its parent game, so skip it.
            if (mainGameAppName != null && mainGameAppName != appName)
                return null;

            // Skip things that aren't games (e.g. Unreal Engine).
            if (!IsGame(root))
                return null;

            bool incomplete = root.TryGetProperty("bIsIncompleteInstall", out JsonElement inc)
                              && inc.ValueKind == JsonValueKind.True;
            bool isInstalled = !incomplete && installLocation != null && Directory.Exists(installLocation);

            return new EpicGame
            {
                Id = appName,
                Title = title,
                // Asks the Epic launcher to start the game (handles login, updates, overlay).
                GameLaunchPath = $"com.epicgames.launcher://apps/{catalogNamespace}%3A{catalogItemId}%3A{appName}?action=launch&silent=true",
                ArtPath = null,
                IsInstalled = isInstalled,
            };
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null; // unreadable or broken manifest, skip it
        }
    }

    // ---- New launcher (eglv2) ----

    // Method to find the new launcher's data folder. It registers it per user,
    // unlike the classic launcher, which registers for the whole machine.
    private static string? FindNewLauncherFolder()
    {
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Epic Games\EpicGamesLauncher", "AppDataPath", null) is string dataPath
            && File.Exists(Path.Combine(dataPath, "installations.jsonl")))
        {
            return dataPath;
        }

        // Default location: %LOCALAPPDATA%\com.epicgames.eglv2
        string defaultPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "com.epicgames.eglv2");

        return File.Exists(Path.Combine(defaultPath, "installations.jsonl")) ? defaultPath : null;
    }

    // Method to read installations.jsonl. It's a log: line 1 is a header, then each line is a
    // full snapshot of one install (keyed by installationId), and the newest line for an install wins.
    private static List<EpicGame> ReadInstallations(string dataFolder)
    {
        var latest = new Dictionary<string, (string Namespace, string ItemId, string AppName, string? Dir, bool Complete)>();

        foreach (string line in ReadLinesShared(Path.Combine(dataFolder, "installations.jsonl")))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            try
            {
                using JsonDocument doc = JsonDocument.Parse(line);
                JsonElement root = doc.RootElement;

                string? installationId = GetString(root, "installationId");
                string? catalogNamespace = GetString(root, "namespace");
                string? itemId = GetString(root, "itemId");
                string? appName = GetString(root, "artifactId");
                if (installationId == null || catalogNamespace == null || itemId == null || appName == null)
                    continue; // the header line, or something we don't understand

                // Only PC installs can be launched here.
                string? platform = GetString(root, "platform");
                if (platform != null && !platform.Equals("Windows", StringComparison.OrdinalIgnoreCase))
                    continue;

                bool complete = root.TryGetProperty("complete", out JsonElement c) && c.ValueKind == JsonValueKind.True;
                latest[installationId] = (catalogNamespace, itemId, appName, GetString(root, "dir"), complete);
            }
            catch (JsonException)
            {
                // A broken or half-written line (Epic may be writing to it right now), skip it.
            }
        }

        var games = new List<EpicGame>();
        if (latest.Count == 0)
            return games;

        Dictionary<string, string> titles = ReadCatalogTitles(dataFolder);

        foreach (var install in latest.Values)
        {
            bool isInstalled = install.Complete && install.Dir != null && Directory.Exists(install.Dir);

            games.Add(new EpicGame
            {
                Id = install.AppName,
                // The log has no display name, so look it up; the AppName is the fallback.
                Title = titles.GetValueOrDefault(install.ItemId) ?? install.AppName,
                GameLaunchPath = $"com.epicgames.launcher://apps/{install.Namespace}%3A{install.ItemId}%3A{install.AppName}?action=launch&silent=true",
                ArtPath = null,
                IsInstalled = isInstalled,
            });
        }

        return games;
    }

    // Method to build a catalog item id -> title map from the new launcher's caches.
    // Their exact layout isn't documented, so this looks for any JSON object that has an id
    // and a title, wherever it is in the file. Missing or unreadable caches just give fewer titles.
    private static Dictionary<string, string> ReadCatalogTitles(string dataFolder)
    {
        var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var cacheFiles = new List<string> { Path.Combine(dataFolder, "cache", "prod", "catalog-cache.json") };
        string accountsFolder = Path.Combine(dataFolder, "cache", "prod", "account");
        if (Directory.Exists(accountsFolder))
        {
            try { cacheFiles.AddRange(Directory.EnumerateFiles(accountsFolder, "library-cache.json", SearchOption.AllDirectories)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        foreach (string file in cacheFiles)
        {
            if (!File.Exists(file))
                continue;

            try
            {
                using JsonDocument doc = JsonDocument.Parse(string.Join("\n", ReadLinesShared(file)));
                CollectTitles(doc.RootElement, null, titles);
            }
            catch (JsonException) { }
        }

        return titles;
    }

    // Walks a JSON tree and records id -> title pairs. An object counts if it has a title and
    // either an id field, or sits under a property whose name is the id (e.g. { "<itemId>": { "title": ... } }).
    private static void CollectTitles(JsonElement element, string? propertyName, Dictionary<string, string> titles)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            string? title = GetString(element, "title") ?? GetString(element, "displayName") ?? GetString(element, "DisplayName");
            if (title != null)
            {
                string? id = GetString(element, "id") ?? GetString(element, "itemId") ?? GetString(element, "catalogItemId") ?? propertyName;
                if (id != null)
                    titles.TryAdd(id, title);
            }

            foreach (JsonProperty property in element.EnumerateObject())
                CollectTitles(property.Value, property.Name, titles);
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
                CollectTitles(item, null, titles);
        }
    }

    // Reads a file's lines even while the Epic launcher has it open for writing.
    private static List<string> ReadLinesShared(string path)
    {
        var lines = new List<string>();
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            string? line;
            while ((line = reader.ReadLine()) != null)
                lines.Add(line);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Can't read it, so no games from this file.
        }
        return lines;
    }

    // Epic tags each app with categories; real games include "games".
    private static bool IsGame(JsonElement root)
    {
        if (!root.TryGetProperty("AppCategories", out JsonElement categories) ||
            categories.ValueKind != JsonValueKind.Array)
        {
            return true; // no category info, so assume it's a game
        }

        return categories.EnumerateArray()
            .Any(c => c.ValueKind == JsonValueKind.String && c.GetString() == "games");
    }

    // Reads a text property, or null if it's missing or empty.
    private static string? GetString(JsonElement root, string name)
    {
        if (root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String)
        {
            string? text = value.GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        return null;
    }
}

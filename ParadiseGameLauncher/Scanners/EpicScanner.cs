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
public class EpicLibrary : GameLibraryInterface
{
    public GameSource Source => GameSource.Epic;

    public IEnumerable<GameInfoInterface> GetGames()
    {
        var games = new List<GameInfoInterface>();

        string? manifestsFolder = FindManifestsFolder();
        if (manifestsFolder == null)
            return games; // Epic isn't installed

        foreach (string itemFile in Directory.EnumerateFiles(manifestsFolder, "*.item"))
        {
            EpicGame? game = ReadManifest(itemFile);
            if (game != null)
                games.Add(game);
        }

        return games;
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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace ParadiseGameLauncher;

// The kinds of art SteamGridDB has. Only Grid is used right now; Hero is ready for the hover banner.
public enum ArtType
{Grid, Hero,}


// Downloads cover art from SteamGridDB for games that don't have any, and caches it on disk.
public sealed class SteamGridDbService : IDisposable
{
    private const string ApiBase = "https://www.steamgriddb.com/api/v2/";

    // Uses the folder where gameinformationinterface data is stored to store downloaded art.
    public static readonly string ArtFolder = Path.Combine(GameCache.AppDataFolder, "art");

    // HttpClient to be reused for multiple requests.
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly string apiKey;

    // Set if SteamGridDB says the API key is wrong, so we stop asking for the rest of this run.
    private bool apiKeyRejected;

    // Rate limit: at most ~5 API requests per second (one every 200 ms).
    private static readonly TimeSpan MinTimeBetweenRequests = TimeSpan.FromMilliseconds(200);
    private DateTime lastRequestTime = DateTime.MinValue;

    public SteamGridDbService(string apiKey)
    {
        this.apiKey = apiKey;
    }

    // Goes through the games and downloads a cover for every one that doesn't have one.
    // Sets each game's ArtPath, so saving the cache afterwards remembers it.
    // Returns how many covers were added.
    public async Task<int> FillMissingArtAsync(IEnumerable<CachedGame> games)
    {
        int added = 0;

        // One game at a time, to stay well under SteamGridDB's request limits.
        foreach (CachedGame game in games)
        {
            if (game.CoverPath != null && File.Exists(game.CoverPath))
                continue; // already has art (e.g. from Steam's own cache, or the user's own image)

            if (apiKeyRejected)
                break;

            string? path = await GetArtAsync(game, ArtType.Grid);
            if (path != null)
            {
                game.ArtPath = path;
                added++;
            }
        }

        return added;
    }

    // Gets one piece of art for one game: from the art folder if it's already downloaded,
    // otherwise from SteamGridDB. Returns the image's file path, or null if there isn't any.
    public async Task<string?> GetArtAsync(GameInfoInterface game, ArtType type = ArtType.Grid)
    {
        string baseName = $"{FileNameFor(game)}_{type}";

        string? existing = FindDownloaded(baseName);
        if (existing != null)
            return existing;

        if (apiKeyRejected)
            return null;

        try
        {
            string? imageUrl = await FindImageUrlAsync(game, type);
            if (imageUrl == null)
                return null;

            return await DownloadAsync(imageUrl, baseName);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException
                                      or JsonException or UnauthorizedAccessException)
        {
            // Network problem, rate limit, bad key, etc. Logged and retried next run.
            Debug.WriteLine($"[SteamGridDB] {game.Title}: {ex.Message}");
            return null;
        }
    }

    // Finds the URL of the best image for the game, or null if SteamGridDB doesn't have one.
    private async Task<string?> FindImageUrlAsync(GameInfoInterface game, ArtType type)
    {
        string endpoint = type == ArtType.Grid ? "grids" : "heroes";

        // Static images only (no animated ones), and no NSFW or joke art.
        string filters = type == ArtType.Grid
            ? "dimensions=600x900&types=static&nsfw=false&humor=false"
            : "types=static&nsfw=false&humor=false";

        string lookup;
        if (game.Source == GameSource.Steam)
        {
            // Steam games can be looked up exactly by their app ID.
            lookup = $"steam/{Uri.EscapeDataString(game.Id)}";
        }
        else
        {
            // Everything else has to be found by searching for the title first.
            int? steamGridId = await SearchGameIdAsync(game.Title);
            if (steamGridId == null)
                return null;
            lookup = $"game/{steamGridId}";
        }

        JsonElement? data = await GetDataAsync($"{endpoint}/{lookup}?{filters}");
        if (data is not { ValueKind: JsonValueKind.Array } images || images.GetArrayLength() == 0)
            return null;

        // SteamGridDB lists the highest-rated image first.
        return images[0].TryGetProperty("url", out JsonElement url) ? url.GetString() : null;
    }

    // Searches SteamGridDB by title and returns its ID for the best match.
    private async Task<int?> SearchGameIdAsync(string title)
    {
        JsonElement? data = await GetDataAsync($"search/autocomplete/{Uri.EscapeDataString(title)}");
        if (data is { ValueKind: JsonValueKind.Array } results &&
            results.GetArrayLength() > 0 &&
            results[0].TryGetProperty("id", out JsonElement id))
        {
            return id.GetInt32();
        }
        return null;
    }

    // Calls the SteamGridDB API. Returns the "data" part of the reply,
    // or null if SteamGridDB has nothing for it. Throws for real errors.
    private async Task<JsonElement?> GetDataAsync(string path)
    {
        // Wait if the last request was less than 200 ms ago.
        TimeSpan sinceLast = DateTime.UtcNow - lastRequestTime;
        if (sinceLast < MinTimeBetweenRequests)
            await Task.Delay(MinTimeBetweenRequests - sinceLast);
        lastRequestTime = DateTime.UtcNow;

        // The key is attached to each request (not shared), so it's safe if calls overlap.
        using var request = new HttpRequestMessage(HttpMethod.Get, ApiBase + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using HttpResponseMessage response = await http.SendAsync(request);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null; // SteamGridDB doesn't know this game

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            apiKeyRejected = true;
            Debug.WriteLine("[SteamGridDB] The API key was rejected. Check it in settings.");
        }

        // 401 bad key, 429 too many requests, 5xx server down, ... -> error, not a miss.
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        JsonElement root = doc.RootElement;

        if (!root.TryGetProperty("success", out JsonElement success) || success.ValueKind != JsonValueKind.True)
            return null;

        // Clone, because the document is thrown away when this method ends.
        return root.TryGetProperty("data", out JsonElement data) ? data.Clone() : null;
    }

    // Downloads the image into the art folder and returns its path.
    private async Task<string> DownloadAsync(string imageUrl, string baseName)
    {
        Directory.CreateDirectory(ArtFolder);

        // Keep the real file type (.png, .jpg, ...) instead of assuming .jpg.
        string extension = Path.GetExtension(new Uri(imageUrl).AbsolutePath);
        if (string.IsNullOrEmpty(extension))
            extension = ".jpg";

        string path = Path.Combine(ArtFolder, baseName + extension);

        // Download to a temp file first, so a failed download never leaves half an image behind.
        string tempFile = path + ".tmp";
        byte[] bytes = await http.GetByteArrayAsync(imageUrl);
        await File.WriteAllBytesAsync(tempFile, bytes);
        File.Move(tempFile, path, overwrite: true);

        return path;
    }

    // Looks for an already downloaded image, whatever its file type.
    private static string? FindDownloaded(string baseName)
    {
        if (!Directory.Exists(ArtFolder))
            return null;

        return Directory.EnumerateFiles(ArtFolder, baseName + ".*")
            .FirstOrDefault(file => !file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
    }

    // A file-name-safe name for the game, e.g. "Steam_949230".
    // Ids that can't be used in a file name (like a Manual game's shortcut path) are turned
    // into a short code that's always the same for the same Id.
    // Also used by LibraryLoader to name the user's own cover images.
    internal static string FileNameFor(GameInfoInterface game)
    {
        string id = game.Id;
        if (id.Length > 64 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..16];

        return $"{game.Source}_{id}";
    }

    public void Dispose() => http.Dispose();
}

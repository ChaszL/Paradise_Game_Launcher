using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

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
    // Settable: MatchToLaunchers marks it not installed once the launchers have been scanned.
    public bool IsInstalled { get; set; }

    // The launcher game this shortcut opens, if the shortcut says so
    // (e.g. Steam + "381210" from steam://rungameid/381210). Null for shortcuts to a file.
    public GameSource? LinkedSource { get; init; }
    public string? LinkedId { get; init; }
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
                ShortcutTarget target = ReadShortcut(shortcut);

                games.Add(new ManualGame
                {
                    // The shortcut's full path is unique, so it works as the ID.
                    Id = shortcut,
                    // "Hollow Knight.lnk" -> "Hollow Knight"
                    Title = Path.GetFileNameWithoutExtension(shortcut),
                    GameLaunchPath = shortcut,
                    ArtPath = null,
                    // Shortcuts to a launcher game are checked later, in MatchToLaunchers.
                    IsInstalled = target.FilePath == null || IsFileInstalled(target.FilePath),
                    LinkedSource = target.Source,
                    LinkedId = target.LauncherId,
                });
            }
        }

        return games;
    }

    // Runs after every launcher has been scanned (see CombinedScanner). For each shortcut:
    //   - its game was also found through a shown launcher -> the shortcut is left out, so the game isn't
    //     shown twice (the launcher's copy has the cover art and the real installed status)
    //   - it opens a game in a switched-off launcher (checkOnlyGames) -> the shortcut stays, with that
    //     launcher's installed status
    //   - it opens a game in a launcher that was scanned, but that launcher doesn't have it -> not installed
    // games = what the shown launchers (and the shortcuts) found; only these are returned.
    // checkOnlyGames = games of switched-off launchers, read only to check shortcuts against.
    // scannedLaunchers = the launchers whose scan worked; for the others nothing is known, so nothing changes.
    public static List<GameInfoInterface> MatchToLaunchers(List<GameInfoInterface> games,
        List<GameInfoInterface> checkOnlyGames, IReadOnlySet<GameSource> scannedLaunchers)
    {
        List<GameInfoInterface> launcherGames = games.Where(g => g.Source != GameSource.Manual).ToList();
        var result = new List<GameInfoInterface>(launcherGames);

        foreach (ManualGame shortcut in games.OfType<ManualGame>())
        {
            if (launcherGames.Any(game => IsSameGame(shortcut, game)))
                continue;

            if (shortcut.LinkedSource is GameSource source && scannedLaunchers.Contains(source))
            {
                // Matched by launcher ID only: a shortcut to a file keeps its own (direct) file check.
                GameInfoInterface? linked = checkOnlyGames.FirstOrDefault(game => IsSameGame(shortcut, game));
                shortcut.IsInstalled = linked?.IsInstalled ?? false;
            }

            result.Add(shortcut);
        }

        return result;
    }

    // Shortcuts that name their launcher game are matched by its ID; the rest by name.
    private static bool IsSameGame(ManualGame shortcut, GameInfoInterface game)
    {
        if (shortcut.LinkedSource != null)
        {
            return shortcut.LinkedSource == game.Source
                && (string.Equals(shortcut.LinkedId, game.Id, StringComparison.OrdinalIgnoreCase)
                    // Xbox shortcuts use the Store ID instead of the package name.
                    || (game is MicrosoftGame xboxGame
                        && string.Equals(shortcut.LinkedId, xboxGame.StoreId, StringComparison.OrdinalIgnoreCase)));
        }

        string name = SimpleName(shortcut.Title);
        return name.Length > 0 && name == SimpleName(game.Title);
    }

    // "ARK: Survival Ascended" and "ARK Survival Ascended" -> "arksurvivalascended"
    private static string SimpleName(string title) =>
        new string(title.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    // Shortcut to a file: if the game's folder is gone, or the folder is there but the file isn't
    // (a leftover folder), the game isn't installed.
    private static bool IsFileInstalled(string path)
    {
        string? gameFolder = Path.GetDirectoryName(path);
        if (gameFolder == null || !Directory.Exists(gameFolder))
            return false;

        return File.Exists(path);
    }

    // What a shortcut opens: a file (FilePath), a launcher game (Source + LauncherId), or neither.
    private record ShortcutTarget(string? FilePath = null, GameSource? Source = null, string? LauncherId = null);

    private static ShortcutTarget ReadShortcut(string shortcut)
    {
        try
        {
            if (shortcut.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                return ReadLnk(shortcut);

            // .url files are text: the line "URL=..." says what they open.
            string? url = File.ReadLines(shortcut)
                .FirstOrDefault(line => line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase));
            return FromLink(url?[4..]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                      or System.Runtime.InteropServices.COMException
                                      or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return new ShortcutTarget(); // unreadable: can't check it, so it counts as installed
        }
    }

    private static ShortcutTarget ReadLnk(string shortcut)
    {
        // Windows' own shortcut reader.
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null)
            return new ShortcutTarget();

        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic link = shell.CreateShortcut(shortcut);
        // Shortcuts can contain things like %ProgramFiles%.
        string target = Environment.ExpandEnvironmentVariables((string)link.TargetPath);
        string arguments = link.Arguments;

        // Steam shortcuts: steam.exe -applaunch 381210
        Match steam = Regex.Match(arguments, @"-applaunch\s+(\d+)", RegexOptions.IgnoreCase);
        if (steam.Success)
            return new ShortcutTarget(Source: GameSource.Steam, LauncherId: steam.Groups[1].Value);

        // GOG Galaxy shortcuts: GalaxyClient.exe /command=runGame /gameId=1423049311
        Match gog = Regex.Match(arguments, @"/gameId=(\d+)", RegexOptions.IgnoreCase);
        if (gog.Success)
            return new ShortcutTarget(Source: GameSource.Gog, LauncherId: gog.Groups[1].Value);

        if (!string.IsNullOrWhiteSpace(target))
            return new ShortcutTarget(FilePath: target);

        // Xbox app shortcuts don't point at a file, so ask Explorer what they open instead.
        return FromLink(GetExplorerTarget(shortcut));
    }

    // e.g. "msgamelaunch://shortcutLaunch/?ProductId=9PMF91N3LZ3M&Exe=Game"
    private static string? GetExplorerTarget(string shortcut)
    {
        Type? shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType == null)
            return null;

        dynamic explorer = Activator.CreateInstance(shellType)!;
        dynamic? folder = explorer.Namespace(Path.GetDirectoryName(shortcut));
        dynamic? item = folder?.ParseName(Path.GetFileName(shortcut));
        return item?.GetLink.Target.Path;
    }

    // Works out which launcher game a link opens.
    private static ShortcutTarget FromLink(string? link)
    {
        if (string.IsNullOrWhiteSpace(link))
            return new ShortcutTarget();

        // steam://rungameid/381210 or steam://run/381210. Non-Steam games added to Steam get
        // IDs too big for a Steam app ID; those can't be checked.
        Match match = Regex.Match(link, @"^steam://(?:rungameid|run)/(\d+)", RegexOptions.IgnoreCase);
        if (match.Success)
        {
            return uint.TryParse(match.Groups[1].Value, out _)
                ? new ShortcutTarget(Source: GameSource.Steam, LauncherId: match.Groups[1].Value)
                : new ShortcutTarget();
        }

        // uplay://launch/3353/0
        match = Regex.Match(link, @"^uplay://launch/(\d+)", RegexOptions.IgnoreCase);
        if (match.Success)
            return new ShortcutTarget(Source: GameSource.Ubisoft, LauncherId: match.Groups[1].Value);

        // com.epicgames.launcher://apps/<namespace>%3A<item>%3A<app name>?action=launch – Epic's ID is the app name.
        match = Regex.Match(link, @"^com\.epicgames\.launcher://apps/([^?]+)", RegexOptions.IgnoreCase);
        if (match.Success)
        {
            string appName = Uri.UnescapeDataString(match.Groups[1].Value).Split(':').Last();
            return new ShortcutTarget(Source: GameSource.Epic, LauncherId: appName);
        }

        // Xbox app: msgamelaunch://shortcutLaunch/?ProductId=9PMF91N3LZ3M&Exe=Game (the Store ID)
        match = Regex.Match(link, @"^msgamelaunch://.*[?&]ProductId=(\w+)", RegexOptions.IgnoreCase);
        if (match.Success)
            return new ShortcutTarget(Source: GameSource.Microsoft, LauncherId: match.Groups[1].Value);

        // Store app: Publisher.GameName_abc123xyz0123!App (the package family name before the "!")
        match = Regex.Match(link, @"^([^\\/:!]+_[a-z0-9]{13})!", RegexOptions.IgnoreCase);
        if (match.Success)
            return new ShortcutTarget(Source: GameSource.Microsoft, LauncherId: match.Groups[1].Value);

        // file:///C:/Games/Game.exe
        if (Uri.TryCreate(link, UriKind.Absolute, out Uri? uri) && uri.IsFile)
            return new ShortcutTarget(FilePath: uri.LocalPath);

        return new ShortcutTarget(); // a website or something else that can't be checked
    }
}

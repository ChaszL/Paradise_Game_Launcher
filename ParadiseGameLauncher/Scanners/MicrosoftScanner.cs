using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace ParadiseGameLauncher;


// GameInfoInterface implementation for a single Microsoft Store / Xbox app game.
// What a Microsoft game looks like in ParadiseGameLauncher.
public class MicrosoftGame : GameInfoInterface
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public GameSource Source => GameSource.Microsoft;
    public required string GameLaunchPath { get; init; }
    public string? ArtPath { get; init; }
    public bool IsInstalled { get; init; }
    // The game's Microsoft Store ID (e.g. "9PMF91N3LZ3M"), used to match Xbox app shortcuts to it.
    public string? StoreId { get; init; }
}


// GameLibraryInterface implementation for Microsoft Store / Xbox app games.
// Scans the computer for installed Microsoft games and returns them as GameInfoInterface objects.
// These games are installed as Windows app packages, so this asks Windows for every installed
// package and keeps the ones that have a MicrosoftGame.config file (every Xbox PC game ships one).
public class MicrosoftLibrary : GameLibraryInterface
{
    // Packages to leave out even though they look like games.
    // Add a package's Name here (the part before the "_"). To find it, run this in PowerShell:
    //     Get-AppxPackage | Select-Object Name, PackageFamilyName
    // e.g. "ROBLOXCorporation.RobloxGDK" from "ROBLOXCorporation.RobloxGDK_55nm5eh3cm0pr"
    private static readonly HashSet<string> IgnoredPackages = new(StringComparer.OrdinalIgnoreCase)
    {
        // "ROBLOXCorporation.RobloxGDK",
    };

    // Minecraft packages (the start of their Id, before the "_").
    private const string MinecraftLauncherPackage = "Microsoft.4297127D64EC6"; // Minecraft Launcher
    private const string MinecraftBedrockPackage = "Microsoft.MinecraftUWP";   // Minecraft for Windows (Bedrock)

    public GameSource Source => GameSource.Microsoft;

    public IEnumerable<GameInfoInterface> GetGames()
    {
        var games = new List<GameInfoInterface>();

        // The package APIs used below need Windows 10 version 2004 (build 19041) or newer.
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            return games;

        // "" = the current user. Main packages only (skips frameworks and language packs).
        IEnumerable<Package> packages = new PackageManager()
            .FindPackagesForUserWithPackageTypes(string.Empty, PackageTypes.Main);

        foreach (Package package in packages)
        {
            MicrosoftGame? game = ReadPackage(package);
            if (game != null)
                games.Add(game);
        }

        BundleMinecraft(games);
        return games;
    }

    // If the Minecraft Launcher is installed, it's the one place to start Bedrock and Java from,
    // so Bedrock isn't shown as its own game. Without the launcher, Bedrock shows up on its own.
    private static void BundleMinecraft(List<GameInfoInterface> games)
    {
        bool hasLauncher = games.Any(g => IsPackage(g, MinecraftLauncherPackage));
        if (hasLauncher)
            games.RemoveAll(g => IsPackage(g, MinecraftBedrockPackage));
    }

    // Microsoft game Ids look like "Microsoft.MinecraftUWP_8wekyb3d8bbwe" (name + "_" + publisher code).
    private static bool IsPackage(GameInfoInterface game, string packageName) =>
        game.Id.StartsWith(packageName + "_", StringComparison.OrdinalIgnoreCase);

    // Turns one installed package into a MicrosoftGame, or returns null if it isn't a game.
    [System.Runtime.Versioning.SupportedOSPlatform("windows10.0.19041.0")]
    private static MicrosoftGame? ReadPackage(Package package)
    {
        if (IgnoredPackages.Contains(package.Id.Name))
            return null;

        try
        {
            string installFolder = package.InstalledPath;
            string configFile = Path.Combine(installFolder, "MicrosoftGame.config");
            if (!File.Exists(configFile))
                return null; // not a game

            // The package's "app list entry" is what the Start menu launches. Its ID looks like
            // "Publisher.GameName_abc123!App" and is what Windows needs to start the game.
            string? appUserModelId = package.GetAppListEntries().FirstOrDefault()?.AppUserModelId;
            if (appUserModelId == null)
                return null; // nothing launchable

            return new MicrosoftGame
            {
                Id = package.Id.FamilyName,
                Title = FindTitle(package, configFile),
                // Asks Windows to start the app the same way the Start menu does.
                GameLaunchPath = $"shell:AppsFolder\\{appUserModelId}",
                ArtPath = null,
                IsInstalled = package.Status.VerifyIsOK(),
                StoreId = ReadStoreId(configFile),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return null; // package is broken, mid-update or unreadable, skip it
        }
    }

    // The <StoreId> in MicrosoftGame.config, or null if it can't be read.
    private static string? ReadStoreId(string configFile)
    {
        try
        {
            return XDocument.Load(configFile)
                .Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "StoreId")
                ?.Value.Trim();
        }
        catch (Exception ex) when (ex is IOException or System.Xml.XmlException)
        {
            return null;
        }
    }

    // The package's display name is usually right. If Windows can't give one, fall back to
    // the name in MicrosoftGame.config, then to the package's internal name.
    private static string FindTitle(Package package, string configFile)
    {
        string? name = package.DisplayName;
        if (!string.IsNullOrWhiteSpace(name))
            return name;

        try
        {
            string? configName = XDocument.Load(configFile)
                .Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "ShellVisuals")
                ?.Attribute("DefaultDisplayName")?.Value;

            // "ms-resource:..." is a pointer to translated text, not a real name.
            if (!string.IsNullOrWhiteSpace(configName) && !configName.StartsWith("ms-resource:"))
                return configName;
        }
        catch (Exception ex) when (ex is IOException or System.Xml.XmlException)
        {
            // fall through to the internal name
        }

        return package.Id.Name;
    }
}

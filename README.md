# Paradise Game Launcher

A Windows desktop app that finds the games you've installed through different launchers and puts them all in one library, so you can start any of them from one place.

Built with C#, WinUI 3 and the Windows App SDK.

## Features

- **One library for every launcher.** Finds installed games from Steam, Epic Games, GOG, Ubisoft Connect and Microsoft Store / Xbox, plus your own shortcuts.
- **Cover art.** Uses Steam's own cached covers where they exist, and downloads the rest from [SteamGridDB](https://www.steamgriddb.com/). Images are saved on disk, so each one is only downloaded once.
- **Recently played** row above the library, showing your last-launched games.
- **Uninstalled games stay visible.** Games that aren't installed anymore are faded and get a red "NOT INSTALLED" badge, so you can see what you've removed.
- **Search and filter.** Search by name from the nav bar; show all, installed or not installed games from the side menu.
- **Hardware dashboard.** Live CPU, RAM and GPU usage rings, combined free space across all internal drives, and the time. Small rings stay visible in the nav bar while you scroll.
- **Settings.** Theme colors, cover sizes, a shortcut folder for extra games, launcher on/off switches, the hardware refresh rate and a "Rescan games" button.
- **Your library, your way.** In Settings → Games, hide games you don't want to see, or pick your own cover image for any game.
- **Welcome and tour.** The first time the app opens, a short welcome explains it and helps set up cover art and the shortcut folder, then an optional tour points out the menu, search and hardware rings. It can be opened again from Settings → About.
- **Fast startup.** The library is cached, so it shows instantly while a fresh scan runs in the background.

## How games are found

| Launcher | Where it looks | How the game is started |
|---|---|---|
| Steam | `appmanifest_*.acf` files in every Steam library folder | `steam://rungameid/<id>` |
| Epic Games | `.item` manifest files in Epic's `Manifests` folder | `com.epicgames.launcher://` link |
| GOG | Registry: `HKLM\SOFTWARE\GOG.com\Games` | The game's .exe (GOG games don't need a launcher) |
| Ubisoft Connect | Registry: `HKLM\SOFTWARE\Ubisoft\Launcher\Installs` | `uplay://launch/<id>/0` |
| Microsoft / Xbox | Installed app packages that contain a `MicrosoftGame.config` | `shell:AppsFolder\<app id>` |
| Manual | `.lnk` / `.url` shortcuts in a folder you choose | The shortcut itself |

Notes:
- DLC and non-game items (redistributables, Unreal Engine, etc.) are skipped.
- If the Minecraft Launcher is installed, Minecraft for Windows (Bedrock) isn't listed separately, since it's started from the launcher.
- Games from a launcher that's switched off in settings are hidden, not deleted, so switching it back on restores them instantly.
- Games that aren't found anymore are kept in the library and marked as not installed.

### Manual shortcuts
- Shortcuts that open a launcher game (for example `steam://rungameid/...`, `uplay://...`, GOG Galaxy or Xbox app shortcuts) are matched to that launcher using the game's ID inside the shortcut:
  - If the launcher found the same game, the shortcut is left out, so the game isn't listed twice.
  - If the launcher doesn't have the game installed, the shortcut is marked as not installed.
- Shortcuts that point at an .exe are marked as not installed when the game's folder or the .exe is gone.
- Shortcuts that can't be checked (websites, non-Steam games added to Steam) are always shown as installed.

## Requirements

- Windows 10 version 2004 (build 19041) or newer, or Windows 11
- [Visual Studio 2022 or newer](https://visualstudio.microsoft.com/) with the **Windows application development** (WinUI) workload
- .NET 10 SDK

NuGet packages (restored automatically):
- `Microsoft.WindowsAppSDK`
- `LibreHardwareMonitorLib` (CPU / GPU / RAM readings)

## Building and running

1. Open `ParadiseGameLauncher.slnx` in Visual Studio.
2. Pick the `x64` platform.
3. Press **F5**.

The app is MSIX-packaged, so run it from Visual Studio rather than starting the .exe in `bin` directly.

If a build fails with confusing XAML errors like "Unknown type" after renaming or removing XAML elements, use **Build → Clean Solution** and build again.

## Cover art (SteamGridDB)

Cover art for most non-Steam games comes from SteamGridDB, which needs a free API key:

1. Create an account at [steamgriddb.com](https://www.steamgriddb.com/).
2. Get a key from **Profile → Preferences → API**.
3. Paste it into the welcome screen the first time the app opens, or later in **Settings** (side menu) and click **Save key**.

The key is saved in your local settings file (see below), never in the project, so it can't end up in git.

Games SteamGridDB has no art for show their name on a dark cover and are checked again on the next startup.

## Where data is stored

All data lives in your user profile, outside the project:

```
%LocalAppData%\ParadiseGameLauncher\
```

Because the app is packaged, Windows may keep it here instead on some PCs:

```
%LocalAppData%\Packages\<app package folder>\LocalCache\Local\ParadiseGameLauncher\
```

| File / folder | Contents |
|---|---|
| `games.json` | Every game found, with launch and art paths, and which ones you've hidden |
| `recent.json` | Recently played games |
| `settings.json` | All settings, including the SteamGridDB key and which welcome you've seen (`OnboardingVersion`) |
| `art\` | Downloaded cover images and covers you picked yourself |

Deleting `games.json` is safe: it's rebuilt on the next start (hidden games and your own covers are forgotten, though).

## Privacy

The app has no accounts, ads or analytics. Its only internet connection is to SteamGridDB for cover art, and only when you've entered an API key. See [PRIVACY.md](PRIVACY.md).

## Credits

- App icon and logo designed by Kameron Lee: [www.kameronleeartist.com](https://www.kameronleeartist.com)
- Hardware monitoring uses [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), licensed under the [MPL 2.0](https://www.mozilla.org/en-US/MPL/2.0/).
- Cover art comes from [SteamGridDB](https://www.steamgriddb.com/), using each user's own API key.
- Paradise Game Launcher is not affiliated with Valve, Epic Games, GOG, Ubisoft, Microsoft or SteamGridDB. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for details.

## Project structure

```
ParadiseGameLauncher/
├── MainWindow.xaml(.cs)        Window: nav bar, side menu, page area
└── ParadiseGameLauncher/
    ├── Pages/
    │   ├── LibraryPage.xaml(.cs)      Dashboard, Recently played, library grid
    │   ├── SettingsPage.xaml(.cs)     Settings page (General and Games tabs)
    │   ├── OnboardingDialog.xaml(.cs) Welcome shown on first launch (the tour is in MainWindow)
    │   ├── GameCover.xaml(.cs)        One game cover (image + name + "NOT INSTALLED" badge)
    │   └── UsageRing.xaml(.cs)        One CPU / RAM / GPU ring
    │
    ├── Scanners/
    │   ├── GameInfoInterface.cs       Shared interfaces + GameSource enum
    │   ├── CombinedScanner.cs         Runs every launcher scanner at once
    │   ├── SteamScanner.cs            ┐
    │   ├── EpicScanner.cs             │
    │   ├── GogScanner.cs              │ One scanner per launcher
    │   ├── UbisoftScanner.cs          │
    │   ├── MicrosoftScanner.cs        │
    │   └── ManualScanner.cs           ┘ (also matches shortcuts to launcher games)
    │
    ├── Settings/
    │   ├── AppSettings.cs             settings.json + cover sizes
    │   ├── ThemeColors.cs             Theme colors and hex helpers
    │   ├── GameCache.cs               games.json: load, save, merge
    │   └── RecentlyPlayed.cs          recent.json
    │
    └── Services/
        ├── AppServices.cs             Everything the pages share (settings, library, search, hardware timer)
        ├── LibraryLoader.cs           Startup flow: cache → scan → merge → art → save
        ├── StreamGridDB.cs            SteamGridDB art download + caching
        ├── GameLauncher.cs            Starts any game
        └── HardwareMonitor.cs         CPU / GPU / RAM / storage readings
```

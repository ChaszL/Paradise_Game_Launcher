# Privacy Policy — Paradise Game Launcher

_Last updated: December 27, 2026_

Paradise Game Launcher is a Windows app that shows the games installed on your PC in one library. This policy explains what information the app uses and where it goes.

**In short:** the app has no accounts, no ads and no analytics. Everything it knows about your games stays on your PC. The only thing it sends over the internet is what's needed to download cover art from SteamGridDB, and only if you enter your own SteamGridDB API key.

## What the app reads on your PC

To build your library, the app reads:

- The library files and Windows registry entries of installed game launchers (Steam, Epic Games, GOG, Ubisoft Connect), to find installed games. For the Epic Games Launcher (including the version from the Microsoft Store), this includes its list of installed games and its locally saved game catalog, which the app uses only to look up game names. The app does not read your Epic login or account details.
- The list of apps installed from the Microsoft Store / Xbox app, to find games among them.
- Shortcuts in a folder you choose in Settings (optional). To show whether a shortcut's game is installed, the app checks it against that game's launcher, even if you turned that launcher off in Settings. Games from launchers you turned off are still not shown.
- Your PC's current CPU, GPU and memory usage and free disk space, to show them on the dashboard. These readings are only shown on screen; they are not saved or sent anywhere.

## What the app saves on your PC

The app saves these files in its own data folder on your PC:

- `games.json`: the games found (title, launcher, ID, how to start them, whether they're installed, and any changes you made such as hidden games or custom covers).
- `recent.json`: the games you recently started from the app.
- `settings.json`: your settings, including your SteamGridDB API key if you entered one.
- `art\`: downloaded cover images and covers you picked yourself.

These files never leave your PC. Uninstalling the app deletes them.

## What the app sends over the internet

The app only connects to the internet to download cover art from **[SteamGridDB](https://www.steamgriddb.com/)**, and only if you have entered a SteamGridDB API key in Settings. For games that don't already have a cover, it sends SteamGridDB:

- your SteamGridDB API key (to identify the request as yours), and
- the game's Steam app ID, or for games from other launchers, the game's title (to search for it).

SteamGridDB then sends back cover images, which are saved in the app's `art\` folder. Like any website, SteamGridDB can see your IP address when the app connects to it. SteamGridDB is a separate service with its own privacy policy, which you can find on its website.

Without an API key, the app makes no internet connections at all.

## Starting games

When you start a game, the app asks Windows to open it through its launcher (for example Steam or the Xbox app) or runs the game directly. What those launchers do is covered by their own privacy policies.

## Information shared with the developer

The app does not send any information to the developer. If you installed it from the Microsoft Store, Microsoft may provide the developer with anonymous statistics such as install counts and crash reports, as described in Microsoft's privacy statement.

## Selling or sharing data

The app does not collect personal information, so there is nothing to sell or share.

## Changes to this policy

If this policy changes, the updated version will be published here with a new date.

## Contact

Questions about this policy can be asked by opening an issue at https://github.com/ChaszL/Paradise_Game_Launcher/issues.

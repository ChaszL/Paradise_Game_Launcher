using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ParadiseGameLauncher;


// All user settings, saved in settings.json next to games.json and recent.json.
public class AppSettings
{
    // SteamGridDB API key
    public string SteamGridDbApiKey { get; set; } = "";

    // Folder of .lnk/.url shortcuts for the Manual library. 
    // Empty means manual is off.
    public string ManualShortcutFolder { get; set; } = "";

    // Which launchers to scan. A launcher missing from this list counts as on.
    public Dictionary<GameSource, bool> ScanLaunchers { get; set; } = new()
    {
        [GameSource.Steam] = true,
        [GameSource.Epic] = true,
        [GameSource.Gog] = true,
        [GameSource.Ubisoft] = true,
        [GameSource.Microsoft] = true,
    };

    // How often the hardware monitor updates in milliseconds.
    public int HardwareMonitorIntervalMs { get; set; } = 1000;

    // The app colors and theme
    public ThemeSettings Theme { get; set; } = new();

    // Size of the cover images in the "Recently played" row and in the game library.
    // Small, Medium, Large or ExtraLarge 
    // Recently played is smaller than the library by default.
    public CoverSize RecentCoverSize { get; set; } = CoverSize.Small;
    public CoverSize LibraryCoverSize { get; set; } = CoverSize.Large;

    // The last welcome (onboarding) the user has seen. 0 = never seen one.
    // The welcome shows when this is lower than OnboardingDialog.CurrentVersion.
    public int OnboardingVersion { get; set; } = 0;

    // Helper Functions

    // True if this launcher should be scanned (and its games shown).
    // Manual counts as on only while a shortcut folder is chosen.
    public bool IsLauncherEnabled(GameSource source)
    {
        if (source == GameSource.Manual)
            return ManualShortcutFolder.Length > 0;

        return !ScanLaunchers.TryGetValue(source, out bool enabled) || enabled;
    }

    // Loading and saving the settings files.

    // The path to the settings.json file in the app data folder.
    private static readonly string SettingsFile = Path.Combine(GameCache.AppDataFolder, "settings.json");

    // JSON settings for writing data
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,                           
        Converters = { new JsonStringEnumConverter() }, 
    };

    // Reads settings.json. If it doesn't exist yet, creates it with the defaults so it can be
    // edited by hand. If it's broken, uses the defaults (and leaves the broken file alone).
    public static AppSettings Load()
    {
        if (!File.Exists(SettingsFile))
        {
            var defaults = new AppSettings();
            defaults.TrySave();
            return defaults;
        }

        try
        {
            AppSettings settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFile), JsonOptions)
                                   ?? new AppSettings();
            settings.FixInvalidValues();
            return settings;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[AppSettings] Couldn't read {SettingsFile}, using defaults: {ex.Message}");
            return new AppSettings();
        }
    }

    // Writes the settings to settings.json. Call it whenever a setting changes.
    public void Save()
    {
        Directory.CreateDirectory(GameCache.AppDataFolder);

        // Temp file + swap, same as the game cache, so a crash mid-write can't break the file.
        string tempFile = SettingsFile + ".tmp";
        File.WriteAllText(tempFile, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(tempFile, SettingsFile, overwrite: true);
    }

    private void TrySave()
    {
        try
        {
            Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[AppSettings] Couldn't save {SettingsFile}: {ex.Message}");
        }
    }

    // Puts back sensible values if the file was edited by hand into something unusable.
    private void FixInvalidValues()
    {
        SteamGridDbApiKey = SteamGridDbApiKey?.Trim() ?? "";
        ManualShortcutFolder = ManualShortcutFolder?.Trim() ?? "";
        ScanLaunchers ??= [];

        // Faster than 4 times a second would make the app itself use noticeable CPU.
        if (HardwareMonitorIntervalMs < 250)
            HardwareMonitorIntervalMs = 250;

        Theme ??= new ThemeSettings();
        Theme.FixInvalidValues();

        // A number that isn't one of the sizes (e.g. "LibraryCoverSize": 7) goes back to the default.
        if (!Enum.IsDefined(RecentCoverSize)) RecentCoverSize = CoverSize.Small;
        if (!Enum.IsDefined(LibraryCoverSize)) LibraryCoverSize = CoverSize.Large;

        if (OnboardingVersion < 0)
            OnboardingVersion = 0;
    }
}


// The preset cover sizes the user can pick from in settings.
public enum CoverSize
{
    Small,
    Medium,
    Large,
    ExtraLarge,
}


// Turns a CoverSize into the actual width and height to draw the cover at.
// Covers are tall 600x900 images, so every size keeps that same 2:3 shape.
public static class CoverSizes
{
    public static double Width(CoverSize size) => size switch
    {
        CoverSize.Small => 120,
        CoverSize.Medium => 160,
        CoverSize.Large => 200,
        CoverSize.ExtraLarge => 260,
        _ => 160,
    };

    public static double Height(CoverSize size) => Width(size) * 1.5;

    // Text for the settings page
    public static string DisplayName(CoverSize size) => size switch
    {
        CoverSize.ExtraLarge => "Extra large",
        _ => size.ToString(),
    };
}

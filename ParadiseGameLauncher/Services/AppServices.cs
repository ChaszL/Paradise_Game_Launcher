using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;

namespace ParadiseGameLauncher;


// Library filter from the menu.
public enum LibraryFilter
{
    All,
    Installed,
    NotInstalled,
}


// Everything the pages share, created once by MainWindow and handed to every page:
// settings, the game list, launching, recently played, hardware readings, search and filter.
// Pages listen to the events below to know when to redraw.
public sealed class AppServices : IDisposable
{
    public AppSettings Settings { get; }
    public LibraryLoader Library { get; }
    public RecentlyPlayed RecentlyPlayed { get; } = new();
    private readonly GameLauncher launcher = new();

    // Search box text and menu filter (both set from the nav bar in MainWindow).
    public string SearchText { get; private set; } = "";
    public LibraryFilter Filter { get; private set; } = LibraryFilter.All;

    // The newest hardware reading (CPU / RAM / GPU / storage).
    public HardwareInfo LatestHardware { get; private set; } = new();

    // The main window's handle. Windows needs it to open pickers (e.g. the shortcut folder picker).
    public IntPtr WindowHandle { get; set; }

    // Search text or filter changed.
    public event Action? SearchChanged;

    // Something on the settings page changed (theme colors, cover sizes, ...).
    public event Action? SettingsChanged;

    // A game was launched, so the Recently played row needs redrawing.
    public event Action? RecentChanged;

    // New hardware reading. Fires every HardwareMonitorIntervalMs; also used to update the clock.
    public event Action<HardwareInfo>? HardwareUpdated;

    // "Show welcome again" was pressed in settings (MainWindow shows it).
    public event Action? WelcomeRequested;

    public void ShowWelcome() => WelcomeRequested?.Invoke();

    private readonly HardwareMonitorService hardwareMonitor = new();
    private readonly DispatcherTimer hardwareTimer = new();
    private bool readingHardware;

    // Must be created on the UI thread (MainWindow does this).
    public AppServices()
    {
        Settings = AppSettings.Load();
        Library = new LibraryLoader(Settings);

        hardwareTimer.Interval = TimeSpan.FromMilliseconds(Settings.HardwareMonitorIntervalMs);
        hardwareTimer.Tick += HardwareTimer_Tick;
        hardwareTimer.Start();
    }

    // The library list after search + filter, alphabetical.
    public List<CachedGame> FilteredGames() => Library.Games
        .Where(g => Filter switch
        {
            LibraryFilter.Installed => g.IsInstalled,
            LibraryFilter.NotInstalled => !g.IsInstalled,
            _ => true,
        })
        .Where(g => SearchText.Length == 0 || g.Title.Contains(SearchText, StringComparison.OrdinalIgnoreCase))
        .ToList();

    public void SetSearch(string text)
    {
        SearchText = text?.Trim() ?? "";
        SearchChanged?.Invoke();
    }

    public void SetFilter(LibraryFilter filter)
    {
        Filter = filter;
        SearchChanged?.Invoke();
    }

    // Starts a game and adds it to Recently played. Returns false if it couldn't be started.
    public bool LaunchGame(GameInfoInterface game)
    {
        if (!launcher.Launch(game))
            return false;

        RecentlyPlayed.Add(game);
        RecentChanged?.Invoke();
        return true;
    }

    // Shows a settings change everywhere without saving it yet (e.g. while dragging a color picker,
    // which changes many times a second). Call SaveSettings() when done.
    public void PreviewSettings() => SettingsChanged?.Invoke();

    // Call after changing anything in Settings: saves settings.json and tells the pages to redraw.
    public void SaveSettings()
    {
        try
        {
            Settings.Save();
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"[AppServices] Couldn't save settings: {ex.Message}");
        }

        hardwareTimer.Interval = TimeSpan.FromMilliseconds(Settings.HardwareMonitorIntervalMs);
        SettingsChanged?.Invoke();
    }

    // Reads the hardware on a background thread (so the window doesn't stutter).
    private async void HardwareTimer_Tick(object? sender, object e)
    {
        if (readingHardware)
            return; // last reading hasn't finished yet; never run two at once
        readingHardware = true;

        try
        {
            LatestHardware = await Task.Run(hardwareMonitor.GetMetrics);
            HardwareUpdated?.Invoke(LatestHardware);
        }
        finally
        {
            readingHardware = false;
        }
    }

    public void Dispose()
    {
        hardwareTimer.Stop();
        hardwareMonitor.Dispose();
    }
}

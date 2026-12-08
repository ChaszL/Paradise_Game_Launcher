using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace ParadiseGameLauncher;


// The settings page. Every change is saved to settings.json straight away and shown
// everywhere at once (through AppServices.SettingsChanged).
// Open it with  frame.Navigate(typeof(SettingsPage), services);
public sealed partial class SettingsPage : Page
{
    // Launchers that get an on/off switch, with the name to show.
    private static readonly (GameSource Source, string Name)[] Launchers =
    [
        (GameSource.Steam, "Steam"),
        (GameSource.Epic, "Epic Games"),
        (GameSource.Gog, "GOG"),
        (GameSource.Ubisoft, "Ubisoft Connect"),
        (GameSource.Microsoft, "Microsoft / Xbox"),
    ];

    // Hardware monitor refresh choices, in milliseconds.
    private static readonly (int Ms, string Name)[] RefreshRates =
    [
        (500, "0.5 seconds"),
        (1000, "1 second"),
        (2000, "2 seconds"),
        (5000, "5 seconds"),
    ];

    private AppServices? services;

    // True while the controls are being filled in, so that doesn't count as the user changing things.
    private bool loading;

    public SettingsPage()
    {
        InitializeComponent();
    }

    private AppSettings Settings => services!.Settings;

    // ---- Opening and leaving the page ----

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        services = (AppServices)e.Parameter;
        services.SettingsChanged += ApplyTheme;

        FillInControls();
        ApplyTheme();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        if (services != null)
            services.SettingsChanged -= ApplyTheme;
    }

    // Puts the current settings into every control.
    private void FillInControls()
    {
        loading = true;

        // Colors
        AccentPicker.Color = ThemeColors.FromHex(Settings.Theme.Accent, ThemeSettings.DefaultAccent);
        NavbarPicker.Color = ThemeColors.FromHex(Settings.Theme.Navbar, ThemeSettings.DefaultNavBar);
        BackgroundPicker.Color = ThemeColors.FromHex(Settings.Theme.Background, ThemeSettings.DefaultBackground);

        // Cover sizes
        string[] sizeNames = Enum.GetValues<CoverSize>().Select(CoverSizes.DisplayName).ToArray();
        RecentSizeBox.ItemsSource = sizeNames;
        LibrarySizeBox.ItemsSource = sizeNames;
        RecentSizeBox.SelectedIndex = (int)Settings.RecentCoverSize;
        LibrarySizeBox.SelectedIndex = (int)Settings.LibraryCoverSize;

        // Shortcut folder
        ShowFolder();

        // API key
        ApiKeyBox.Password = Settings.SteamGridDbApiKey;
        ApiKeyStatus.Text = Settings.SteamGridDbApiKey.Length > 0 ? "A key is saved." : "No key saved yet.";

        // Launcher switches
        LauncherSwitches.Children.Clear();
        foreach ((GameSource source, string name) in Launchers)
        {
            var toggle = new ToggleSwitch
            {
                Header = name,
                IsOn = Settings.IsLauncherEnabled(source),
                Tag = source,
            };
            toggle.Toggled += LauncherSwitch_Toggled;
            LauncherSwitches.Children.Add(toggle);
        }

        // Refresh rate: pick the choice closest to what's saved
        RefreshRateBox.ItemsSource = RefreshRates.Select(r => r.Name).ToArray();
        RefreshRateBox.SelectedIndex = Array.IndexOf(RefreshRates,
            RefreshRates.OrderBy(r => Math.Abs(r.Ms - Settings.HardwareMonitorIntervalMs)).First());

        loading = false;
    }

    // Page background, island colors and the color buttons' swatches.
    private void ApplyTheme()
    {
        if (services == null)
            return;

        ThemeSettings theme = Settings.Theme;
        Background = theme.BackgroundBrush();

        Brush islandBrush = theme.NavBarBrush();
        foreach (Border island in new[] { ColorsIsland, CoversIsland, FolderIsland, ApiKeyIsland, LaunchersIsland, HardwareIsland, RescanIsland, AboutIsland })
            island.Background = islandBrush;

        AccentSwatch.Background = theme.AccentBrush();
        NavbarSwatch.Background = theme.NavBarBrush();
        BackgroundSwatch.Background = theme.BackgroundBrush();
        AccentHex.Text = theme.Accent;
        NavbarHex.Text = theme.Navbar;
        BackgroundHex.Text = theme.Background;
    }

    // ---- Colors ----

    // While dragging in a color picker: show the new color everywhere, but don't save yet.
    private void ColorPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        if (loading || services == null)
            return;

        string hex = ThemeColors.ToHex(args.NewColor);
        switch (sender.Tag as string)
        {
            case "Accent": Settings.Theme.Accent = hex; break;
            case "Navbar": Settings.Theme.Navbar = hex; break;
            case "Background": Settings.Theme.Background = hex; break;
        }
        services.PreviewSettings();
    }

    // Color picker closed: now save it.
    private void ColorFlyout_Closed(object? sender, object e) => services?.SaveSettings();

    private void ResetColors_Click(object sender, RoutedEventArgs e)
    {
        Settings.Theme.Accent = ThemeSettings.DefaultAccent;
        Settings.Theme.Navbar = ThemeSettings.DefaultNavBar;
        Settings.Theme.Background = ThemeSettings.DefaultBackground;
        services!.SaveSettings();
        FillInControls(); // move the pickers back too
    }

    // ---- Cover sizes ----

    private void CoverSize_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loading || services == null)
            return;

        if (RecentSizeBox.SelectedIndex >= 0)
            Settings.RecentCoverSize = (CoverSize)RecentSizeBox.SelectedIndex;
        if (LibrarySizeBox.SelectedIndex >= 0)
            Settings.LibraryCoverSize = (CoverSize)LibrarySizeBox.SelectedIndex;
        services.SaveSettings();
    }

    // ---- Shortcut folder ----

    private void ShowFolder()
    {
        bool hasFolder = Settings.ManualShortcutFolder.Length > 0;
        FolderText.Text = hasFolder ? Settings.ManualShortcutFolder : "No folder chosen";
        ClearFolderButton.IsEnabled = hasFolder;
    }

    private async void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");

        // Desktop apps have to tell the picker which window it belongs to.
        WinRT.Interop.InitializeWithWindow.Initialize(picker, services!.WindowHandle);

        StorageFolder? folder = await picker.PickSingleFolderAsync();
        if (folder == null)
            return; // cancelled

        Settings.ManualShortcutFolder = folder.Path;
        services.SaveSettings();
        ShowFolder();
        await RescanAsync(); // pick up the shortcuts in it
    }

    private void ClearFolder_Click(object sender, RoutedEventArgs e)
    {
        Settings.ManualShortcutFolder = "";
        services!.SaveSettings();
        ShowFolder();
        services.Library.LaunchersChanged(); // no folder = Manual is off, so its games are hidden
    }

    // ---- API key ----

    private async void SaveApiKey_Click(object sender, RoutedEventArgs e)
    {
        Settings.SteamGridDbApiKey = ApiKeyBox.Password.Trim();
        services!.SaveSettings();

        if (Settings.SteamGridDbApiKey.Length == 0)
        {
            ApiKeyStatus.Text = "Key removed.";
            return;
        }

        ApiKeyStatus.Text = "Key saved. Downloading missing cover art...";
        await RescanAsync();
        ApiKeyStatus.Text = "Key saved.";
    }

    // ---- Launchers ----

    private async void LauncherSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (loading || services == null || sender is not ToggleSwitch { Tag: GameSource source } toggle)
            return;

        Settings.ScanLaunchers[source] = toggle.IsOn;
        services.SaveSettings();
        services.Library.LaunchersChanged(); // hide/show its games right away

        // Switched on: scan it, in case its games were never scanned before.
        if (toggle.IsOn)
            await RescanAsync();
    }

    // ---- Hardware monitor ----

    private void RefreshRate_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loading || services == null || RefreshRateBox.SelectedIndex < 0)
            return;

        Settings.HardwareMonitorIntervalMs = RefreshRates[RefreshRateBox.SelectedIndex].Ms;
        services.SaveSettings();
    }

    // ---- Rescan ----

    private async void Rescan_Click(object sender, RoutedEventArgs e) => await RescanAsync();

    // Scans every launcher again and downloads missing art, showing progress under the button.
    private async Task RescanAsync()
    {
        if (services == null)
            return;

        if (services.Library.IsRefreshing)
        {
            RescanStatus.Text = "A scan is already running...";
            return;
        }

        RescanButton.IsEnabled = false;
        RescanStatus.Text = "Scanning...";

        await services.Library.RefreshAsync();

        RescanButton.IsEnabled = true;
        RescanStatus.Text = $"Done – {services.Library.Games.Count} games.";
    }
}

using System;
using System.Collections.Generic;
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
        VersionText.Text = $"Version {GetAppVersion()}";
    }

    // The version from Package.appxmanifest. Running without a package (rare, e.g. some debug
    // setups) has no package version, so the program's own version is used instead.
    private static string GetAppVersion()
    {
        try
        {
            var v = Windows.ApplicationModel.Package.Current.Id.Version;
            return $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}";
        }
        catch (InvalidOperationException)
        {
            return System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";
        }
    }

    private AppSettings Settings => services!.Settings;

    // ---- Opening and leaving the page ----

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        services = (AppServices)e.Parameter;
        services.SettingsChanged += ApplyTheme;
        services.Library.GamesChanged += Library_GamesChanged;

        FillInControls();
        ApplyTheme();
        RedrawGames();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        if (services == null)
            return;

        services.SettingsChanged -= ApplyTheme;
        services.Library.GamesChanged -= Library_GamesChanged;
    }

    // General / Games tabs: show the one that's picked.
    private void Tabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        bool games = sender.SelectedItem == GamesTabItem;
        GeneralTab.Visibility = games ? Visibility.Collapsed : Visibility.Visible;
        GamesTab.Visibility = games ? Visibility.Visible : Visibility.Collapsed;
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

        // Games tab filter
        if (GamesFilterBox.SelectedIndex < 0)
            GamesFilterBox.SelectedIndex = 0;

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
        foreach (Border island in new[] { ColorsIsland, CoversIsland, FolderIsland, ApiKeyIsland, LaunchersIsland, HardwareIsland, RescanIsland, AboutIsland, GamesIsland })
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

    // ---- About ----

    // MainWindow shows the welcome (over the library) when asked.
    private void ShowWelcome_Click(object sender, RoutedEventArgs e) => services?.ShowWelcome();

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

    // ===================== Games tab =====================

    // True while this page is changing a game itself. The card is then updated in place,
    // instead of redrawing every card (which would make all the covers flash).
    private bool changingGame;

    // A scan finished, a launcher was switched on/off, ...: show the new list.
    private void Library_GamesChanged()
    {
        if (!changingGame)
            RedrawGames();
    }

    private void GamesFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!loading)
            RedrawGames();
    }

    private void GamesSearch_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => RedrawGames();

    // Every game from launchers that are on (hidden ones too), after the filter and search.
    private void RedrawGames()
    {
        if (services == null)
            return;

        List<CachedGame> all = services.Library.GamesIncludingHidden;
        int hiddenCount = all.Count(g => g.IsHidden);
        GamesCountText.Text = $"{all.Count} games, {hiddenCount} hidden";

        string search = GamesSearchBox.Text.Trim();
        List<CachedGame> games = all
            .Where(g => GamesFilterBox.SelectedIndex switch
            {
                1 => !g.IsHidden, // Shown
                2 => g.IsHidden,  // Hidden
                _ => true,        // All games
            })
            .Where(g => search.Length == 0 || g.Title.Contains(search, StringComparison.OrdinalIgnoreCase))
            .ToList();

        EditRepeater.ItemsSource = null;
        EditRepeater.ItemsSource = games;
    }

    // A card is about to be shown (cards are reused while scrolling, so always set everything).
    private void EditRepeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is FrameworkElement card && sender.ItemsSourceView.GetAt(args.Index) is CachedGame game)
            UpdateCard(card, game);
    }

    // Checkbox, faded cover and the "Use default cover" link for one game's card.
    private static void UpdateCard(FrameworkElement card, CachedGame game)
    {
        var cover = (GameCover)card.FindName("EditCover");
        var showBox = (CheckBox)card.FindName("ShowBox");
        var resetLink = (HyperlinkButton)card.FindName("ResetCoverLink");

        showBox.IsChecked = !game.IsHidden;
        cover.Opacity = game.IsHidden ? 0.35 : 1.0;
        cover.Refresh();

        // Hidden with opacity (not collapsed), so every card stays the same height in the grid.
        bool hasCustomCover = game.CustomArtPath != null;
        resetLink.Opacity = hasCustomCover ? 1.0 : 0.0;
        resetLink.IsEnabled = hasCustomCover;
    }

    // The card (the template's outer panel) that a checkbox or button is inside.
    private static FrameworkElement? CardOf(DependencyObject element)
    {
        DependencyObject? current = element;
        while (current != null)
        {
            DependencyObject? parent = VisualTreeHelper.GetParent(current);
            if (parent is ItemsRepeater)
                return current as FrameworkElement;
            current = parent;
        }
        return null;
    }

    // The game whose card a checkbox or button belongs to.
    private static CachedGame? GameOf(object sender) =>
        sender is FrameworkElement { DataContext: CachedGame game } ? game : null;

    // Runs a change to one game, then updates just that card (element = something on the card).
    private void ChangeGame(FrameworkElement element, CachedGame game, Action change)
    {
        if (services == null)
            return;

        changingGame = true;
        try
        {
            change();
        }
        finally
        {
            changingGame = false;
        }

        // The card can be showing another game by now (cards are reused); then just redraw them all.
        if (element.DataContext == game && CardOf(element) is FrameworkElement card)
            UpdateCard(card, game);
        else
            RedrawGames();

        List<CachedGame> all = services.Library.GamesIncludingHidden;
        GamesCountText.Text = $"{all.Count} games, {all.Count(g => g.IsHidden)} hidden";
    }

    private void ShowBox_Click(object sender, RoutedEventArgs e)
    {
        if (GameOf(sender) is not CachedGame game)
            return;

        bool show = ((CheckBox)sender).IsChecked == true;
        ChangeGame((FrameworkElement)sender, game, () => services!.Library.SetHidden(game, !show));
    }

    private async void ChangeCover_Click(object sender, RoutedEventArgs e)
    {
        // Which game, noted before the picker opens (the list can be redrawn while it's open).
        if (services == null || GameOf(sender) is not CachedGame game)
            return;

        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.Thumbnail,
            SuggestedStartLocation = PickerLocationId.PicturesLibrary,
        };
        foreach (string type in new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp" })
            picker.FileTypeFilter.Add(type);

        // Desktop apps have to tell the picker which window it belongs to.
        WinRT.Interop.InitializeWithWindow.Initialize(picker, services.WindowHandle);

        StorageFile? file = await picker.PickSingleFileAsync();
        if (file == null)
            return; // cancelled

        bool copied = true;
        ChangeGame((FrameworkElement)sender, game, () => copied = services.Library.SetCustomArt(game, file.Path));

        GamesStatus.Text = copied ? "" : $"Couldn't use {file.Name}. Try another image.";
        GamesStatus.Visibility = copied ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ResetCover_Click(object sender, RoutedEventArgs e)
    {
        if (GameOf(sender) is CachedGame game)
            ChangeGame((FrameworkElement)sender, game, () => services!.Library.ResetArt(game));
    }
}

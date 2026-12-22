using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace ParadiseGameLauncher;


// The main page: dashboard band, Recently played row and the library.
// Open it with  frame.Navigate(typeof(LibraryPage), services);
public sealed partial class LibraryPage : Page
{
    private AppServices? services;

    public LibraryPage()
    {
        InitializeComponent();
    }

    // ---- Opening and leaving the page ----

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        services = (AppServices)e.Parameter;

        services.Library.GamesChanged += RedrawAllGames;
        services.SearchChanged += RedrawLibrary;
        services.RecentChanged += RedrawRecent;
        services.SettingsChanged += ApplySettings;
        services.HardwareUpdated += ShowHardware;

        ApplySettings();
        ShowHardware(services.LatestHardware);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        // Stop listening, so a page that's no longer shown doesn't keep updating.
        if (services == null)
            return;

        services.Library.GamesChanged -= RedrawAllGames;
        services.SearchChanged -= RedrawLibrary;
        services.RecentChanged -= RedrawRecent;
        services.SettingsChanged -= ApplySettings;
        services.HardwareUpdated -= ShowHardware;
    }

    // ---- Drawing ----

    // Theme colors and cover sizes, then redraw everything with them.
    private void ApplySettings()
    {
        if (services == null)
            return;

        AppSettings settings = services.Settings;
        Background = settings.Theme.BackgroundBrush();
        Dashboard.Background = settings.Theme.NavBarBrush(); // dashboard uses the nav bar color

        // Each grid slot is exactly one cover (the name is drawn on the cover), so rows line up neatly.
        LibraryLayout.MinItemWidth = CoverSizes.Width(settings.LibraryCoverSize);
        LibraryLayout.MinItemHeight = CoverSizes.Height(settings.LibraryCoverSize);

        contentWidth = 0;      // cover size may have changed, so work out the columns again
        UpdateContentWidth();
        RedrawAllGames();
    }

    private void RedrawAllGames()
    {
        RedrawRecent();
        RedrawLibrary();
    }

    // The library grid, with the current search + filter.
    private void RedrawLibrary()
    {
        if (services == null)
            return;

        List<CachedGame> games = services.FilteredGames();

        LibraryHeader.Text = $"Library ({games.Count})";

        // Setting ItemsSource again makes every cover redraw (e.g. with a new size).
        LibraryRepeater.ItemsSource = null;
        LibraryRepeater.ItemsSource = games;

        if (services.Library.Games.Count == 0)
            ShowEmptyText(services.Library.IsRefreshing ? "Looking for games..." : "No games found.");
        else if (games.Count == 0)
            ShowEmptyText(services.SearchText.Length > 0
                ? $"No games match \"{services.SearchText}\"."
                : "No games match this filter.");
        else
            EmptyText.Visibility = Visibility.Collapsed;
    }

    private void ShowEmptyText(string text)
    {
        EmptyText.Text = text;
        EmptyText.Visibility = Visibility.Visible;
    }

    // The Recently played row: as many covers as fit across the section, never scrolls.
    // Hidden if nothing has been played yet.
    private void RedrawRecent()
    {
        if (services == null)
            return;

        RecentRow.Children.Clear();

        List<CachedGame> recent = services.RecentlyPlayed.GetRecentGames(services.Library.Games);
        RecentSection.Visibility = recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (recent.Count == 0)
            return;

        CoverSize size = services.Settings.RecentCoverSize;
        int fits = HowManyFit(CoverSizes.Width(size));

        for (int i = 0; i < recent.Count && i < fits; i++)
        {
            var button = new Button
            {
                Padding = new Thickness(0),
                Background = null,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Top,
                DataContext = recent[i],
                Content = new GameCover { Game = recent[i], Size = size },
            };
            button.Click += GameButton_Click;
            RecentRow.Children.Add(button);
        }
    }

    // How many covers of this width fit across the Recently played row.
    private int HowManyFit(double coverWidth)
    {
        if (contentWidth <= 0)
            return 0; // not laid out yet; UpdateContentWidth will redraw once it is

        double spacing = RecentRow.Spacing;
        return Math.Max(1, (int)((contentWidth + spacing) / (coverWidth + spacing)));
    }

    // ---- Centering ----

    // Width of exactly as many library covers as fit across the window (no leftover gap).
    private double contentWidth;

    // Window resized: a different number of covers might fit now.
    private void GamesArea_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.PreviousSize.Width != e.NewSize.Width)
            UpdateContentWidth();
    }

    // Works out how many library covers fit across, and makes the Recently played and Library
    // sections exactly that wide. Both are centered (in the XAML), so the leftover space is
    // split evenly between left and right instead of all ending up on the right.
    private void UpdateContentWidth()
    {
        if (services == null)
            return;

        double available = GamesArea.ActualWidth - GamesArea.Padding.Left - GamesArea.Padding.Right;
        if (available <= 0)
            return; // not laid out yet

        double coverWidth = CoverSizes.Width(services.Settings.LibraryCoverSize);
        double spacing = LibraryLayout.MinColumnSpacing;
        int columns = Math.Max(1, (int)((available + spacing) / (coverWidth + spacing)));
        double width = columns * coverWidth + (columns - 1) * spacing;

        if (width == contentWidth)
            return; // same number of columns as before, nothing to do

        contentWidth = width;

        // +1 so rounding can never make the grid think one column doesn't quite fit.
        RecentSection.Width = width + 1;
        LibrarySection.Width = width + 1;

        RedrawRecent(); // the row can hold a different number of covers now
    }

    // Each library cover is drawn at the library size from settings.
    private void LibraryRepeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (services != null && args.Element is Button { Content: GameCover cover })
            cover.Size = services.Settings.LibraryCoverSize;
    }

    // Storage, big rings and the clock. Runs every hardware tick.
    private void ShowHardware(HardwareInfo info)
    {
        DiskText.Text = info.DiskTotalBytes > 0 ? info.DiskSpace : "–";

        // Storage bar: fill as wide as the % used, colored like the rings (green / yellow / red).
        int diskPercent = Math.Clamp(info.DiskValue, 0, 100);
        DiskBarFill.Width = DiskBarTrack.Width * diskPercent / 100;
        DiskBarFill.Background = new SolidColorBrush(UsageRing.ColorFor(diskPercent));

        CpuRing.Value = info.CPUValue;
        RamRing.Value = info.RAMValue;
        GpuRing.Value = info.GPUValue;

        // Short time in the format set in Windows (12- or 24-hour).
        ClockText.Text = DateTime.Now.ToString("t");
    }

    // ---- Clicking a game ----

    private void GameButton_Click(object sender, RoutedEventArgs e)
    {
        if (services == null || sender is not FrameworkElement { DataContext: CachedGame game })
            return;

        if (services.LaunchGame(game))
        {
            LaunchError.IsOpen = false;
        }
        else
        {
            LaunchError.Title = $"Couldn't start {game.Title}";
            LaunchError.Message = "Its launcher or game files might have been moved or uninstalled.";
            LaunchError.IsOpen = true;
        }
    }
}

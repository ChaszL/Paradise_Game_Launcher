using System;
using System.Diagnostics;
using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace ParadiseGameLauncher;


// One game's cover with its title underneath. Used in the Recently played row and the library.
//   Game – the game to show
//   Size – Small / Medium / Large / ExtraLarge (from settings), see CoverSizes
// It only displays the game; the row or grid it sits in handles clicks.
public sealed partial class GameCover : UserControl
{
    public static readonly DependencyProperty GameProperty = DependencyProperty.Register(
        nameof(Game), typeof(GameInfoInterface), typeof(GameCover), new PropertyMetadata(null, OnAnythingChanged));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(CoverSize), typeof(GameCover), new PropertyMetadata(CoverSize.Medium, OnAnythingChanged));

    // Any game works (CachedGame, SteamGame, ...), since they all share GameInfoInterface.
    public GameInfoInterface? Game
    {
        get => (GameInfoInterface?)GetValue(GameProperty);
        set => SetValue(GameProperty, value);
    }

    public CoverSize Size
    {
        get => (CoverSize)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    // Goes up each time a new image starts loading, so a slow old load can't overwrite a newer one.
    private int loadNumber;

    public GameCover()
    {
        InitializeComponent();
        UpdateView();
    }

    private static void OnAnythingChanged(DependencyObject cover, DependencyPropertyChangedEventArgs e) =>
        ((GameCover)cover).UpdateView();

    // Redraws the cover for the current Game and Size.
    private void UpdateView()
    {
        if (CoverBox == null)
            return; // still being created

        double width = CoverSizes.Width(Size);
        CoverBox.Width = width;
        CoverBox.Height = CoverSizes.Height(Size);

        // Name in the corner; text size grows with the cover (13 on Small up to 19 on Extra large).
        CoverTitle.Text = Game?.Title ?? "";
        CoverTitle.FontSize = Math.Max(13, width * 0.075);

        // Games that aren't installed anymore are shown faded, with the red badge (not faded) on top.
        bool notInstalled = Game != null && !Game.IsInstalled;
        CoverBox.Opacity = notInstalled ? 0.5 : 1.0;
        NotInstalledBadge.Visibility = notInstalled ? Visibility.Visible : Visibility.Collapsed;

        // Badge grows with the cover: 12 px text on Large like the old version, smaller on Small so it fits.
        double badgeText = Math.Clamp(width * 0.06, 9, 14);
        NotInstalledText.FontSize = badgeText;
        NotInstalledBadge.Padding = new Thickness(badgeText * 0.5);
        NotInstalledBadge.Margin = new Thickness(width * 0.05);

        // A CachedGame can have the user's own cover; any other game just has its ArtPath.
        string? art = Game is CachedGame cached ? cached.CoverPath : Game?.ArtPath;
        LoadImage(art, width);
    }

    // Redraws after the game itself was changed (e.g. a new cover picked in Settings > Games).
    public void Refresh() => UpdateView();

    // Loads the cover image from disk in the background. Until it's loaded (or for good if
    // there's no image) the dark box with the name shows instead.
    private async void LoadImage(string? artPath, double width)
    {
        int thisLoad = ++loadNumber;

        CoverImage.Source = null;

        if (string.IsNullOrEmpty(artPath) || !File.Exists(artPath))
            return;

        try
        {
            var bitmap = new BitmapImage
            {
                // Only decode as big as it's shown (x2 for high-DPI screens), not the full 600x900.
                // Keeps memory down when the library has lots of games.
                DecodePixelWidth = (int)(width * 2),
            };

            using FileStream file = File.OpenRead(artPath);
            await bitmap.SetSourceAsync(file.AsRandomAccessStream());

            if (thisLoad != loadNumber)
                return; // the game changed while this was loading

            CoverImage.Source = bitmap;
        }
        catch (Exception ex)
        {
            // Broken or unreadable image: the dark box with the name stays.
            Debug.WriteLine($"[GameCover] Couldn't load {artPath}: {ex.Message}");
        }
    }
}

using System; // needed to await Windows' pickers
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace ParadiseGameLauncher;


// The welcome: four pages explaining the app, with an optional SteamGridDB key and shortcut folder.
// MainWindow shows it on startup when settings.json's OnboardingVersion is lower than CurrentVersion,
// and when "Show welcome again" is pressed in Settings.
//     var welcome = new OnboardingDialog(services) { XamlRoot = Content.XamlRoot };
//     await welcome.ShowAsync();
//     if (welcome.WantsTour) ...
public sealed partial class OnboardingDialog : ContentDialog
{
    // Raise this when something worth showing is added to the welcome,
    // and everyone sees it once more (their OnboardingVersion is then lower).
    public const int CurrentVersion = 1;

    private readonly AppServices services;
    private readonly StackPanel[] pages;
    private int page;

    // True if "Show me around" was pressed on the last page.
    public bool WantsTour { get; private set; }

    public OnboardingDialog(AppServices services)
    {
        InitializeComponent();
        this.services = services;
        pages = [WelcomePage, CoversPage, FolderPage, DonePage];

        // Fill in what's already set (e.g. when opened again from Settings).
        ApiKeyBox.Password = services.Settings.SteamGridDbApiKey;
        ShowFolder();
        ShowPage(0);

        // A key pasted and then Skip pressed still counts.
        Closing += (_, _) => SaveApiKey();
    }

    // Shows one page and sets the buttons to match it.
    private void ShowPage(int index)
    {
        page = index;
        for (int i = 0; i < pages.Length; i++)
            pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;

        StepText.Text = $"{index + 1} of {pages.Length}";
        bool last = index == pages.Length - 1;

        PrimaryButtonText = last ? "Show me around" : "Next";
        SecondaryButtonText = index > 0 && !last ? "Back" : ""; // empty text hides the button
        CloseButtonText = last ? "Not now" : "Skip";
    }

    private void Next_Click(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (pages[page] == CoversPage)
            SaveApiKey();

        if (page == pages.Length - 1)
        {
            WantsTour = true; // "Show me around": let the dialog close
            return;
        }

        args.Cancel = true; // stay open and go to the next page
        ShowPage(page + 1);
    }

    private void Back_Click(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true;
        ShowPage(page - 1);
    }

    // Saves the key if it changed. The library is refreshed so the covers download straight away
    // (if the first scan is still running, it goes round once more when it's done).
    private void SaveApiKey()
    {
        string key = ApiKeyBox.Password.Trim();
        if (key.Length == 0 || key == services.Settings.SteamGridDbApiKey)
            return;

        services.Settings.SteamGridDbApiKey = key;
        services.SaveSettings();
        _ = services.Library.RefreshAsync();
    }

    // ---- Shortcut folder (same as the one in Settings) ----

    private void ShowFolder()
    {
        string folder = services.Settings.ManualShortcutFolder;
        FolderText.Text = folder.Length > 0 ? folder : "No folder chosen";
    }

    private async void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");

        // Desktop apps have to tell the picker which window it belongs to.
        WinRT.Interop.InitializeWithWindow.Initialize(picker, services.WindowHandle);

        StorageFolder? folder = await picker.PickSingleFolderAsync();
        if (folder == null)
            return; // cancelled

        services.Settings.ManualShortcutFolder = folder.Path;
        services.SaveSettings();
        ShowFolder();
        _ = services.Library.RefreshAsync(); // pick up the shortcuts in it
    }
}

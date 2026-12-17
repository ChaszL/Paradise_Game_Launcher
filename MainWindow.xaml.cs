using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ParadiseGameLauncher
{
    // The app window: nav bar (menu, logo, search, small rings) + the page area under it.
    public sealed partial class MainWindow : Window
    {
        // Settings, game list, launching, recently played and hardware readings, shared by every page.
        private readonly AppServices services;

        public MainWindow()
        {
            InitializeComponent();

            // Palm tree icon in the title bar (and the taskbar when run as a plain .exe).
            AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));

            // Dark title bar to match the app, even when Windows is in light mode.
            AppWindow.TitleBar.PreferredTheme = Microsoft.UI.Windowing.TitleBarTheme.Dark;

            services = new AppServices();
            services.WindowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this); // for the folder picker
            services.HardwareUpdated += ShowSmallRings;
            services.SettingsChanged += ApplyTheme;
            Closed += (_, _) => services.Dispose();

            ApplyTheme();
            ShowLibrary();

            // Startup flow: show the saved games instantly, then scan + get art in the background.
            // (The library page is already listening, so it redraws after each step.)
            services.Library.LoadFromCache();
            _ = services.Library.RefreshAsync();
        }

        // Nav bar background, logo and menu button colors from settings.
        private void ApplyTheme()
        {
            ThemeSettings theme = services.Settings.Theme;
            NavBar.Background = theme.NavBarBrush();
            SideMenu.PaneBackground = theme.NavBarBrush(); // side panel matches the nav bar
            LogoText.Foreground = theme.AccentBrush();
            MenuIcon.Foreground = theme.AccentBrush();
        }

        // Small rings in the nav bar, updated every hardware tick.
        private void ShowSmallRings(HardwareInfo info)
        {
            SmallCpuRing.Value = info.CPUValue;
            SmallRamRing.Value = info.RAMValue;
            SmallGpuRing.Value = info.GPUValue;
        }

        // ---- Pages ----

        private void ShowLibrary()
        {
            if (PageFrame.Content is not LibraryPage)
                PageFrame.Navigate(typeof(LibraryPage), services);
        }

        // ---- Side panel ----

        private void MenuButton_Click(object sender, RoutedEventArgs e) =>
            SideMenu.IsPaneOpen = !SideMenu.IsPaneOpen;

        private void LibraryMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ShowLibrary();
            SideMenu.IsPaneOpen = false;
        }

        private void SettingsMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (PageFrame.Content is not SettingsPage)
                PageFrame.Navigate(typeof(SettingsPage), services);
            SideMenu.IsPaneOpen = false;
        }

        // ---- Search and filter ----

        private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            ShowLibrary(); // typing while on another page jumps back to the library
            services.SetSearch(sender.Text);
        }

        // A filter was picked in the side panel. The panel stays open so you can try another.
        private void FilterChoices_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (services == null)
                return; // fires once while the window is still being created

            if (FilterChoices.SelectedItem is RadioButton { Tag: string tag } && Enum.TryParse(tag, out LibraryFilter filter))
            {
                ShowLibrary();
                services.SetFilter(filter);
            }
        }
    }
}

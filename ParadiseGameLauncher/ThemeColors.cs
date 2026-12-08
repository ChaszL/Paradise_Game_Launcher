using System;
using System.Globalization;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ParadiseGameLauncher;


// The app's colors, saved inside settings.json under "Theme".
// Colors are stored as hex text ("#RRGGBB", or "#AARRGGBB" to include transparency)
public class ThemeSettings
{
    // Default colors, used for new settings files and to replace invalid values.
    public const string DefaultBackground = "#121212";
    public const string DefaultNavBar = "#1E1E1E";
    public const string DefaultAccent = "#309CD0";

    // Background of the whole page.
    public string Background { get; set; } = DefaultBackground;

    // Background of the navbar.
    public string Navbar { get; set; } = DefaultNavBar;

    // Color of the logo text AND the menu button.
    public string Accent { get; set; } = DefaultAccent;

    // Brushes ready to use in the UI, e.g. NavBarPanel.Background = settings.Theme.NavBarBrush();
    public SolidColorBrush BackgroundBrush() => new(ThemeColors.FromHex(Background, DefaultBackground));
    public SolidColorBrush NavBarBrush() => new(ThemeColors.FromHex(Navbar, DefaultNavBar));
    public SolidColorBrush AccentBrush() => new(ThemeColors.FromHex(Accent, DefaultAccent));

    // Puts the default back for any color that isn't valid hex (e.g. a typo in settings.json).
    public void FixInvalidValues()
    {
        if (!ThemeColors.IsValidHex(Background)) Background = DefaultBackground;
        if (!ThemeColors.IsValidHex(Navbar)) Navbar = DefaultNavBar;
        if (!ThemeColors.IsValidHex(Accent)) Accent = DefaultAccent;
    }
}


// Helpers for turning hex text into colors and back.
public static class ThemeColors
{
    // True for "#RRGGBB" or "#AARRGGBB" (the # is optional).
    public static bool IsValidHex(string? hex) => TryParseHex(hex, out _);

    // Turns hex text into a Color. Uses the fallback if the text isn't a valid color.
    public static Color FromHex(string? hex, string fallbackHex)
    {
        if (TryParseHex(hex, out Color color))
            return color;

        TryParseHex(fallbackHex, out color);
        return color;
    }

    // Turns a Color back into "#RRGGBB" (or "#AARRGGBB" if it's see-through), e.g. after
    // the user picks one with a color picker, so it can be saved in settings.json.
    public static string ToHex(Color color) => color.A == 255
        ? $"#{color.R:X2}{color.G:X2}{color.B:X2}"
        : $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    // Does the actual parsing for "#RRGGBB" and "#AARRGGBB".
    public static bool TryParseHex(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        string digits = hex.Trim().TrimStart('#');
        if ((digits.Length != 6 && digits.Length != 8) ||
            !uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
        {
            return false;
        }

        // 6 digits has no transparency part, so make it fully solid.
        if (digits.Length == 6)
            value |= 0xFF000000;

        color = Color.FromArgb(
            (byte)(value >> 24),
            (byte)(value >> 16),
            (byte)(value >> 8),
            (byte)value);
        return true;
    }
}

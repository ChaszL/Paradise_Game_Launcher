using System.Globalization;
using System.Linq;
using System.Text;

namespace ParadiseGameLauncher;


// Search matching shared by the library search and Settings > Games search.
// Ignores case, punctuation, spaces and accents, and every typed word just has to appear
// somewhere in the title, in any order:
//   "cities skylines", "skylines cities", "CITIES:SKYLINES" -> "Cities: Skylines II"
//   "assassins creed"  -> "Assassin's Creed"
//   "pokemon"          -> "Pokémon"
public static class GameSearch
{
    public static bool Matches(string title, string search)
    {
        string[] words = search
            .Split(' ', System.StringSplitOptions.RemoveEmptyEntries)
            .Select(Simplify)
            .Where(word => word.Length > 0)
            .ToArray();

        // Nothing searchable typed (empty, or only punctuation): show everything.
        if (words.Length == 0)
            return true;

        string simpleTitle = Simplify(title);
        return words.All(simpleTitle.Contains);
    }

    // "Pokémon: Legends – Arceus™" -> "pokemonlegendsarceus"
    private static string Simplify(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c))
                result.Append(char.ToLowerInvariant(c));
            // Accent marks split off by FormD are not letters, so they're dropped here.
        }
        return result.ToString();
    }
}

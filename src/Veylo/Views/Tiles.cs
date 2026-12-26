using System.Globalization;
using System.Text;
using Veylo.Vault;

namespace Veylo.Views;

/// <summary>The letter and the colour of an item's tile. Both come from the item alone, so they never change by themselves.</summary>
internal static class Tiles
{
    static readonly string[] Small = ["tile tile-1", "tile tile-2", "tile tile-3", "tile tile-4", "tile tile-5"];

    static readonly string[] Big =
        ["tile tile-1 large", "tile tile-2 large", "tile tile-3 large", "tile tile-4 large", "tile tile-5 large"];

    /// <summary>The first letter or digit of a name as a capital; null for a name without one.</summary>
    public static string? Letter(string name)
    {
        // Composed first, so that a letter keeps its accents.
        foreach (var rune in name.Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune)) return Rune.ToUpper(rune, CultureInfo.InvariantCulture).ToString();
        }

        return null;
    }

    public static string Class(ItemKind kind, string name, bool large) => (large ? Big : Small)[Colour(kind, name)];

    // Each type has its colour. Logins, the most of a list, are told apart by their names.
    static int Colour(ItemKind kind, string name) => kind switch
    {
        ItemKind.Login => ByName(name),
        ItemKind.Card or ItemKind.DriversLicense => 1,
        ItemKind.BankAccount or ItemKind.SshKey => 2,
        ItemKind.Identity or ItemKind.Passport => 3,
        _ => 4,
    };

    // string.GetHashCode gives another number in every run.
    static int ByName(string name)
    {
        var sum = 2166136261u;
        foreach (var letter in name) sum = (sum ^ letter) * 16777619u;
        return (int)(sum % 5);
    }
}

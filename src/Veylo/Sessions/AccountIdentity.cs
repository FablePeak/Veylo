using System.Globalization;
using System.Text;
using Veylo.Vault;

namespace Veylo.Sessions;

/// <summary>
/// How an account tells itself apart when several share the screen: one or two letters, unique among the accounts on
/// this computer, on a soft tint of its own. The letters carry the identity and the tint only helps.
/// </summary>
public static class AccountIdentity
{
    /// <summary>The tints a person can pick for an account, by the key saved with it. The app names and paints them.</summary>
    public static IReadOnlyList<string> ColorKeys { get; } =
        ["indigo", "blue", "teal", "mint", "green", "yellow", "orange", "red", "pink", "purple", "brown", "gray"];

    /// <summary>The tints given out automatically, in this order.</summary>
    private static readonly string[] s_automatic =
        ["indigo", "orange", "green", "pink", "teal", "purple", "brown", "mint", "red", "yellow"];

    /// <summary>The longest label an avatar holds.</summary>
    public const int MaxLabelLength = 3;

    public static string Tint(SavedAccount account, IReadOnlyList<SavedAccount> accounts) =>
        account.BadgeColor is { } key && ColorKeys.Contains(key) ? key : AutomaticTint(account, accounts);

    public static string AutomaticTint(SavedAccount account, IReadOnlyList<SavedAccount> accounts) =>
        s_automatic[Math.Max(0, Position(account, accounts)) % s_automatic.Length];

    /// <summary>The letters chosen for the account, else the automatic ones.</summary>
    public static string Initials(SavedAccount account, IReadOnlyList<SavedAccount> accounts)
    {
        var label = account.BadgeLabel?.Trim();
        if (string.IsNullOrEmpty(label))
        {
            return AutomaticInitials(account, accounts);
        }

        var letters = new StringInfo(label);
        return letters.LengthInTextElements <= MaxLabelLength ? label : letters.SubstringByTextElements(0, MaxLabelLength);
    }

    /// <summary>One or two letters, unique among the accounts (ignoring any chosen labels).</summary>
    public static string AutomaticInitials(SavedAccount account, IReadOnlyList<SavedAccount> accounts)
    {
        var others = accounts.Where(other => other.Id != account.Id).ToList();
        var one = First(account);
        if (others.All(other => First(other) != one))
        {
            return one;
        }

        var two = one + Second(account);
        return others.All(other => First(other) + Second(other) != two)
            ? two
            : one + (Math.Max(0, Position(account, accounts)) + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static int Position(SavedAccount account, IReadOnlyList<SavedAccount> accounts)
    {
        for (var index = 0; index < accounts.Count; index++)
        {
            if (accounts[index].Id == account.Id)
            {
                return index;
            }
        }

        return 0;
    }

    /// <summary>The email's name part, split into runs of letters and of digits, before and after a "+tag".</summary>
    private static (List<string> Name, List<string> Tag, string Domain) Parts(SavedAccount account)
    {
        var pieces = account.Email.Split('@', 2, StringSplitOptions.RemoveEmptyEntries);
        var local = pieces.Length > 0 ? pieces[0] : account.Email;
        var tagged = local.Split('+', 2, StringSplitOptions.RemoveEmptyEntries);
        return (
            Runs(tagged.Length > 0 ? tagged[0] : local),
            tagged.Length > 1 ? Runs(tagged[1]) : [],
            pieces.Length > 1 ? pieces[1] : "");

        static List<string> Runs(string text)
        {
            var runs = new List<string>();
            var current = new StringBuilder();
            foreach (var character in text.Where(char.IsLetterOrDigit))
            {
                if (current.Length > 0 && char.IsDigit(current[^1]) != char.IsDigit(character))
                {
                    runs.Add(current.ToString());
                    current.Clear();
                }

                current.Append(character);
            }

            if (current.Length > 0)
            {
                runs.Add(current.ToString());
            }

            return runs;
        }
    }

    private static string First(SavedAccount account)
    {
        var (name, tag, _) = Parts(account);
        var pick = name.FirstOrDefault() ?? tag.FirstOrDefault() ?? account.Email;
        return pick.Length > 0 ? pick[..1].ToUpperInvariant() : "?";
    }

    /// <summary>What tells two same-letter accounts apart: the +tag, else the name's last part, else the domain.</summary>
    private static string Second(SavedAccount account)
    {
        var (name, tag, domain) = Parts(account);
        var pick = tag.FirstOrDefault() ?? (name.Count > 1 ? name[^1] : domain);
        return pick.Length > 0 ? pick[..1].ToUpperInvariant() : "";
    }
}

using System.Runtime.CompilerServices;
using Veylo.Services;
using Veylo.Vault;

namespace Veylo.Search;

/// <summary>The text of an item as searching compares it, made once per item.</summary>
public sealed class SearchableItem
{
    static readonly ConditionalWeakTable<VaultItem, SearchableItem> Cache = [];

    SearchableItem(VaultItem item)
    {
        Name = TextFold.Fold(item.Name);
        Username = item.Username is { } user ? TextFold.Fold(user) : "";
        Host = item.Host is { } host ? TextFold.Fold(host) : "";
        Websites = FoldWebsites(item.Websites);
    }

    // Most URLs are already lowercase ASCII. Keep the login's read-only list unless a
    // search spelling differs, then copy once for all the sites on that login.
    static IReadOnlyList<string> FoldWebsites(IReadOnlyList<string> sites)
    {
        string[]? changed = null;
        for (var i = 0; i < sites.Count; i++)
        {
            var folded = TextFold.Fold(sites[i]);
            if (folded == sites[i]) continue;
            changed ??= [.. sites];
            changed[i] = folded;
        }
        return changed ?? sites;
    }

    public string Name { get; }

    public string Username { get; }

    public string Host { get; }

    public IReadOnlyList<string> Websites { get; }

    public static SearchableItem Of(VaultItem item) => Cache.GetValue(item, i => new SearchableItem(i));

    /// <summary>Whether every word is in the name, the username or a website, in any order.</summary>
    public bool HasEvery(IReadOnlyList<string> words)
    {
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            if (!Name.Contains(word, StringComparison.Ordinal)
                && !Username.Contains(word, StringComparison.Ordinal)
                && !Host.Contains(word, StringComparison.Ordinal)
                && !WebsiteContains(word))
            {
                return false;
            }
        }

        return true;
    }

    bool WebsiteContains(string word)
    {
        for (var i = 0; i < Websites.Count; i++)
        {
            if (Websites[i].Contains(word, StringComparison.Ordinal)) return true;
        }

        return false;
    }
}

/// <summary>The search field's filters in the vault: which vault a word names, and what to offer while it is typed.</summary>
public static class VaultSearch
{
    public const string Personal = "personal";

    static readonly string[] AllWords = ["all", "any", "every", "everything"];
    static readonly string[] PersonalWords = ["personal", "my", "mine", "me", "own", "private"];
    static readonly ItemKind[] Types =
    [
        ItemKind.Login, ItemKind.Card, ItemKind.Identity, ItemKind.Note, ItemKind.SshKey,
        ItemKind.BankAccount, ItemKind.DriversLicense, ItemKind.Passport,
    ];

    public static bool InVault(VaultItem item, string? vault) => vault switch
    {
        null => true,
        Personal => item.OrganizationId is null,
        _ => item.OrganizationId == vault,
    };

    /// <summary>The first name that is the typed one, starts with it, or holds it.</summary>
    public static T? Match<T>(IReadOnlyList<T> candidates, Func<T, string> name, string typed)
        where T : class
    {
        var wanted = TextFold.Fold(typed);
        return candidates.FirstOrDefault(c => name(c) == typed)
            ?? candidates.FirstOrDefault(c => string.Equals(name(c), typed, StringComparison.OrdinalIgnoreCase))
            ?? candidates.FirstOrDefault(c => TextFold.Fold(name(c)) == wanted)
            ?? candidates.FirstOrDefault(c => TextFold.Fold(name(c)).StartsWith(wanted, StringComparison.Ordinal))
            ?? candidates.FirstOrDefault(c => TextFold.Fold(name(c)).Contains(wanted, StringComparison.Ordinal));
    }

    /// <summary>
    /// The filters and the vault with the token on, or null when it names no folder or vault here: it then stays search
    /// text.
    /// </summary>
    public static (SearchFilters Filters, string? Vault)? Apply(
        SearchToken token, SearchFilters filters, string? vault,
        IReadOnlyList<string> folders, IReadOnlyList<Grouping> organizations)
    {
        switch (token)
        {
            case SearchToken.Folder folder:
                return Match(folders, path => path, folder.Name) is { } found
                    ? (filters with { Folder = found }, vault)
                    : null;
            case SearchToken.InVault typed:
                var word = TextFold.Fold(typed.Name);
                if (AllWords.Contains(word)) return (filters, null);
                if (PersonalWords.Contains(word)) return (filters, Personal);
                return Match(organizations, o => o.Name, typed.Name) is { } organization
                    ? (filters, organization.Id)
                    : null;
            default:
                return (filters.With(token), vault);
        }
    }

    /// <summary>Filters to offer for the word being typed, so that the tokens can be learned by typing.</summary>
    public static IReadOnlyList<SearchToken> Suggestions(
        string query, SearchFilters filters, IReadOnlyList<string> folders, IReadOnlyList<Grouping> organizations)
    {
        if (query.EndsWith(' ') || SearchToken.Words(query) is not [.., var last]) return [];
        var typed = Plain(last);
        if (typed.StartsWith('#')) typed = "folder:" + typed[1..];
        var colon = typed.IndexOf(':');
        if (colon < 0) return [];
        var key = typed[..colon] switch
        {
            "kind" or "t" => "type",
            "f" => "folder",
            "in" or "org" or "v" => "vault",
            var other => other,
        };
        typed = key + typed[colon..];

        IEnumerable<SearchToken> candidates =
        [
            .. Types.Select(kind => new SearchToken.OfType(kind)),
            new SearchToken.Favorites(), new SearchToken.HasCode(), new SearchToken.HasPasskey(), new SearchToken.HasIssue(),
            .. folders.Select(folder => new SearchToken.Folder(folder)),
        ];
        if (organizations.Count > 0)
        {
            candidates = candidates.Concat(
                [new SearchToken.InVault(Personal), .. organizations.Select(o => new SearchToken.InVault(o.Name))]);
        }

        var on = filters.Tokens.ToHashSet();
        // Enter accepts the first suggestion. Prefer the spelling the user typed, just as Space does.
        var named = SearchToken.Read(last);
        if (named is SearchToken.Folder or SearchToken.InVault)
        {
            var spelling = named.Text;
            var exact = candidates.FirstOrDefault(c => c == named)
                ?? candidates.FirstOrDefault(c => string.Equals(c.Text, spelling, StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
            {
                // Repeating the active folder must not select its next near match.
                on.Remove(exact);
                candidates = candidates.Where(c => c != exact).Prepend(exact);
            }
        }

        return [.. candidates.Where(c => !on.Contains(c) && Plain(c.Text).StartsWith(typed, StringComparison.Ordinal)).Take(8)];

        static string Plain(string text) => TextFold.Fold(text).Replace("\"", "");
    }
}

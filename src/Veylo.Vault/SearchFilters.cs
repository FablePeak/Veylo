using System.Text;
using System.Text.Json.Serialization;

namespace Veylo.Vault;

/// <summary>
/// What the item list is narrowed to besides the typed text. It is kept between launches.
/// Each one can be typed as a token in the search field or picked from the filter menu.
/// </summary>
public sealed record SearchFilters
{
    [JsonConverter(typeof(JsonStringEnumConverter<ItemKind>))]
    public ItemKind? Type { get; init; }

    /// <summary>A folder path as the sidebar shows it ("Work/Servers"); its subfolders count too.</summary>
    public string? Folder { get; init; }

    public bool Favorites { get; init; }

    public bool HasCode { get; init; }

    public bool HasPasskey { get; init; }

    /// <summary>A weak or reused password.</summary>
    public bool HasIssue { get; init; }

    [JsonIgnore]
    public bool IsEmpty => this == new SearchFilters();

    /// <summary>How many filters are on.</summary>
    [JsonIgnore]
    public int Count => Tokens.Count;

    /// <summary>The filters that are on, as tokens, in the order the chips show them.</summary>
    [JsonIgnore]
    public IReadOnlyList<SearchToken> Tokens
    {
        get
        {
            List<SearchToken> tokens = [];
            if (Type is { } type) tokens.Add(new SearchToken.OfType(type));
            if (Folder is { } folder) tokens.Add(new SearchToken.Folder(folder));
            if (Favorites) tokens.Add(new SearchToken.Favorites());
            if (HasCode) tokens.Add(new SearchToken.HasCode());
            if (HasPasskey) tokens.Add(new SearchToken.HasPasskey());
            if (HasIssue) tokens.Add(new SearchToken.HasIssue());
            return tokens;
        }
    }

    /// <summary>With the token's filter on. A vault token is the caller's to keep.</summary>
    public SearchFilters With(SearchToken token) => token switch
    {
        SearchToken.OfType type => this with { Type = type.Kind },
        SearchToken.Folder folder => this with { Folder = folder.Name },
        SearchToken.InVault => this,
        SearchToken.Favorites => this with { Favorites = true },
        SearchToken.HasCode => this with { HasCode = true },
        SearchToken.HasPasskey => this with { HasPasskey = true },
        SearchToken.HasIssue => this with { HasIssue = true },
    };

    /// <summary>With the token's filter off.</summary>
    public SearchFilters Without(SearchToken token) => token switch
    {
        SearchToken.OfType => this with { Type = null },
        SearchToken.Folder => this with { Folder = null },
        SearchToken.InVault => this,
        SearchToken.Favorites => this with { Favorites = false },
        SearchToken.HasCode => this with { HasCode = false },
        SearchToken.HasPasskey => this with { HasPasskey = false },
        SearchToken.HasIssue => this with { HasIssue = false },
    };

    /// <param name="hasIssue">Whether an item's password is weak or reused.</param>
    public bool Matches(VaultItem item, Func<VaultItem, bool> hasIssue) =>
        (Type is null || item.Kind == Type)
        && (Folder is null || item.FolderName == Folder
            || item.FolderName?.StartsWith(Folder + "/", StringComparison.Ordinal) == true)
        && (!Favorites || item.Favorite)
        && (!HasCode || item.HasTotp)
        && (!HasPasskey || item.HasPasskey)
        && (!HasIssue || hasIssue(item));
}

/// <summary>One filter typed into the search field.</summary>
public closed record SearchToken
{
    private SearchToken()
    {
    }

    public sealed record OfType(ItemKind Kind) : SearchToken;

    /// <summary>A folder name as typed; the caller matches it to a folder.</summary>
    public sealed record Folder(string Name) : SearchToken;

    /// <summary>A vault as typed: "personal", "all" or an organization's name; the caller matches it.</summary>
    public sealed record InVault(string Name) : SearchToken;

    public sealed record Favorites : SearchToken;

    public sealed record HasCode : SearchToken;

    public sealed record HasPasskey : SearchToken;

    public sealed record HasIssue : SearchToken;

    /// <summary>The way it is typed.</summary>
    public string Text => this switch
    {
        OfType type => "type:" + TypeName(type.Kind),
        Folder folder => "folder:" + Quoted(folder.Name),
        InVault vault => "vault:" + Quoted(vault.Name),
        Favorites => "is:favorite",
        HasCode => "has:otp",
        HasPasskey => "has:passkey",
        HasIssue => "is:weak",
    };

    static string TypeName(ItemKind kind) => kind switch
    {
        ItemKind.Login => "login",
        ItemKind.Card => "card",
        ItemKind.Identity => "identity",
        ItemKind.Note => "note",
        ItemKind.SshKey => "ssh",
        ItemKind.BankAccount => "bank",
        ItemKind.DriversLicense => "license",
        ItemKind.Passport => "passport",
        _ => "unsupported",
    };

    static string Quoted(string value) => value.Contains(' ') ? "\"" + value + "\"" : value;

    static ItemKind? KindNamed(string name) => name switch
    {
        "login" or "logins" or "password" or "passwords" => ItemKind.Login,
        "card" or "cards" => ItemKind.Card,
        "identity" or "identities" or "id" => ItemKind.Identity,
        "note" or "notes" or "securenote" => ItemKind.Note,
        "ssh" or "sshkey" or "sshkeys" or "key" or "keys" => ItemKind.SshKey,
        "bank" or "banks" or "bankaccount" or "bankaccounts" => ItemKind.BankAccount,
        "license" or "licenses" or "licence" or "licences" or "driverslicense" or "driverslicence"
            or "driverlicense" or "driverlicence" or "dl" => ItemKind.DriversLicense,
        "passport" or "passports" => ItemKind.Passport,
        _ => null,
    };

    /// <summary>One word as a token, or null when it is plain search text.</summary>
    public static SearchToken? Read(string word)
    {
        if (word.Length > 1 && word[0] == '#') return new Folder(word[1..]);

        var colon = word.IndexOf(':');
        if (colon < 0) return null;
        var key = word[..colon].ToLowerInvariant();
        var value = word[(colon + 1)..];
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') value = value[1..^1];
        var plain = value.ToLowerInvariant().Replace("-", "").Replace("_", "");

        return key switch
        {
            "type" or "kind" or "t" => KindNamed(plain) is { } kind ? new OfType(kind) : null,
            "folder" or "f" => value.Length > 0 ? new Folder(value) : null,
            "vault" or "org" or "in" or "v" => value.Length > 0 ? new InVault(value) : null,
            "is" or "has" => plain switch
            {
                "fav" or "favorite" or "favourite" or "favorites" or "favourites" or "starred" or "star" => new Favorites(),
                "otp" or "totp" or "code" or "codes" or "2fa" or "onetimecode" => new HasCode(),
                "passkey" or "passkeys" or "fido2" or "webauthn" => new HasPasskey(),
                "weak" or "reused" or "exposed" or "breached" or "issue" or "issues" or "risk" or "risky" or "watchtower"
                    => new HasIssue(),
                _ => null,
            },
            _ => null,
        };
    }

    /// <summary>Splits typed text into words, keeping a quoted value whole. An unclosed quote runs to the end.</summary>
    public static IReadOnlyList<string> Words(string raw)
    {
        List<string> words = [];
        var current = new StringBuilder();
        var quoted = false;
        foreach (var c in raw)
        {
            if (c == ' ' && !quoted)
            {
                if (current.Length > 0) words.Add(current.ToString());
                current.Clear();
            }
            else
            {
                if (c == '"') quoted = !quoted;
                current.Append(c);
            }
        }

        if (current.Length > 0) words.Add(current.ToString());
        return words;
    }

    /// <summary>
    /// The finished tokens in typed text, and what is left as search text. With <paramref name="finishedOnly"/> a token
    /// counts once a space follows it, so "type:c" is not taken while it is typed. <paramref name="accepts"/> can turn
    /// one down (a folder that does not exist): it stays text.
    /// </summary>
    public static (IReadOnlyList<SearchToken> Tokens, string Text) Extract(
        string raw, bool finishedOnly = true, Func<SearchToken, bool>? accepts = null)
    {
        List<string> words = [.. Words(raw)];
        string? last = null;
        if (finishedOnly && (!raw.EndsWith(' ') || raw.Count(c => c == '"') % 2 == 1) && words.Count > 0)
        {
            last = words[^1];
            words.RemoveAt(words.Count - 1);
        }

        List<SearchToken> tokens = [];
        List<string> kept = [];
        foreach (var word in words)
        {
            if (Read(word) is { } token && accepts?.Invoke(token) != false) tokens.Add(token);
            else kept.Add(word);
        }

        var text = string.Join(' ', kept);
        if (last is not null) text += (text.Length == 0 ? "" : " ") + last;
        else if (finishedOnly && text.Length > 0 && raw.EndsWith(' ')) text += " ";
        return (tokens, text);
    }
}

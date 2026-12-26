using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.Search;

/// <summary>
/// What the palette's query asks for: plain words, plus the scopes <c>&gt;</c> (commands only), <c>#folder</c>,
/// <c>@account</c> and <c>login:</c>, <c>card:</c> and the like. A <c>#…</c> or <c>@…</c> that names no folder or account
/// stays part of the text, so searching for "@gmail" still works.
/// </summary>
public sealed record PaletteQuery
{
    public string Text { get; private init; } = "";

    public bool CommandsOnly { get; private init; }

    /// <summary>A folder path, as the sidebar shows it.</summary>
    public string? Folder { get; private init; }

    public string? AccountId { get; private init; }

    public ItemKind? Kind { get; private init; }

    public bool HasScope => CommandsOnly || Folder is not null || AccountId is not null || Kind is not null;

    static ItemKind? KindNamed(string name) => name switch
    {
        "login" or "logins" => ItemKind.Login,
        "card" or "cards" => ItemKind.Card,
        "note" or "notes" => ItemKind.Note,
        "identity" or "identities" => ItemKind.Identity,
        "ssh" or "key" or "keys" => ItemKind.SshKey,
        _ => null,
    };

    public static PaletteQuery Parse(
        string raw, IReadOnlyList<string> folders, IReadOnlyList<(string Id, string Email)> accounts)
    {
        var text = raw.Trim();
        var query = new PaletteQuery();
        if (text.StartsWith('>'))
        {
            query = query with { CommandsOnly = true };
            text = text[1..];
        }

        List<string> words = [];
        foreach (var token in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length > 1 && token[0] == '#' && query.Folder is null
                && VaultSearch.Match(folders, path => path, token[1..]) is { } folder)
            {
                query = query with { Folder = folder };
            }
            else if (token.Length > 1 && token[0] == '@' && query.AccountId is null
                && VaultSearch.Match([.. accounts.Select(a => Tuple.Create(a.Id, a.Email))], a => a.Item2, token[1..]) is { } account)
            {
                query = query with { AccountId = account.Item1 };
            }
            else if (token.Length > 1 && token[^1] == ':' && query.Kind is null
                && KindNamed(token[..^1].ToLowerInvariant()) is { } kind)
            {
                query = query with { Kind = kind };
            }
            else
            {
                words.Add(token);
            }
        }

        return query with { Text = string.Join(' ', words) };
    }

    /// <summary>Whether an item is inside the scopes; the text is ranked separately.</summary>
    public bool Admits(VaultItem item) =>
        (Kind is null || item.Kind == Kind)
        && (AccountId is null || item.AccountId == AccountId)
        && (Folder is null || item.FolderName == Folder
            || item.FolderName?.StartsWith(Folder + "/", StringComparison.Ordinal) == true);
}

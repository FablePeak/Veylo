using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault;

public enum CustomFieldKind
{
    Text = 0,
    Hidden = 1,
    Boolean = 2,
    Linked = 3,
}

/// <summary>One custom field of an item.</summary>
public sealed record CustomField(string Name, string Value, CustomFieldKind Kind)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Kind)).Append(" = ").Append(Kind);
        return true;
    }
}

/// <summary>The folder an item moves to; a null id moves it out of any folder.</summary>
public readonly record struct FolderChoice(string? Id);

/// <summary>A new signature counter for the passkey with this credential id.</summary>
public sealed record PasskeyCounter(string CredentialId, int Counter);

/// <summary>
/// What the user can change on an item. Null means "leave as it is"; an empty string clears the field. The values are
/// secrets, so it does not print them.
/// </summary>
public sealed record CipherEdit
{
    private static readonly IReadOnlyDictionary<string, string> s_none = new Dictionary<string, string>();

    public string? Name { get; init; }

    public string? Notes { get; init; }

    public string? Username { get; init; }

    public string? Password { get; init; }

    public string? Totp { get; init; }

    /// <summary>Replaces the first website only; an empty string removes it.</summary>
    public string? Uri { get; init; }

    /// <summary>Replaces every website. Null leaves them; an empty list clears them.</summary>
    public IReadOnlyList<string>? Uris { get; init; }

    /// <summary>
    /// With <see cref="Uris"/>: the match detection of each website that is not on the default. Null keeps what each
    /// one has.
    /// </summary>
    public IReadOnlyDictionary<string, UriMatch>? UriMatches { get; init; }

    public bool? Favorite { get; init; }

    public FolderChoice? Folder { get; init; }

    /// <summary>
    /// Card, identity, SSH key or document properties by their API names ("number", "firstName", "iban"). Only the
    /// names present are changed; an empty string clears that property.
    /// </summary>
    public IReadOnlyDictionary<string, string> Properties { get; init; } = s_none;

    /// <summary>Replaces the text, hidden and boolean custom fields. Linked fields are kept as they are.</summary>
    public IReadOnlyList<CustomField>? CustomFields { get; init; }

    /// <summary>Replaces the login's passkey (Bitwarden keeps one per login).</summary>
    public PasskeyCredential? Passkey { get; init; }

    public PasskeyCounter? PasskeyCounter { get; init; }

    /// <summary>Ask for the master password before showing or using the item's secrets.</summary>
    public bool? Reprompt { get; init; }

    public bool Equals(CipherEdit? other) =>
        other is not null
        && Name == other.Name && Notes == other.Notes && Username == other.Username && Password == other.Password
        && Totp == other.Totp && Uri == other.Uri && Favorite == other.Favorite && Folder == other.Folder
        && Passkey == other.Passkey && PasskeyCounter == other.PasskeyCounter && Reprompt == other.Reprompt
        && Same(Uris, other.Uris) && Same(CustomFields, other.CustomFields)
        && Same(UriMatches, other.UriMatches) && Same(Properties, other.Properties);

    public override int GetHashCode() => HashCode.Combine(Name, Username, Uri, Favorite, Folder, Reprompt);

    private static bool Same<T>(IReadOnlyList<T>? one, IReadOnlyList<T>? other) =>
        one is null ? other is null : other is not null && one.SequenceEqual(other);

    private static bool Same<T>(IReadOnlyDictionary<string, T>? one, IReadOnlyDictionary<string, T>? other) =>
        one is null
            ? other is null
            : other is not null && one.Count == other.Count && one.All(entry =>
                other.TryGetValue(entry.Key, out var value) && EqualityComparer<T>.Default.Equals(entry.Value, value));

    private bool PrintMembers(StringBuilder builder) => false;
}

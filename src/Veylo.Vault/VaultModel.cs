using System.Globalization;
using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>Bitwarden's item types as this client shows them. The numbers are the server's.</summary>
public enum ItemKind
{
    /// <summary>A type, or a shape, this client cannot read. Only its metadata is kept.</summary>
    Unsupported = 0,
    Login = 1,
    Note = 2,
    Card = 3,
    Identity = 4,
    SshKey = 5,
    BankAccount = 6,
    DriversLicense = 7,
    Passport = 8,
}

/// <summary>The labels of the rows this client makes up itself. The app words them.</summary>
public enum FieldLabel
{
    Name,
    CardNumber,
    Cardholder,
    Expires,
    SecurityCode,
    Email,
    Phone,
    Company,
    Username,
    Address,
    NationalId,
    PassportNumber,
    LicenseNumber,
    PublicKey,
    Fingerprint,
    PrivateKey,
    Password,
    AuthenticatorKey,
    Website,
    Notes,
    CustomField,
}

/// <summary>What a row of an item is called.</summary>
public closed record FieldName
{
    public sealed record Known(FieldLabel Label) : FieldName;

    /// <summary>
    /// A property of a bank account, driver's licence or passport, by its API name: also one a newer server added,
    /// which the app words from the name itself.
    /// </summary>
    public sealed record Property(string Key) : FieldName;

    /// <summary>The name the user gave a custom field.</summary>
    public sealed record Custom(string Text) : FieldName;
}

/// <summary>One row of an item's details. It does not print its value.</summary>
public sealed record ItemField(
    /// <summary>Unique among an item's fields, so that two custom fields with the same name can both be shown.</summary>
    string Id,
    FieldName Name,
    string Value,
    /// <summary>Masked until revealed.</summary>
    bool Secret = false,
    bool Monospaced = false,
    /// <summary>A yes-or-no custom field: <see cref="Value"/> is "true" or "false".</summary>
    bool IsBoolean = false)
{
    public static ItemField Of(FieldLabel label, string value, bool secret = false, bool monospaced = false) =>
        new(label.ToString(), new FieldName.Known(label), value, secret, monospaced);

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Id)).Append(" = ").Append(Id);
        return true;
    }
}

/// <summary>A file attached to an item. Its contents are fetched and decrypted on demand.</summary>
public sealed record VaultAttachment(
    string Id,
    string FileName,
    long Size,
    /// <summary>The size as the server words it, or null.</summary>
    string? SizeName,
    string? Url,
    /// <summary>The file's own key, still encrypted; null for a very old one, which the item's key opens.</summary>
    string? WrappedKey);

/// <summary>An earlier password of a login. It does not print it.</summary>
public sealed record PastPassword(string Password, DateTimeOffset? Date)
{
    private bool PrintMembers(StringBuilder builder) => false;
}

/// <summary>A decrypted item, ready to show. It holds secrets, so it prints only its id and type.</summary>
public sealed record VaultItem
{
    public required string Id { get; init; }

    /// <summary>The saved account the item belongs to: several can be unlocked at once.</summary>
    public string AccountId { get; init; } = "";

    public ItemKind Kind { get; init; } = ItemKind.Login;

    /// <summary>The server's type of an item this client cannot read.</summary>
    public int? UnsupportedType { get; init; }

    public bool IsSupported => Kind != ItemKind.Unsupported;

    public required string Name { get; init; }

    public string? Username { get; init; }

    /// <summary>The host of the first website, when it has a scheme.</summary>
    public string? Host { get; init; }

    public string? Password { get; init; }

    public Totp? Totp { get; init; }

    public string? TotpSecret { get; init; }

    public string? Notes { get; init; }

    /// <summary>The first website. The full list is <see cref="Uris"/>.</summary>
    public string? Uri { get; init; }

    /// <summary>Every website of the login, in order.</summary>
    public IReadOnlyList<string> Uris { get; init; } = [];

    /// <summary>The match detection of the websites that have one set. The others use the default, the base domain.</summary>
    public IReadOnlyDictionary<string, UriMatch> UriMatches { get; init; } = EmptyMatches;

    public bool Favorite { get; init; }

    public bool HasPasskey { get; init; }

    public string? FolderId { get; init; }

    /// <summary>The decrypted folder name, such as "Work/Servers" (nested by "/").</summary>
    public string? FolderName { get; init; }

    /// <summary>Matches a folder and its descendants without constructing a prefix for each item.</summary>
    public bool IsInFolder(string path) => FolderName is { } name
        && name.StartsWith(path, StringComparison.Ordinal)
        && (name.Length == path.Length || name[path.Length] == '/');

    public bool IsDeleted { get; init; }

    /// <summary>When it went to the Trash.</summary>
    public DateTimeOffset? Deleted { get; init; }

    /// <summary>When it was archived: still in the vault, but out of the lists, search and filling in.</summary>
    public DateTimeOffset? Archived { get; init; }

    public bool IsArchived => Archived is not null;

    public string? OrganizationId { get; init; }

    public IReadOnlyList<string> CollectionIds { get; init; } = [];

    public DateTimeOffset? Revised { get; init; }

    public DateTimeOffset? Created { get; init; }

    public DateTimeOffset? PasswordRevised { get; init; }

    /// <summary>How many other items share this password.</summary>
    public int ReuseCount { get; init; }

    /// <summary>Ask for the master password before showing or using its secrets.</summary>
    public bool Reprompt { get; init; }

    /// <summary>Earlier passwords, newest first.</summary>
    public IReadOnlyList<PastPassword> PasswordHistory { get; init; } = [];

    /// <summary>The rows of a card, identity, SSH key or document, then the custom fields, in display order.</summary>
    public IReadOnlyList<ItemField> Fields { get; init; } = [];

    /// <summary>Card, identity, SSH key and document properties by API name, for editing.</summary>
    public IReadOnlyDictionary<string, string> Properties { get; init; } = EmptyProperties;

    public IReadOnlyList<CustomField> CustomFields { get; init; } = [];

    public IReadOnlyList<PasskeyCredential> Passkeys { get; init; } = [];

    public IReadOnlyList<VaultAttachment> Attachments { get; init; } = [];

    /// <summary>The item's own key, still encrypted, to open its attachments.</summary>
    public string? WrappedKey { get; init; }

    public bool HasTotp => Totp is not null;

    /// <summary>The websites to show and edit.</summary>
    public IReadOnlyList<string> Websites
    {
        get
        {
            // Decoded logins normally have no blank entries. Search and Watchtower both
            // read this list for every login, so only copy it when filtering is necessary.
            var sites = Uris;
            for (var i = 0; i < sites.Count; i++)
            {
                if (sites[i].Length != 0) continue;
                sites = [.. Uris.Where(site => site.Length > 0)];
                break;
            }
            return sites.Count > 0 ? sites : Uri is { Length: > 0 } first ? [first] : [];
        }
    }

    /// <summary>The website as an address to open or copy, adding https:// to a bare host.</summary>
    public Uri? WebsiteLink => (Uri ?? Host) is { Length: > 0 } address ? WebAddress.Link(address) : null;

    /// <summary>Where the login connects when its first website is <c>ssh://root@web-1</c>: a server, not a page.</summary>
    public Uri? SshLink => WebsiteLink is { Scheme: "ssh" } link ? link : null;

    /// <summary>
    /// The host of each web page, for matching a page to this login. A server's <c>ssh://</c> address is not one: its
    /// password has no place on a site with the same host.
    /// </summary>
    public IReadOnlyList<string> Hosts
    {
        get
        {
            var websites = Websites;
            if (websites.Count == 0)
            {
                return Host is { } host ? [host.ToLowerInvariant()] : [];
            }

            return
            [
                .. websites.Select(site => WebAddress.Page(site)?.Host.ToLowerInvariant())
                    .OfType<string>()
                    .Distinct(StringComparer.Ordinal),
            ];
        }
    }

    private static IReadOnlyDictionary<string, UriMatch> EmptyMatches { get; } = new Dictionary<string, UriMatch>();

    private static IReadOnlyDictionary<string, string> EmptyProperties { get; } = new Dictionary<string, string>();

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Id)).Append(" = ").Append(Id).Append(", ").Append(nameof(Kind)).Append(" = ").Append(Kind);
        return true;
    }
}

/// <summary>A folder, organization or collection, as the sidebar shows it.</summary>
public sealed record Grouping(string Id, string Name)
{
    public IReadOnlyList<Grouping> Children { get; init; } = [];

    public string? AccountId { get; init; }

    public bool CanWrite { get; init; }

    public bool CanManage { get; init; }
}

/// <summary>What a Send carries.</summary>
public enum SendKind
{
    Text,
    File,
    Item,
}

/// <summary>A decrypted Send of one of the accounts. It does not print its content.</summary>
public sealed record SendItem
{
    public required string Id { get; init; }

    public required string AccountId { get; init; }

    public required string AccessId { get; init; }

    public required SendKind Kind { get; init; }

    public required string Name { get; init; }

    public string? Notes { get; init; }

    public string? Text { get; init; }

    public bool HideText { get; init; }

    public string? FileName { get; init; }

    public string? SizeName { get; init; }

    /// <summary>The server's id of a file Send's contents, needed to download them.</summary>
    public string? FileId { get; init; }

    /// <summary>The decrypted rows of an item Send.</summary>
    public IReadOnlyList<ItemField> ItemFields { get; init; } = [];

    /// <summary>Goes into the link's fragment; the Send key is derived from it.</summary>
    public required byte[] KeyMaterial { get; init; }

    public int AccessCount { get; init; }

    public int? MaxAccessCount { get; init; }

    public bool HasPassword { get; init; }

    /// <summary>A <see cref="SendAuthType"/> value.</summary>
    public int AuthType { get; init; } = SendAuthType.None;

    public bool HideEmail { get; init; }

    public bool Disabled { get; init; }

    public DateTimeOffset? DeletionDate { get; init; }

    public DateTimeOffset? ExpirationDate { get; init; }

    public bool IsExpired(DateTimeOffset now) => ExpirationDate <= now || DeletionDate <= now;

    public bool IsUsedUp => AccessCount >= MaxAccessCount;

    /// <summary>
    /// The server hands out a Send's file only the way a recipient gets it, so one that no longer opens cannot be
    /// downloaded by its owner either, nor can one that asks for an emailed code.
    /// </summary>
    public bool CanDownloadFile(DateTimeOffset now) =>
        Kind == SendKind.File && FileId is not null && !Disabled && !IsExpired(now) && !IsUsedUp
        && AuthType is SendAuthType.None or SendAuthType.Password;

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Id)).Append(" = ").Append(Id);
        return true;
    }
}

public static class VaultModelExtensions
{
    /// <summary>
    /// The collection a new item goes in when there is no real choice: the only one this account can write to. Null
    /// when there are several (the user picks) or none.
    /// </summary>
    public static string? SoleWritableCollection(this IEnumerable<Grouping> collections)
    {
        var writable = collections.Where(collection => collection.CanWrite).Take(2).ToList();
        return writable.Count == 1 ? writable[0].Id : null;
    }

    /// <summary>
    /// The rows for the detail pane: blank values are left out, so that leftover empty custom fields do not stack, and
    /// same-named fields that have values keep distinct ids.
    /// </summary>
    public static IReadOnlyList<ItemField> ForDetailDisplay(this IReadOnlyList<ItemField> fields) =>
    [
        .. fields.Select((field, index) => field with { Id = string.Create(CultureInfo.InvariantCulture, $"{index}\u001E{field.Id}") })
            .Where(field => !string.IsNullOrWhiteSpace(field.Value)),
    ];

    /// <summary>A card number in the groups it is read in: 4-6-5 (American Express), 4-6-4 (Diners), else fours.</summary>
    public static string FormattedAsCardNumber(this string number)
    {
        var digits = new string([.. number.Where(char.IsDigit)]);
        if (digits.Length == 0)
        {
            return number;
        }

        int[] groups = digits.Length switch
        {
            15 => [4, 6, 5],
            14 => [4, 6, 4],
            var length => [.. Enumerable.Repeat(4, (length + 3) / 4)],
        };
        var parts = new List<string>(groups.Length);
        var start = 0;
        foreach (var size in groups)
        {
            if (start >= digits.Length)
            {
                break;
            }

            var end = Math.Min(start + size, digits.Length);
            parts.Add(digits[start..end]);
            start = end;
        }

        return string.Join(' ', parts);
    }

    /// <summary>The current code in two groups, for reading aloud and typing: "621 115".</summary>
    public static string DisplayCode(this Totp totp, DateTimeOffset at)
    {
        var code = totp.Code(at);
        return $"{code[..(code.Length / 2)]} {code[(code.Length / 2)..]}";
    }
}

/// <summary>How names are put in order: without case, with the numbers in them compared as numbers.</summary>
public static class VaultOrder
{
    public static StringComparer Names =>
        CultureInfo.CurrentCulture.CompareInfo.GetStringComparer(CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);
}

using System.Globalization;
using System.Text.Json;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>The item types Bitwarden knows. Anything else stays unread.</summary>
public enum CipherKind
{
    Login = 1,
    SecureNote = 2,
    Card = 3,
    Identity = 4,
    SshKey = 5,
    BankAccount = 6,
    DriversLicense = 7,
    Passport = 8,
}

/// <summary>The sync payload. Every secret in it is still encrypted.</summary>
public sealed partial record SyncResponse(
    SyncResponse.ProfileData Profile,
    IReadOnlyList<SyncResponse.Cipher> Ciphers,
    IReadOnlyList<SyncResponse.Folder>? Folders,
    IReadOnlyList<SyncResponse.Collection>? Collections,
    /// <summary>Read tolerantly, so that a malformed Send never breaks the vault.</summary>
    IReadOnlyList<SendResponse>? Sends,
    /// <summary>Read tolerantly, so that malformed domain rules never break the vault.</summary>
    SyncResponse.DomainData? Domains)
{
    /// <summary>Reads a sync payload as the server sent it, fresh or cached.</summary>
    /// <exception cref="ApiException">The payload cannot be read.</exception>
    public static SyncResponse Decode(ReadOnlyMemory<byte> payload)
    {
        var (sync, ciphers) = DecodeWithoutItems(payload);
        return sync with { Ciphers = ReadCiphers([.. ciphers.Select(cipher => cipher.Raw)]) };
    }

    /// <summary>The same with the items cut out byte for byte: they are not read yet, and the list of them is empty.</summary>
    /// <exception cref="ApiException">The payload cannot be read.</exception>
    internal static (SyncResponse Sync, IReadOnlyList<(string? Id, ReadOnlyMemory<byte> Raw)> Ciphers) DecodeWithoutItems(
        ReadOnlyMemory<byte> payload)
    {
        try
        {
            if (SyncPayload.Split(payload) is var (others, ciphers)) return (WireObject.Parse(others, Read), ciphers);
            // What cannot be split cannot be read either, and this says why.
            WireObject.Parse(payload, Read);
            throw new WireFormatException("not a vault");
        }
        catch (WireFormatException error)
        {
            throw Unreadable(error);
        }
    }

    /// <summary>Reads items that were cut out of a payload.</summary>
    /// <exception cref="ApiException">One of them cannot be read.</exception>
    internal static IReadOnlyList<Cipher> ReadCiphers(IReadOnlyList<ReadOnlyMemory<byte>> ciphers)
    {
        try
        {
            return WireObject.ParseObjects(ciphers, "ciphers", Cipher.Read);
        }
        catch (WireFormatException error)
        {
            throw Unreadable(error);
        }
    }

    internal static ApiException Unreadable(WireFormatException error) =>
        new(new ApiError.UnexpectedResponse(-1, "sync payload: " + error.Message));

    private static SyncResponse Read(WireObject json) => new(
        ProfileData.Read(json.RequiredObject("profile")),
        json.RequiredObjects("ciphers", Cipher.Read),
        ReadFolders(json),
        ReadCollections(json),
        Tolerate(() => json.OptionalObjects("sends", SendResponse.Read)),
        Tolerate(() => json.Optional("domains", DomainData.Read)));

    internal static IReadOnlyList<Folder> ReadFolders(WireObject json) =>
        json.OptionalObjects("folders", static folder => new Folder(folder.RequiredString("id"), folder.RequiredString("name"))) ?? [];

    internal static IReadOnlyList<Collection> ReadCollections(WireObject json) =>
        json.OptionalObjects("collections", static collection => new Collection(
            collection.RequiredString("id"), collection.RequiredString("organizationId"), collection.RequiredString("name"),
            collection.OptionalBool("readOnly"), collection.OptionalBool("manage"))) ?? [];

    private static T? Tolerate<T>(Func<T?> read)
        where T : class
    {
        try
        {
            return read();
        }
        catch (WireFormatException)
        {
            return null;
        }
    }

    /// <summary>A folder. The name is encrypted with the user key.</summary>
    public sealed record Folder(string Id, string Name);

    /// <summary>A collection. The name is encrypted with the organization key.</summary>
    public sealed record Collection(string Id, string OrganizationId, string Name, bool? ReadOnly, bool? Manage);

    public sealed record DomainData(IReadOnlyList<IReadOnlyList<string>>? EquivalentDomains, IReadOnlyList<GlobalDomain>? GlobalEquivalentDomains)
    {
        internal static DomainData Read(WireObject json) => new(
            json.OptionalList("equivalentDomains",
                static (group, name) => WireObject.ReadList(group, name, WireObject.ReadString)),
            json.OptionalObjects("globalEquivalentDomains", static global => new GlobalDomain(
                global.OptionalInt("type"), global.OptionalStrings("domains"), global.OptionalBool("excluded"))));
    }

    public sealed record GlobalDomain(int? Type, IReadOnlyList<string>? Domains, bool? Excluded);

    public sealed partial record ProfileData(
        string Id,
        string Email,
        string Key,
        /// <summary>PKCS#8 RSA private key, encrypted with the user key.</summary>
        string? PrivateKey,
        IReadOnlyList<Organization>? Organizations,
        AccountKeys? AccountKeys)
    {
        internal static ProfileData Read(WireObject json) => new(
            json.RequiredString("id"),
            json.RequiredString("email"),
            json.RequiredString("key"),
            json.OptionalString("privateKey"),
            json.OptionalObjects("organizations", Organization.Read),
            json.Optional("accountKeys", AccountKeysJson.Read));
    }

    public sealed record Organization(
        string Id,
        string? Name,
        /// <summary>The organization's symmetric key, encrypted to the user's public key.</summary>
        string? Key,
        /// <summary>0 owner, 1 admin, 2 user, 3 manager, 4 custom.</summary>
        int? Type,
        bool? AccessImportExport)
    {
        /// <summary>Owners and admins (or custom roles with the permission) may import and export the organization vault.</summary>
        public bool CanImportExport => Type is 0 or 1 || AccessImportExport == true;

        internal static Organization Read(WireObject json) => new(
            json.RequiredString("id"),
            json.OptionalString("name"),
            json.OptionalString("key"),
            json.OptionalInt("type"),
            json.OptionalObject("permissions")?.OptionalBool("accessImportExport"));
    }

    public sealed partial record Cipher(
        string Id,
        int Type,
        string? OrganizationId,
        /// <summary>Optional per-item key, encrypted with the user or organization key.</summary>
        string? Key,
        string? FolderId,
        IReadOnlyList<string>? CollectionIds,
        /// <summary>Empty when the server sent no name.</summary>
        string Name,
        /// <summary>Sealed V2 cipher blob JSON, when present. A legacy object from an old server is not kept.</summary>
        string? Data,
        string? Notes,
        Login? Login,
        Card? Card,
        Identity? Identity,
        SshKey? SshKey,
        /// <summary>A bank account, driver's licence or passport (types 6 to 8): its properties by API name.</summary>
        IReadOnlyDictionary<string, string>? Document,
        IReadOnlyList<Field>? Fields,
        IReadOnlyList<Attachment>? Attachments,
        bool? Favorite,
        string? DeletedDate,
        string? RevisionDate,
        string? CreationDate,
        /// <summary>Set while the item is archived (out of search, still in the vault).</summary>
        string? ArchivedDate,
        /// <summary>1: ask for the master password before showing or using its secrets.</summary>
        int? Reprompt,
        IReadOnlyList<PasswordHistoryEntry>? PasswordHistory)
    {
        /// <summary>True when <see cref="Data"/> holds a supported Bitwarden V2 sealed blob.</summary>
        public bool IsSealedBlob => SealedBlobFormat.IsSealedBlob(Data);

        /// <summary>
        /// An item with neither a name nor a blob can be an unsupported sealed blob or a restricted item. It stays in
        /// the raw sync without any field being read as a credential.
        /// </summary>
        public bool HasFieldData => Name.Length > 0 || IsSealedBlob;

        internal static Cipher Read(WireObject json)
        {
            var type = json.RequiredInt("type");
            var name = json.OptionalString("name") ?? "";
            // Older servers (Vaultwarden 1.30.5) send `data` as a legacy JSON object rather than a sealed string.
            var data = json.Raw("data") is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

            // Unknown payloads are opaque even if they reuse one of today's property names with a new shape.
            var knownType = Enum.IsDefined((CipherKind)type);
            var legacyFields = name.Length > 0 && knownType;
            var supported = (legacyFields || SealedBlobFormat.IsSealedBlob(data)) && knownType;

            return new(
                json.RequiredString("id"),
                type,
                json.OptionalString("organizationId"),
                json.OptionalString("key"),
                json.OptionalString("folderId"),
                json.OptionalStrings("collectionIds"),
                name,
                data,
                legacyFields ? json.OptionalString("notes") : null,
                legacyFields ? json.Optional("login", SyncResponse.Login.Read) : null,
                legacyFields ? json.Optional("card", SyncResponse.Card.Read) : null,
                legacyFields ? json.Optional("identity", SyncResponse.Identity.Read) : null,
                legacyFields ? json.Optional("sshKey", SyncResponse.SshKey.Read) : null,
                legacyFields ? ReadDocument(json, (CipherKind)type) : null,
                legacyFields ? json.OptionalObjects("fields", SyncResponse.Field.Read) : null,
                supported ? json.OptionalObjects("attachments", SyncResponse.Attachment.Read) : null,
                json.OptionalBool("favorite"),
                json.OptionalString("deletedDate"),
                json.OptionalString("revisionDate"),
                json.OptionalString("creationDate"),
                json.OptionalString("archivedDate"),
                json.OptionalInt("reprompt"),
                legacyFields
                    ? json.OptionalObjects("passwordHistory", static entry => new PasswordHistoryEntry(
                        entry.OptionalString("password"), entry.OptionalString("lastUsedDate")))
                    : null);
        }

        /// <summary>
        /// A document's properties by API name. Values that are not strings (a shape a newer server might send) are
        /// skipped here and stay as they are in the raw cipher.
        /// </summary>
        private static IReadOnlyDictionary<string, string>? ReadDocument(WireObject json, CipherKind kind)
        {
            var property = kind switch
            {
                CipherKind.BankAccount => "bankAccount",
                CipherKind.DriversLicense => "driversLicense",
                CipherKind.Passport => "passport",
                _ => null,
            };
            if (property is null || json.OptionalObject(property) is not { } document)
            {
                return null;
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (name, value) in document.Fields)
            {
                if (value.ValueKind == JsonValueKind.String)
                {
                    // Older Vaultwarden sends PascalCase; the editor patches camelCase.
                    values[name.Length == 0 ? name : char.ToLower(name[0], CultureInfo.InvariantCulture) + name[1..]] = value.GetString()!;
                }
            }

            return values;
        }
    }

    public sealed record PasswordHistoryEntry(string? Password, string? LastUsedDate);

    public sealed record Login(
        string? Username,
        string? Password,
        string? Totp,
        IReadOnlyList<LoginUri>? Uris,
        IReadOnlyList<Fido2Credential>? Fido2Credentials,
        /// <summary>When the password was last changed (kept by the server; null until it first changes).</summary>
        string? PasswordRevisionDate)
    {
        internal static Login Read(WireObject json) => new(
            json.OptionalString("username"),
            json.OptionalString("password"),
            json.OptionalString("totp"),
            json.OptionalObjects("uris", static uri => new LoginUri(uri.OptionalString("uri"), uri.OptionalInt("match"))),
            json.OptionalObjects("fido2Credentials", SyncResponse.Fido2Credential.Read),
            json.OptionalString("passwordRevisionDate"));
    }

    /// <summary>One website of a login. <c>Match</c> is Bitwarden's match type.</summary>
    public sealed record LoginUri(string? Uri, int? Match);

    public sealed record Card(string? CardholderName, string? Brand, string? Number, string? ExpMonth, string? ExpYear, string? Code)
    {
        internal static Card Read(WireObject json) => new(
            json.OptionalString("cardholderName"), json.OptionalString("brand"), json.OptionalString("number"),
            json.OptionalString("expMonth"), json.OptionalString("expYear"), json.OptionalString("code"));
    }

    public sealed record Identity(
        string? Title, string? FirstName, string? MiddleName, string? LastName, string? Company, string? Email,
        string? Phone, string? Username, string? Address1, string? Address2, string? City, string? State,
        string? PostalCode, string? Country, string? Ssn, string? PassportNumber, string? LicenseNumber)
    {
        internal static Identity Read(WireObject json) => new(
            json.OptionalString("title"), json.OptionalString("firstName"), json.OptionalString("middleName"),
            json.OptionalString("lastName"), json.OptionalString("company"), json.OptionalString("email"),
            json.OptionalString("phone"), json.OptionalString("username"), json.OptionalString("address1"),
            json.OptionalString("address2"), json.OptionalString("city"), json.OptionalString("state"),
            json.OptionalString("postalCode"), json.OptionalString("country"), json.OptionalString("ssn"),
            json.OptionalString("passportNumber"), json.OptionalString("licenseNumber"));
    }

    /// <summary>
    /// File metadata. <c>FileName</c> and <c>Key</c> are encrypted under the item key; <c>Key</c> (absent on very old
    /// attachments) is the attachment's own key, which encrypts the file contents.
    /// </summary>
    public sealed partial record Attachment(string Id, string? Url, string? FileName, string? Key, string? Size, string? SizeName)
    {
        internal static Attachment Read(WireObject json) => new(
            json.RequiredString("id"), json.OptionalString("url"), json.OptionalString("fileName"),
            json.OptionalString("key"), SendResponse.ReadSize(json), json.OptionalString("sizeName"));
    }

    /// <summary>A custom field. <c>Type</c>: 0 text, 1 hidden, 2 boolean, 3 linked.</summary>
    public sealed record Field(string? Name, string? Value, int Type)
    {
        internal static Field Read(WireObject json) => new(
            json.OptionalString("name"), json.OptionalString("value"), json.RequiredInt("type"));
    }

    public sealed record SshKey(string? PrivateKey, string? PublicKey, string? KeyFingerprint)
    {
        internal static SshKey Read(WireObject json) => new(
            json.OptionalString("privateKey"), json.OptionalString("publicKey"), json.OptionalString("keyFingerprint"));
    }

    /// <summary>A stored passkey; every field but <c>CreationDate</c> is encrypted.</summary>
    public sealed partial record Fido2Credential(
        string? CredentialId, string? KeyType, string? KeyAlgorithm, string? KeyCurve, string? KeyValue, string? RpId,
        string? RpName, string? UserHandle, string? UserName, string? UserDisplayName, string? Counter,
        string? Discoverable, string? CreationDate)
    {
        internal static Fido2Credential Read(WireObject json) => new(
            json.OptionalString("credentialId"), json.OptionalString("keyType"), json.OptionalString("keyAlgorithm"),
            json.OptionalString("keyCurve"), json.OptionalString("keyValue"), json.OptionalString("rpId"),
            json.OptionalString("rpName"), json.OptionalString("userHandle"), json.OptionalString("userName"),
            json.OptionalString("userDisplayName"), json.OptionalString("counter"), json.OptionalString("discoverable"),
            json.OptionalString("creationDate"));
    }
}

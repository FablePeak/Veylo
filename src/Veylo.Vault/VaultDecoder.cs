using System.Globalization;
using System.Runtime.ExceptionServices;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>The decrypted, display-ready vault. Dispose it when the vault locks or a newer one replaces it.</summary>
public sealed class DecodedVault : IDisposable
{
    public required IReadOnlyList<VaultItem> Items { get; init; }

    public required IReadOnlyList<Grouping> Folders { get; init; }

    public required IReadOnlyList<Grouping> Organizations { get; init; }

    /// <summary>Items whose key could not be opened.</summary>
    public required int HiddenCount { get; init; }

    public required Keyring Keyring { get; init; }

    /// <summary>The raw sync payload; single ciphers are taken from it when an item is edited or shared.</summary>
    public required byte[] Payload { get; init; }

    public required EquivalentDomains Equivalents { get; init; }

    public required DomainRules? DomainRules { get; init; }

    /// <summary>What each decoded item was decoded from, so that the next sync skips the unchanged ones.</summary>
    public required IReadOnlyDictionary<string, CipherFingerprint> Fingerprints { get; init; }

    public required IReadOnlyList<SendItem> Sends { get; init; }

    /// <summary>The payload as parsed, still encrypted.</summary>
    public required SyncResponse Sync { get; init; }

    public byte[]? RawCipher(string id) => CipherEditor.RawCipher(id, Payload);

    public void Dispose() => Keyring.Dispose();
}

/// <summary>The encrypted state of a cipher and of the keys that open it.</summary>
public sealed record CipherFingerprint(
    string RevisionDate,
    int Type,
    string EncryptedName,
    string? SealedData,
    string? OrganizationId,
    string? ItemKey,
    /// <summary>The organization's key as wrapped in the profile.</summary>
    string? OrganizationKey,
    string? FolderId,
    string CollectionIds,
    string AttachmentIds,
    bool Favorite,
    string? DeletedDate,
    string? ArchivedDate,
    int? Reprompt)
{
    internal static CipherFingerprint? Of(SyncResponse.Cipher cipher, IReadOnlyDictionary<string, string?> organizationKeys) =>
        cipher.RevisionDate is not { } revision
            ? null
            : new(
                revision, cipher.Type, cipher.Name, cipher.Data, cipher.OrganizationId, cipher.Key,
                cipher.OrganizationId is { } organization ? organizationKeys.GetValueOrDefault(organization) : null,
                cipher.FolderId,
                cipher.CollectionIds is { Count: > 0 } ids ? string.Join(',', ids) : "",
                cipher.Attachments is { Count: > 0 } files ? string.Join(',', files.Select(attachment => attachment.Id)) : "",
                cipher.Favorite ?? false, cipher.DeletedDate, cipher.ArchivedDate, cipher.Reprompt);
}

/// <summary>An item decoded before, with what it was decoded from.</summary>
public readonly record struct DecodedItem(CipherFingerprint Fingerprint, VaultItem Item);

/// <summary>Turns a sync payload into what the app shows.</summary>
public static class VaultDecoder
{
    /// <param name="payload">The sync payload as the server sent it.</param>
    /// <param name="userKey">The account's key; it stays the caller's.</param>
    /// <param name="accountId">Stamped on every item, folder and Send.</param>
    /// <param name="unchanged">
    /// Items known to be the same as in the payload (after a one-item update): kept as they are instead of being
    /// decrypted again. Reuse counts and folder names are worked out afresh either way.
    /// </param>
    /// <param name="reusable">Items decoded before: reused when the cipher and its keys are unchanged.</param>
    /// <exception cref="ApiException">The payload cannot be read, or a V2 account fails to prove its keys.</exception>
    public static DecodedVault Decode(
        byte[] payload,
        SymmetricKeyPair userKey,
        string accountId = "",
        IReadOnlyDictionary<string, VaultItem>? unchanged = null,
        IReadOnlyDictionary<string, DecodedItem>? reusable = null)
    {
        var sync = SyncResponse.Decode(payload);
        sync.Profile.Validate(userKey);
        return DecodeItems(payload, sync, userKey, accountId, unchanged, reusable);
    }

    /// <summary>
    /// Emergency access returns personal ciphers only, without the owner's account proof or organization keys.
    /// </summary>
    public static IReadOnlyList<VaultItem> EmergencyItems(byte[] payload, SymmetricKeyPair userKey)
    {
        var sync = SyncResponse.Decode(payload);
        if (sync.Profile.PrivateKey is not null || sync.Profile.AccountKeys is not null || sync.Profile.Organizations is { Count: > 0 })
        {
            throw new ApiException(new ApiError.AccountVerificationFailed());
        }

        using var vault = DecodeItems(payload, sync, userKey, "", null, null);
        return vault.Items;
    }

    private static DecodedVault DecodeItems(
        byte[] payload,
        SyncResponse sync,
        SymmetricKeyPair userKey,
        string accountId,
        IReadOnlyDictionary<string, VaultItem>? unchanged,
        IReadOnlyDictionary<string, DecodedItem>? reusable)
    {
        var keyring = new Keyring(userKey, sync.Profile);
        var organizationKeys = (sync.Profile.Organizations ?? [])
            .DistinctBy(organization => organization.Id)
            .ToDictionary(organization => organization.Id, organization => organization.Key, StringComparer.Ordinal);
        var hidden = 0;
        Dictionary<string, CipherFingerprint> fingerprints = [with(capacity: sync.Ciphers.Count)];
        var items = new List<VaultItem>(sync.Ciphers.Count);
        // Each item is decrypted on its own, and that is most of the time of an unlock: every core takes a part.
        var decoded = new (VaultItem? Item, CipherFingerprint? Fingerprint)[sync.Ciphers.Count];
        ForEach(decoded.Length, index => decoded[index] = Decoded(sync.Ciphers[index]));
        for (var index = 0; index < decoded.Length; index++)
        {
            var (item, fingerprint) = decoded[index];
            if (fingerprint is not null) fingerprints[sync.Ciphers[index].Id] = fingerprint;
            if (item is not null) items.Add(item);
            else hidden++;
        }

        (VaultItem? Item, CipherFingerprint? Fingerprint) Decoded(SyncResponse.Cipher cipher)
        {
            var fingerprint = CipherFingerprint.Of(cipher, organizationKeys);
            // The own key of an item that is kept opened when it was decoded. Opening it again for every item would be
            // most of the work after an edit of one; the keyring opens it when it is asked for.
            var hasOwner = keyring.HasOwner(cipher);
            if (unchanged?.GetValueOrDefault(cipher.Id) is { } kept) return (kept, hasOwner ? fingerprint : null);
            if (hasOwner && fingerprint is not null && reusable is not null
                && reusable.TryGetValue(cipher.Id, out var cached) && cached.Fingerprint == fingerprint)
            {
                return (cached.Item, fingerprint);
            }

            return keyring.Key(cipher) is { } key ? (Item(cipher, key, accountId), fingerprint) : (null, null);
        }

        // Every use of VaultOrder.Names makes a comparer: it is asked once, not for each comparison.
        var names = VaultOrder.Names;
        items.Sort((one, other) => names.Compare(one.Name, other.Name));

        var folders = (sync.Folders ?? [])
            .Select(folder => Open(folder.Name, userKey) is { } name
                ? new Grouping(folder.Id, name) { AccountId = accountId, CanWrite = true }
                : null)
            .OfType<Grouping>()
            .OrderBy(folder => folder.Name, VaultOrder.Names)
            .ToList();
        var folderNames = folders.DistinctBy(folder => folder.Id).ToDictionary(folder => folder.Id, folder => folder.Name, StringComparer.Ordinal);
        Dictionary<string, int> passwords = [with(StringComparer.Ordinal)];
        foreach (var item in items)
        {
            if (!item.IsDeleted && item.Password is { } password)
                passwords[password] = passwords.GetValueOrDefault(password) + 1;
        }
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var reuse = item.Password is { } password ? passwords.GetValueOrDefault(password, 1) - 1 : item.ReuseCount;
            var folderName = item.FolderId is { } folder ? folderNames.GetValueOrDefault(folder) : null;
            // A new object only for an item that changed, so that the others stay the ones the views already hold.
            if (reuse != item.ReuseCount || folderName != item.FolderName)
            {
                items[index] = item with { ReuseCount = reuse, FolderName = folderName };
            }
        }

        var rules = sync.Domains is { } domains ? DomainRules.From(domains) : null;
        return new DecodedVault
        {
            Items = items,
            Folders = folders,
            Organizations = Organizations(sync, keyring, accountId),
            HiddenCount = hidden,
            Keyring = keyring,
            Payload = payload,
            Equivalents = EquivalentDomains.From(rules),
            DomainRules = rules,
            Fingerprints = fingerprints,
            Sends = Sends(sync.Sends ?? [], userKey, accountId),
            Sync = sync,
        };
    }

    /// <summary>Runs the work for every index, on several threads when there is much of it.</summary>
    private static void ForEach(int count, Action<int> work)
    {
        if (count < 64)
        {
            for (var index = 0; index < count; index++) work(index);
            return;
        }

        try
        {
            Parallel.For(0, count, work);
        }
        catch (AggregateException error)
        {
            // As the caller would see it without the threads.
            ExceptionDispatchInfo.Throw(error.InnerExceptions[0]);
        }
    }

    private static List<Grouping> Organizations(SyncResponse sync, Keyring keyring, string accountId)
    {
        var organizations = new List<Grouping>();
        foreach (var organization in sync.Profile.Organizations ?? [])
        {
            if (keyring.Key(organization.Id, null) is not { } key)
            {
                continue;
            }

            var managesAll = organization.Type is 0 or 1;
            var collections = (sync.Collections ?? [])
                .Where(collection => collection.OrganizationId == organization.Id)
                .Select(collection => Open(collection.Name, key) is { } name
                    ? new Grouping(collection.Id, name)
                    {
                        AccountId = accountId,
                        CanWrite = collection.ReadOnly == false || (collection.ReadOnly is null && managesAll),
                        CanManage = collection.Manage == true || managesAll,
                    }
                    : null)
                .OfType<Grouping>()
                .OrderBy(collection => collection.Name, VaultOrder.Names)
                .ToList();
            // An organization without a name is worded by the app.
            organizations.Add(new Grouping(organization.Id, organization.Name ?? "")
            {
                Children = collections,
                AccountId = accountId,
                CanManage = managesAll,
            });
        }

        return organizations;
    }

    /// <summary>An encrypted text in the clear, or null when it is missing or does not open.</summary>
    private static string? Open(string? value, SymmetricKeyPair key)
    {
        using var decryptor = new TextDecryptor(key);
        return Open(value, decryptor);
    }

    private static string? Open(string? value, TextDecryptor decryptor)
    {
        if (value is null)
        {
            return null;
        }

        try
        {
            return decryptor.Decrypt(value);
        }
        catch (CryptoException)
        {
            return null;
        }
    }

    /// <summary>A server timestamp, with or without fractional seconds.</summary>
    private static DateTimeOffset? Date(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date : null;

    private static CipherBlob? Unseal(string sealedBlob, SymmetricKeyPair key)
    {
        try
        {
            return CipherBlob.Unseal(sealedBlob, key);
        }
        catch (CryptoException)
        {
            return null;
        }
    }

    private static VaultItem Item(SyncResponse.Cipher cipher, SymmetricKeyPair key, string accountId)
    {
        using var decryptor = new TextDecryptor(key);
        string? Dec(string? value) => Open(value, decryptor) is { Length: > 0 } text ? text : null;

        var blob = cipher.IsSealedBlob && cipher.Data is { } data ? Unseal(data, key) : null;
        var kind = blob is not null
            ? blob.Kind is { } sealedKind ? (ItemKind)sealedKind : ItemKind.Unsupported
            : cipher.Name.Length > 0 && Enum.IsDefined((CipherKind)cipher.Type) ? (ItemKind)cipher.Type : ItemKind.Unsupported;

        var item = new VaultItem
        {
            Id = cipher.Id,
            AccountId = accountId,
            Kind = kind,
            Name = (blob is not null ? blob.Name : Dec(cipher.Name)) is { Length: > 0 } name ? name : "—",
            Favorite = cipher.Favorite ?? false,
            FolderId = cipher.FolderId,
            IsDeleted = cipher.DeletedDate is not null,
            OrganizationId = cipher.OrganizationId,
            CollectionIds = cipher.CollectionIds ?? [],
            Revised = Date(cipher.RevisionDate),
            Created = Date(cipher.CreationDate),
            Deleted = Date(cipher.DeletedDate),
            Archived = Date(cipher.ArchivedDate),
            Reprompt = cipher.Reprompt == 1,
        };

        // Of an unknown item only the shared metadata is read: its payload must never become credentials, custom
        // fields, attachments or an editable form. The encrypted cipher stays intact.
        if (kind == ItemKind.Unsupported)
        {
            return item with { UnsupportedType = cipher.Type };
        }

        var login = blob?.Login;
        List<(string Uri, int? Match)> websites = [];
        if (login is not null)
        {
            websites.AddRange(login.Uris.Zip(login.UriMatches));
        }
        else
        {
            foreach (var entry in cipher.Login?.Uris ?? [])
            {
                if (Dec(entry.Uri) is { } uri)
                {
                    websites.Add((uri, entry.Match));
                }
            }
        }

        var first = websites.Count > 0 ? websites[0].Uri : null;
        var totp = blob is not null ? login?.Totp : Dec(cipher.Login?.Totp);
        Dictionary<string, UriMatch>? matches = null;
        foreach (var (uri, match) in websites)
        {
            if (match is { } number && Enum.IsDefined((UriMatch)number))
            {
                (matches ??= [with(StringComparer.Ordinal)]).TryAdd(uri, (UriMatch)number);
            }
        }

        item = item with
        {
            Username = blob is not null ? login?.Username : Dec(cipher.Login?.Username),
            Host = first is not null && first.Contains("://", StringComparison.Ordinal)
                && System.Uri.TryCreate(first, UriKind.Absolute, out var address) && address.Host.Length > 0 ? address.Host : null,
            Password = blob is not null ? login?.Password : Dec(cipher.Login?.Password),
            Totp = totp is null ? null : Totp.Parse(totp),
            TotpSecret = totp,
            Notes = blob is not null ? blob.Notes : Dec(cipher.Notes),
            Uri = first,
            Uris = websites.Count switch
            {
                0 => [],
                1 => [websites[0].Uri],
                _ => [.. websites.Select(site => site.Uri)],
            },
            UriMatches = matches ?? item.UriMatches,
            HasPasskey = blob is not null ? login?.HasPasskeys ?? false : cipher.Login?.Fido2Credentials is { Count: > 0 },
            PasswordRevised = Date(blob is not null ? login?.PasswordRevisionDate : cipher.Login?.PasswordRevisionDate),
            PasswordHistory = blob is not null
                ? [.. blob.PasswordHistory.Select(entry => new PastPassword(entry.Password, Date(entry.LastUsedDate)))]
                : cipher.PasswordHistory is { Count: > 0 } history
                    ? [.. history.Select(entry => Dec(entry.Password) is { } old ? new PastPassword(old, Date(entry.LastUsedDate)) : null).OfType<PastPassword>()]
                    : [],
            Passkeys = kind == ItemKind.Login ? login?.Passkeys ?? Passkeys(cipher, key) : [],
            Attachments = cipher.Attachments is { Count: > 0 } ? Attachments(cipher, key, Dec) : [],
            WrappedKey = cipher.Key,
        };

        item = kind switch
        {
            ItemKind.Note => item with { Username = item.Notes is { } notes ? Beginning(notes, 60) : null },
            ItemKind.Login => item,
            _ => Typed(item, blob?.StringProperties ?? Properties(cipher, kind, Dec)),
        };

        if (blob is null && cipher.Fields is not { Count: > 0 }) return item;
        var custom = blob is not null
            ? blob.Fields.Select(field => new CustomField(field.Name ?? "", field.Value ?? "", FieldKind(field.Type))).ToList()
            : (cipher.Fields ?? []).Select(field => new CustomField(Dec(field.Name) ?? "", Dec(field.Value) ?? "", FieldKind(field.Type))).ToList();

        return item with
        {
            CustomFields = custom,
            Fields = [.. item.Fields, .. CustomRows(custom)],
        };
    }

    private static IEnumerable<ItemField> CustomRows(IReadOnlyList<CustomField> custom) =>
        custom.Where(field => field.Kind != CustomFieldKind.Linked).Select((field, index) => new ItemField(
            string.Create(CultureInfo.InvariantCulture, $"custom-{index}"),
            new FieldName.Custom(field.Name),
            field.Kind == CustomFieldKind.Boolean ? field.Value == "true" ? "true" : "false" : field.Value,
            Secret: field.Kind == CustomFieldKind.Hidden,
            IsBoolean: field.Kind == CustomFieldKind.Boolean));

    private static CustomFieldKind FieldKind(int type) =>
        Enum.IsDefined((CustomFieldKind)type) ? (CustomFieldKind)type : CustomFieldKind.Text;

    /// <summary>The first <paramref name="length"/> characters, without splitting one.</summary>
    private static string Beginning(string text, int length)
    {
        var info = new StringInfo(text);
        return info.LengthInTextElements <= length ? text : info.SubstringByTextElements(0, length);
    }

    private static IReadOnlyList<PasskeyCredential> Passkeys(SyncResponse.Cipher cipher, SymmetricKeyPair key) =>
        cipher.Login?.Fido2Credentials is { Count: > 0 } credentials
            ? [.. credentials.Select(credential => credential.Decrypted(key)).OfType<PasskeyCredential>()]
            : [];

    private static List<VaultAttachment> Attachments(SyncResponse.Cipher cipher, SymmetricKeyPair key, Func<string?, string?> dec)
    {
        var attachments = new List<VaultAttachment>();
        foreach (var attachment in cipher.Attachments ?? [])
        {
            // One whose key does not open cannot be downloaded, so it is not listed.
            try
            {
                var fileKey = attachment.FileKey(key);
                if (!ReferenceEquals(fileKey, key))
                {
                    fileKey.Dispose();
                }
            }
            catch (CryptoException)
            {
                continue;
            }

            var size = long.TryParse(attachment.Size, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            attachments.Add(new VaultAttachment(
                attachment.Id, dec(attachment.FileName) ?? "attachment", size, attachment.SizeName, attachment.Url, attachment.Key));
        }

        return attachments;
    }

    /// <summary>The properties of a card, identity, SSH key or document of an item that is not sealed.</summary>
    private static Dictionary<string, string> Properties(SyncResponse.Cipher cipher, ItemKind kind, Func<string?, string?> dec)
    {
        IEnumerable<(string Name, string? Value)> pairs = kind switch
        {
            ItemKind.Card when cipher.Card is { } card =>
            [
                ("cardholderName", card.CardholderName), ("brand", card.Brand), ("number", card.Number),
                ("expMonth", card.ExpMonth), ("expYear", card.ExpYear), ("code", card.Code),
            ],
            ItemKind.Identity when cipher.Identity is { } identity =>
            [
                ("title", identity.Title), ("firstName", identity.FirstName), ("middleName", identity.MiddleName),
                ("lastName", identity.LastName), ("company", identity.Company), ("email", identity.Email),
                ("phone", identity.Phone), ("username", identity.Username), ("address1", identity.Address1),
                ("address2", identity.Address2), ("city", identity.City), ("state", identity.State),
                ("postalCode", identity.PostalCode), ("country", identity.Country), ("ssn", identity.Ssn),
                ("passportNumber", identity.PassportNumber), ("licenseNumber", identity.LicenseNumber),
            ],
            ItemKind.SshKey when cipher.SshKey is { } ssh =>
                [("privateKey", ssh.PrivateKey), ("publicKey", ssh.PublicKey), ("keyFingerprint", ssh.KeyFingerprint)],
            ItemKind.BankAccount or ItemKind.DriversLicense or ItemKind.Passport =>
                (cipher.Document ?? new Dictionary<string, string>()).Select(entry => (entry.Key, (string?)entry.Value)),
            _ => [],
        };

        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in pairs)
        {
            if (dec(value) is { } text)
            {
                properties.TryAdd(name, text);
            }
        }

        return properties;
    }

    /// <summary>The list line and detail rows of a card, identity, SSH key or document.</summary>
    private static VaultItem Typed(VaultItem item, IReadOnlyDictionary<string, string> properties)
    {
        string? Value(string name) => properties.GetValueOrDefault(name);

        var rows = new List<ItemField>();
        void Row(FieldLabel label, string? value, bool secret = false, bool monospaced = false)
        {
            if (value is not null)
            {
                rows.Add(ItemField.Of(label, value, secret, monospaced));
            }
        }

        string? username;
        switch (item.Kind)
        {
            case ItemKind.Card:
                var number = Value("number");
                username = number is null ? Value("brand") : "•••• " + number[Math.Max(0, number.Length - 4)..];
                Row(FieldLabel.CardNumber, number, secret: true, monospaced: true);
                Row(FieldLabel.Cardholder, Value("cardholderName"));
                var month = Value("expMonth");
                var year = Value("expYear");
                Row(FieldLabel.Expires, month is null && year is null ? null : $"{month ?? "--"}/{year ?? "----"}");
                Row(FieldLabel.SecurityCode, Value("code"), secret: true, monospaced: true);
                break;
            case ItemKind.Identity:
                var fullName = Join(" ", Value("title"), Value("firstName"), Value("middleName"), Value("lastName"));
                username = fullName ?? Value("email");
                Row(FieldLabel.Name, fullName);
                Row(FieldLabel.Email, Value("email"));
                Row(FieldLabel.Phone, Value("phone"));
                Row(FieldLabel.Company, Value("company"));
                Row(FieldLabel.Username, Value("username"));
                Row(FieldLabel.Address, Join(", ", Value("address1"), Value("address2"), Value("city"), Value("state"), Value("postalCode"), Value("country")));
                Row(FieldLabel.NationalId, Value("ssn"), secret: true);
                Row(FieldLabel.PassportNumber, Value("passportNumber"), secret: true);
                Row(FieldLabel.LicenseNumber, Value("licenseNumber"), secret: true);
                break;
            case ItemKind.SshKey:
                username = Value("keyFingerprint");
                Row(FieldLabel.PublicKey, Value("publicKey"), monospaced: true);
                Row(FieldLabel.Fingerprint, Value("keyFingerprint"), monospaced: true);
                Row(FieldLabel.PrivateKey, Value("privateKey"), secret: true, monospaced: true);
                break;
            default:
                return Document(item, properties);
        }

        return item with { Properties = properties, Username = username, Fields = rows };
    }

    /// <summary>
    /// Every string property the server sent, known or not, so that an edit never loses one. Those a newer Bitwarden
    /// added come last, hidden like a secret until revealed.
    /// </summary>
    private static VaultItem Document(VaultItem item, IReadOnlyDictionary<string, string> values)
    {
        var kind = (CipherKind)item.Kind;
        var known = DocumentField.For(kind);
        var properties = values.Where(entry => entry.Value.Length > 0).ToDictionary(StringComparer.Ordinal);
        List<ItemField> rows =
        [
            .. known.Where(field => properties.ContainsKey(field.Key))
                .Select(field => new ItemField(field.Key, new FieldName.Property(field.Key), properties[field.Key], field.Secret, IsMonospaced(field.Key))),
            .. properties.Keys.Where(key => known.All(field => field.Key != key))
                .Order(StringComparer.Ordinal)
                .Select(key => new ItemField(key, new FieldName.Property(key), properties[key], Secret: true)),
        ];
        return item with
        {
            Properties = properties,
            Username = DocumentField.Subtitle(kind, key => properties.GetValueOrDefault(key)),
            Fields = rows,
        };
    }

    /// <summary>Account and document numbers read best in a fixed-width face.</summary>
    private static bool IsMonospaced(string key) => key is "accountNumber" or "routingNumber" or "branchNumber" or "pin"
        or "swiftCode" or "iban" or "licenseNumber" or "passportNumber" or "nationalIdentificationNumber";

    private static string? Join(string separator, params ReadOnlySpan<string?> parts)
    {
        var filled = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            if (!string.IsNullOrEmpty(part))
            {
                filled.Add(part);
            }
        }

        return filled.Count == 0 ? null : string.Join(separator, filled);
    }

    private static List<SendItem> Sends(IReadOnlyList<SendResponse> sends, SymmetricKeyPair userKey, string accountId)
    {
        var decoded = new List<SendItem>();
        foreach (var send in sends)
        {
            if (send.AccessId is not { } accessId || send.Key is not { } wrapped)
            {
                continue;
            }

            byte[] material;
            SymmetricKeyPair key;
            try
            {
                material = EncString.Parse(wrapped).Decrypt(userKey);
                key = SendCrypto.Key(material);
            }
            catch (CryptoException)
            {
                continue;
            }

            using (key)
            {
                string? Dec(string? value) => Open(value, key);

                var kind = send.Type switch { 1 => SendKind.File, 2 => SendKind.Item, _ => SendKind.Text };
                decoded.Add(new SendItem
                {
                    Id = send.Id,
                    AccountId = accountId,
                    AccessId = accessId,
                    Kind = kind,
                    Name = Dec(send.Name) ?? "—",
                    Notes = Dec(send.Notes),
                    Text = Dec(send.Text?.Text),
                    HideText = send.Text?.Hidden ?? false,
                    FileName = Dec(send.File?.FileName),
                    SizeName = send.File?.SizeName,
                    FileId = send.File?.Id,
                    ItemFields = kind == SendKind.Item ? SendRows(send.Data?.Data, key) : [],
                    KeyMaterial = material,
                    AccessCount = send.AccessCount ?? 0,
                    MaxAccessCount = send.MaxAccessCount,
                    HasPassword = send.Password is not null,
                    AuthType = SendAuthType.Stored(send.AuthType, send.Password is not null),
                    HideEmail = send.HideEmail ?? false,
                    Disabled = send.Disabled ?? false,
                    DeletionDate = Date(send.DeletionDate),
                    ExpirationDate = Date(send.ExpirationDate),
                });
            }
        }

        return [.. decoded.OrderBy(send => send.DeletionDate ?? DateTimeOffset.MaxValue)];
    }

    /// <summary>The rows of an item Send, from its sealed blob.</summary>
    private static List<ItemField> SendRows(string? sealedBlob, SymmetricKeyPair key)
    {
        var rows = new List<ItemField>();
        if (!SealedBlobFormat.IsSealedBlob(sealedBlob) || Unseal(sealedBlob!, key) is not { } blob)
        {
            return rows;
        }

        if (blob.Name.Length > 0)
        {
            rows.Add(ItemField.Of(FieldLabel.Name, blob.Name));
        }

        if (blob.Login is { } login)
        {
            if (login.Username is { } username)
            {
                rows.Add(ItemField.Of(FieldLabel.Username, username));
            }

            if (login.Password is { } password)
            {
                rows.Add(ItemField.Of(FieldLabel.Password, password, secret: true, monospaced: true));
            }

            if (login.Totp is { } totp)
            {
                rows.Add(ItemField.Of(FieldLabel.AuthenticatorKey, totp, secret: true, monospaced: true));
            }

            rows.AddRange(login.Uris.Select((uri, index) => new ItemField(
                string.Create(CultureInfo.InvariantCulture, $"uri-{index}"), new FieldName.Known(FieldLabel.Website), uri)));
        }
        else
        {
            foreach (var (name, value) in blob.StringProperties.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                var secret = name is "number" or "code" or "pin" or "privateKey" or "ssn" or "passportNumber" or "licenseNumber";
                rows.Add(new ItemField("prop-" + name, new FieldName.Property(name), value, secret, secret));
            }
        }

        if (blob.Notes is { } notes)
        {
            rows.Add(ItemField.Of(FieldLabel.Notes, notes));
        }

        for (var index = 0; index < blob.Fields.Count; index++)
        {
            var field = blob.Fields[index];
            if (field.Type != (int)CustomFieldKind.Linked && field.Value is { Length: > 0 } value)
            {
                rows.Add(new ItemField(
                    string.Create(CultureInfo.InvariantCulture, $"custom-{index}"),
                    field.Name is { } name ? new FieldName.Custom(name) : new FieldName.Known(FieldLabel.CustomField),
                    value,
                    Secret: field.Type == (int)CustomFieldKind.Hidden));
            }
        }

        return rows;
    }
}

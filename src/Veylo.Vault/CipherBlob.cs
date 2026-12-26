using System.Globalization;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// A decrypted Bitwarden V2 <c>CipherBlobV1</c> (<c>format_version: 1</c> inside a cipher's <c>data</c>).
/// It keeps the CBOR maps it was read from, so what this client does not edit (autofill settings, URI match types,
/// linked field ids, newer fields) survives an edit untouched. It holds secrets, so it does not print its content.
/// </summary>
public sealed class CipherBlob
{
    private readonly List<(CborValue Key, CborValue Value)> _content;

    private CipherBlob(List<(CborValue Key, CborValue Value)> content) => _content = content;

    /// <summary>The <c>content</c> map of <c>{"version": "1", "content": …}</c>.</summary>
    public IReadOnlyList<(CborValue Key, CborValue Value)> Content => _content;

    /// <summary>Reads an unsealed blob.</summary>
    /// <exception cref="CryptoException">The value is not a version 1 blob.</exception>
    public static CipherBlob FromCbor(CborValue value) =>
        value.Get("version").AsText() == "1" && value.Get("content") is CborValue.Table content
            ? new CipherBlob([.. content.Pairs])
            : throw new CryptoException(new CryptoError.MalformedEncString());

    /// <summary>Opens a <c>SealedCipherBlob</c> with the item's key.</summary>
    public static CipherBlob Unseal(string sealedBlob, SymmetricKeyPair key) =>
        FromCbor(DataEnvelope.UnsealBlob(sealedBlob, key, DataEnvelope.VaultItemNamespace));

    /// <summary>A new blob for <paramref name="kind"/>, filled with <paramref name="edit"/>.</summary>
    public static CipherBlob Create(CipherKind kind, CipherEdit edit, DateTimeOffset now)
    {
        List<(CborValue, CborValue)> typeData = kind switch
        {
            CipherKind.Login =>
            [
                Pair("type", "login"), Pair("username"), Pair("password"), Pair("passwordRevisionDate"), Pair("totp"),
                Pair("autofillOnPageLoad"), (CborValue.Text("httpAuthenticationEnabled"), CborValue.Bool(false)),
            ],
            CipherKind.SecureNote => [Pair("type", "secureNote"), (CborValue.Text("secureNoteType"), CborValue.Int(0))],
            CipherKind.Card => Typed("card", "cardholderName", "expMonth", "expYear", "code", "brand", "number"),
            CipherKind.Identity => Typed("identity", "title", "firstName", "middleName", "lastName", "address1", "address2",
                "address3", "city", "state", "postalCode", "country", "company", "email", "phone", "ssn", "username",
                "passportNumber", "licenseNumber"),
            // SshKeyDataV1 fields are non-optional strings.
            CipherKind.SshKey => [Pair("type", "sshKey"), Pair("privateKey", ""), Pair("publicKey", ""), Pair("fingerprint", "")],
            CipherKind.BankAccount => Typed("bankAccount", "bankName", "nameOnAccount", "accountType", "accountNumber",
                "routingNumber", "branchNumber", "pin", "swiftCode", "iban", "bankContactPhone"),
            CipherKind.DriversLicense => Typed("driversLicense", "firstName", "middleName", "lastName", "dateOfBirth",
                "licenseNumber", "issuingCountry", "issuingState", "issueDate", "expirationDate", "issuingAuthority",
                "licenseClass"),
            CipherKind.Passport => Typed("passport", "surname", "givenName", "dateOfBirth", "sex", "birthPlace",
                "nationality", "issuingCountry", "passportNumber", "passportType", "nationalIdentificationNumber",
                "issuingAuthority", "issueDate", "expirationDate"),
            _ => throw new CompatibilityException(new CompatibilityError.UnsupportedType((int)kind)),
        };

        var blob = new CipherBlob([Pair("name", ""), Pair("notes"), (CborValue.Text("typeData"), CborValue.Map(typeData))]);
        return blob.Applying(edit, now);

        static List<(CborValue, CborValue)> Typed(string type, params ReadOnlySpan<string> names)
        {
            var pairs = new List<(CborValue, CborValue)> { Pair("type", type) };
            foreach (var name in names)
            {
                pairs.Add(Pair(name));
            }

            return pairs;
        }
    }

    /// <summary>Seals the blob with a fresh content key wrapped under <paramref name="key"/>.</summary>
    public string Seal(SymmetricKeyPair key) => DataEnvelope.SealBlob(
        CborValue.Map((CborValue.Text("version"), CborValue.Text("1")), (CborValue.Text("content"), CborValue.Map(_content))),
        key,
        DataEnvelope.VaultItemNamespace);

    // Reading

    public string Name => Get(_content, "name").AsText() ?? "";

    public string? Notes => NonEmpty(_content, "notes");

    /// <summary>The map that belongs to the item's type.</summary>
    public IReadOnlyList<(CborValue Key, CborValue Value)> TypeData => (Get(_content, "typeData") as CborValue.Table)?.Pairs ?? [];

    public string? TypeTag => Get(TypeData, "type").AsText();

    /// <summary>Null for a type this client does not know.</summary>
    public CipherKind? Kind => TypeTag switch
    {
        "login" => CipherKind.Login,
        "secureNote" => CipherKind.SecureNote,
        "card" => CipherKind.Card,
        "identity" => CipherKind.Identity,
        "sshKey" => CipherKind.SshKey,
        "bankAccount" => CipherKind.BankAccount,
        "driversLicense" => CipherKind.DriversLicense,
        "passport" => CipherKind.Passport,
        _ => null,
    };

    public LoginData? Login
    {
        get
        {
            if (Kind != CipherKind.Login)
            {
                return null;
            }

            var data = TypeData;
            var websites = List(data, "uris").Where(site => !string.IsNullOrEmpty(site.Get("uri").AsText())).ToList();
            var stored = List(data, "fido2Credentials");
            var passkeys = new List<PasskeyCredential>();
            foreach (var credential in stored)
            {
                if (Passkey(credential) is { } passkey)
                {
                    passkeys.Add(passkey);
                }
            }

            return new LoginData(
                NonEmpty(data, "username"),
                NonEmpty(data, "password"),
                NonEmpty(data, "totp"),
                [.. websites.Select(site => site.Get("uri").AsText()!)],
                [.. websites.Select(site => (int?)site.Get("match").AsInt())],
                NonEmpty(data, "passwordRevisionDate"),
                stored.Count > 0,
                passkeys);
        }
    }

    /// <summary>
    /// The text properties of a card, identity, SSH key or document by their API names. A blob's SSH
    /// <c>fingerprint</c> is <c>keyFingerprint</c> there.
    /// </summary>
    public IReadOnlyDictionary<string, string> StringProperties
    {
        get
        {
            var ssh = Kind == CipherKind.SshKey;
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (key, value) in TypeData)
            {
                if (key.AsText() is { } name && name != "type" && value.AsText() is { Length: > 0 } text)
                {
                    result[ssh && name == "fingerprint" ? "keyFingerprint" : name] = text;
                }
            }

            return result;
        }
    }

    public IReadOnlyList<FieldData> Fields =>
    [
        .. List(_content, "fields")
            .Where(entry => entry.Get("type").AsInt() is not null)
            .Select(entry => new FieldData(
                entry.Get("name").AsText(),
                entry.Get("value").AsText(),
                (int)entry.Get("type").AsInt()!.Value,
                (int?)entry.Get("linkedId").AsInt())),
    ];

    public IReadOnlyList<HistoryData> PasswordHistory =>
    [
        .. List(_content, "passwordHistory")
            .Where(entry => !string.IsNullOrEmpty(entry.Get("password").AsText()))
            .Select(entry => new HistoryData(entry.Get("password").AsText()!, entry.Get("lastUsedDate").AsText())),
    ];

    // Editing

    /// <summary>A copy with <paramref name="edit"/> applied. Fields not edited, known or not, stay.</summary>
    public CipherBlob Applying(CipherEdit edit, DateTimeOffset now)
    {
        var content = new List<(CborValue Key, CborValue Value)>(_content);
        if (edit.Name is { } name)
        {
            Set(content, "name", CborValue.Text(name));
        }

        if (edit.Notes is { } notes)
        {
            Set(content, "notes", TextOrNull(notes));
        }

        if (edit.CustomFields is { } custom)
        {
            List<CborValue> fields =
            [
                .. List(content, "fields").Where(entry => entry.Get("type").AsInt() == (long)CustomFieldKind.Linked),
                .. custom.Where(field => field.Kind != CustomFieldKind.Linked).Select(field => CborValue.Map(
                    (CborValue.Text("name"), TextOrNull(field.Name)),
                    (CborValue.Text("value"), TextOrNull(field.Value)),
                    (CborValue.Text("type"), CborValue.Int((int)field.Kind)),
                    (CborValue.Text("linkedId"), CborValue.Null))),
            ];
            if (fields.Count == 0)
            {
                Remove(content, "fields");
            }
            else
            {
                Set(content, "fields", CborValue.Array(fields));
            }
        }

        List<(CborValue Key, CborValue Value)> data = [.. (Get(content, "typeData") as CborValue.Table)?.Pairs ?? []];
        var kind = Kind;
        if (kind is { } typed && typed.PropertyObject() is not null)
        {
            foreach (var (apiName, value) in edit.Properties)
            {
                var ssh = typed == CipherKind.SshKey;
                var blobName = ssh && apiName == "keyFingerprint" ? "fingerprint" : apiName;
                Set(data, blobName, ssh ? CborValue.Text(value) : TextOrNull(value));
            }
        }

        if (kind == CipherKind.Login)
        {
            ApplyLogin(edit, content, data, now);
        }

        if (data.Count > 0)
        {
            Set(content, "typeData", CborValue.Map(data));
        }

        return new CipherBlob(content);
    }

    private static void ApplyLogin(
        CipherEdit edit,
        List<(CborValue Key, CborValue Value)> content,
        List<(CborValue Key, CborValue Value)> data,
        DateTimeOffset now)
    {
        if (edit.Username is { } username)
        {
            Set(data, "username", TextOrNull(username));
        }

        if (edit.Totp is { } totp)
        {
            Set(data, "totp", TextOrNull(totp));
        }

        if (edit.Password is { } password)
        {
            if (NonEmpty(data, "password") is { } old && old != password)
            {
                var time = CipherEditor.Timestamp(now);
                List<CborValue> history =
                [
                    CborValue.Map((CborValue.Text("password"), CborValue.Text(old)), (CborValue.Text("lastUsedDate"), CborValue.Text(time))),
                    .. List(content, "passwordHistory"),
                ];
                Set(content, "passwordHistory", CborValue.Array([.. history.Take(CipherEditor.HistoryLimit)]));
                Set(data, "passwordRevisionDate", CborValue.Text(time));
            }

            Set(data, "password", TextOrNull(password));
        }

        if (edit.Uris is { } uris)
        {
            var matches = new Dictionary<string, CborValue>(StringComparer.Ordinal);
            if (edit.UriMatches is { } chosen)
            {
                foreach (var (uri, match) in chosen)
                {
                    matches[uri] = CborValue.Int((int)match);
                }
            }
            else
            {
                foreach (var row in List(data, "uris"))
                {
                    if (row.Get("uri").AsText() is { } plain)
                    {
                        matches[plain] = row.Get("match") ?? CborValue.Null;
                    }
                }
            }

            List<CborValue> encoded =
            [
                .. CipherEditor.Cleaned(uris).Select(plain => CborValue.Map(
                    (CborValue.Text("uri"), CborValue.Text(plain)),
                    (CborValue.Text("match"), matches.GetValueOrDefault(plain) ?? CborValue.Null))),
            ];
            if (encoded.Count == 0)
            {
                Remove(data, "uris");
            }
            else
            {
                Set(data, "uris", CborValue.Array(encoded));
            }
        }
        else if (edit.Uri is { } uri)
        {
            List<CborValue> rows = [.. List(data, "uris")];
            if (uri.Length == 0)
            {
                if (rows.Count > 0)
                {
                    rows.RemoveAt(0);
                }
            }
            else if (rows.Count == 0)
            {
                rows.Add(CborValue.Map((CborValue.Text("uri"), CborValue.Text(uri)), (CborValue.Text("match"), CborValue.Null)));
            }
            else if (rows[0] is CborValue.Table first)
            {
                List<(CborValue Key, CborValue Value)> pairs = [.. first.Pairs];
                Set(pairs, "uri", CborValue.Text(uri));
                rows[0] = CborValue.Map(pairs);
            }

            if (rows.Count == 0)
            {
                Remove(data, "uris");
            }
            else
            {
                Set(data, "uris", CborValue.Array(rows));
            }
        }

        if (edit.Passkey is { } passkey)
        {
            static CborValue Optional(string? value) => value is null ? CborValue.Null : CborValue.Text(value);
            var credential = CborValue.Map(
                (CborValue.Text("credentialId"), CborValue.Text(passkey.CredentialId)),
                (CborValue.Text("keyType"), CborValue.Text("public-key")),
                (CborValue.Text("keyAlgorithm"), CborValue.Text("ECDSA")),
                (CborValue.Text("keyCurve"), CborValue.Text("P-256")),
                (CborValue.Text("keyValue"), CborValue.Text(passkey.KeyValue)),
                (CborValue.Text("rpId"), CborValue.Text(passkey.RpId)),
                (CborValue.Text("userHandle"), Optional(passkey.UserHandle)),
                (CborValue.Text("userName"), Optional(passkey.UserName)),
                (CborValue.Text("counter"), CborValue.Int(Math.Max(0, passkey.Counter))),
                (CborValue.Text("rpName"), Optional(passkey.RpName)),
                (CborValue.Text("userDisplayName"), Optional(passkey.UserDisplayName)),
                (CborValue.Text("discoverable"), CborValue.Bool(passkey.Discoverable)),
                (CborValue.Text("creationDate"), CborValue.Text(CipherEditor.PreciseTimestamp(passkey.CreationDate))));
            Set(data, "fido2Credentials", CborValue.Array(credential));
        }

        if (edit.PasskeyCounter is { } counter && Get(data, "fido2Credentials") is CborValue.List stored)
        {
            List<CborValue> credentials = [.. stored.Items];
            for (var index = 0; index < credentials.Count; index++)
            {
                if (credentials[index] is CborValue.Table table && credentials[index].Get("credentialId").AsText() == counter.CredentialId)
                {
                    List<(CborValue Key, CborValue Value)> pairs = [.. table.Pairs];
                    Set(pairs, "counter", CborValue.Int(Math.Max(0, counter.Counter)));
                    credentials[index] = CborValue.Map(pairs);
                }
            }

            Set(data, "fido2Credentials", CborValue.Array(credentials));
        }
    }

    // Plain Bitwarden JSON (for moving to an organization and, later, export)

    /// <summary>
    /// The item as a decrypted Bitwarden cipher object. <paramref name="metadata"/> gives the fields that are not in
    /// the blob (id, folder, dates).
    /// </summary>
    public JsonObject PlainDictionary(JsonObject metadata)
    {
        var result = new JsonObject();
        foreach (var name in (ReadOnlySpan<string>)["id", "organizationId", "folderId", "type", "reprompt", "favorite",
            "revisionDate", "creationDate", "deletedDate", "collectionIds"])
        {
            if (metadata.TryGetPropertyValue(name, out var value))
            {
                result[name] = value?.DeepClone();
            }
        }

        result["name"] = Name;
        result["notes"] = Notes;

        if (Fields is { Count: > 0 } fields)
        {
            result["fields"] = new JsonArray([.. fields.Select(field => (JsonNode?)new JsonObject
            {
                ["name"] = field.Name, ["value"] = field.Value, ["type"] = field.Type, ["linkedId"] = field.LinkedId,
            })]);
        }

        if (PasswordHistory is { Count: > 0 } history)
        {
            result["passwordHistory"] = new JsonArray([.. history.Select(entry => (JsonNode?)new JsonObject
            {
                ["password"] = entry.Password, ["lastUsedDate"] = entry.LastUsedDate,
            })]);
        }

        switch (Kind)
        {
            case CipherKind.Login:
                result["login"] = PlainLogin();
                break;
            case CipherKind.SecureNote:
                result["secureNote"] = new JsonObject { ["type"] = (int)(Get(TypeData, "secureNoteType").AsInt() ?? 0) };
                break;
            case { } other when other.PropertyObject() is { } property:
                var values = new JsonObject();
                foreach (var (name, value) in StringProperties)
                {
                    values[name] = value;
                }

                result[property] = values;
                break;
        }

        return result;
    }

    private JsonObject PlainLogin()
    {
        var data = TypeData;
        var login = new JsonObject
        {
            ["username"] = NonEmpty(data, "username"),
            ["password"] = NonEmpty(data, "password"),
            ["totp"] = NonEmpty(data, "totp"),
        };
        if (NonEmpty(data, "passwordRevisionDate") is { } revision)
        {
            login["passwordRevisionDate"] = revision;
        }

        if (List(data, "uris") is { Count: > 0 } uris)
        {
            login["uris"] = new JsonArray([.. uris.Select(uri => (JsonNode?)new JsonObject
            {
                ["uri"] = uri.Get("uri").AsText(), ["match"] = (int?)uri.Get("match").AsInt(),
            })]);
        }

        if (List(data, "fido2Credentials") is { Count: > 0 } credentials)
        {
            login["fido2Credentials"] = new JsonArray([.. credentials.Select(credential =>
            {
                var item = new JsonObject();
                foreach (var name in (ReadOnlySpan<string>)["credentialId", "keyType", "keyAlgorithm", "keyCurve", "keyValue",
                    "rpId", "rpName", "userHandle", "userName", "userDisplayName"])
                {
                    item[name] = credential.Get(name).AsText();
                }

                item["counter"] = (credential.Get("counter").AsInt() ?? 0).ToString(CultureInfo.InvariantCulture);
                item["discoverable"] = credential.Get("discoverable").AsBool() ?? true ? "true" : "false";
                item["creationDate"] = credential.Get("creationDate").AsText();
                return (JsonNode?)item;
            })]);
        }

        return login;
    }

    public override string ToString() => nameof(CipherBlob);

    private static PasskeyCredential? Passkey(CborValue credential)
    {
        string? Filled(string name) => credential.Get(name).AsText() is { Length: > 0 } text ? text : null;

        if (Filled("credentialId") is not { } credentialId
            || Filled("keyValue") is not { } keyValue
            || Filled("rpId") is not { } rpId
            || (credential.Get("keyAlgorithm").AsText() ?? "ECDSA") != "ECDSA"
            || (credential.Get("keyCurve").AsText() ?? "P-256") != "P-256")
        {
            return null;
        }

        return new PasskeyCredential
        {
            CredentialId = credentialId,
            KeyValue = keyValue,
            RpId = rpId,
            RpName = Filled("rpName"),
            UserHandle = Filled("userHandle"),
            UserName = Filled("userName"),
            UserDisplayName = Filled("userDisplayName"),
            Counter = (int)Math.Clamp(credential.Get("counter").AsInt() ?? 0, int.MinValue, int.MaxValue),
            Discoverable = credential.Get("discoverable").AsBool() ?? true,
            CreationDate = DateTimeOffset.TryParse(
                credential.Get("creationDate").AsText(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
                out var created)
                ? created
                : DateTimeOffset.MinValue,
        };
    }

    private static (CborValue, CborValue) Pair(string name) => (CborValue.Text(name), CborValue.Null);

    private static (CborValue, CborValue) Pair(string name, string value) => (CborValue.Text(name), CborValue.Text(value));

    private static CborValue TextOrNull(string value) => value.Length == 0 ? CborValue.Null : CborValue.Text(value);

    private static CborValue? Get(IReadOnlyList<(CborValue Key, CborValue Value)> pairs, string name)
    {
        var key = CborValue.Text(name);
        foreach (var pair in pairs)
        {
            if (pair.Key == key)
            {
                return pair.Value;
            }
        }

        return null;
    }

    private static IReadOnlyList<CborValue> List(IReadOnlyList<(CborValue Key, CborValue Value)> pairs, string name) =>
        Get(pairs, name).AsList() ?? [];

    private static string? NonEmpty(IReadOnlyList<(CborValue Key, CborValue Value)> pairs, string name) =>
        Get(pairs, name).AsText() is { Length: > 0 } text ? text : null;

    private static void Set(List<(CborValue Key, CborValue Value)> pairs, string name, CborValue value)
    {
        var key = CborValue.Text(name);
        var index = pairs.FindIndex(pair => pair.Key == key);
        if (index >= 0)
        {
            pairs[index] = (key, value);
        }
        else
        {
            pairs.Add((key, value));
        }
    }

    private static void Remove(List<(CborValue Key, CborValue Value)> pairs, string name)
    {
        var key = CborValue.Text(name);
        pairs.RemoveAll(pair => pair.Key == key);
    }

    /// <summary>The login part of a blob.</summary>
    public sealed record LoginData(
        string? Username,
        string? Password,
        string? Totp,
        IReadOnlyList<string> Uris,
        /// <summary>The match detection of each entry of <c>Uris</c> (see <see cref="UriMatch"/>).</summary>
        IReadOnlyList<int?> UriMatches,
        string? PasswordRevisionDate,
        bool HasPasskeys,
        IReadOnlyList<PasskeyCredential> Passkeys)
    {
        private bool PrintMembers(System.Text.StringBuilder builder) => false;
    }

    public sealed record FieldData(string? Name, string? Value, int Type, int? LinkedId)
    {
        private bool PrintMembers(System.Text.StringBuilder builder) => false;
    }

    public sealed record HistoryData(string Password, string? LastUsedDate)
    {
        private bool PrintMembers(System.Text.StringBuilder builder) => false;
    }
}

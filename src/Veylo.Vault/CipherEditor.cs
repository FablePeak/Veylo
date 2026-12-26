using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// Edits items by patching the server's own JSON, so what is not modeled (the per-item key, passkeys, custom fields,
/// attachments, newer fields) survives an edit untouched.
/// </summary>
public static class CipherEditor
{
    internal const int HistoryLimit = 5;

    /// <summary>The fields an item keeps when it moves to an organization.</summary>
    private static readonly string[] s_shared =
    [
        "type", "folderId", "name", "notes", "fields", "login", "card", "identity", "secureNote", "sshKey",
        "bankAccount", "driversLicense", "passport", "favorite", "reprompt", "passwordHistory",
    ];

    /// <summary>The JSON object holding a kind's properties; null for logins and notes.</summary>
    public static string? PropertyObject(this CipherKind kind) => kind switch
    {
        CipherKind.Card => "card",
        CipherKind.Identity => "identity",
        CipherKind.SshKey => "sshKey",
        CipherKind.BankAccount => "bankAccount",
        CipherKind.DriversLicense => "driversLicense",
        CipherKind.Passport => "passport",
        _ => null,
    };

    /// <summary>
    /// Items of an unknown type are read-only until their schema is understood, including writes of metadata only.
    /// </summary>
    /// <exception cref="CompatibilityException">The item is read-only.</exception>
    public static void RequireSupportedType(int type, bool hasFieldData = true)
    {
        if (!Enum.IsDefined((CipherKind)type))
        {
            throw new CompatibilityException(new CompatibilityError.UnsupportedType(type));
        }

        if (!hasFieldData)
        {
            throw new CompatibilityException(new CompatibilityError.UnavailableFields());
        }
    }

    /// <summary>
    /// A new item, as the body of a create request. A personal item of a V2 account is a sealed blob with a fresh item
    /// key; a V1 account and an organization vault encrypt field by field.
    /// </summary>
    public static byte[] NewCipher(CipherKind kind, CipherEdit edit, SymmetricKeyPair key, DateTimeOffset now)
    {
        var result = new JsonObject
        {
            ["type"] = (int)kind,
            ["favorite"] = edit.Favorite ?? false,
            ["reprompt"] = edit.Reprompt == true ? 1 : 0,
        };
        if (edit.Folder is { } folder)
        {
            result["folderId"] = folder.Id;
        }

        if (key.IsV2)
        {
            var raw = RandomNumberGenerator.GetBytes(64);
            try
            {
                using var itemKey = SymmetricKeyPair.FromCombined(raw);
                result["key"] = EncString.Wrap(raw, key).ToString();
                result["data"] = CipherBlob.Create(kind, edit, now).Seal(itemKey);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(raw);
            }

            return WireJson.Bytes(result);
        }

        if (kind == CipherKind.Login)
        {
            result["login"] = new JsonObject();
        }

        if (kind == CipherKind.SecureNote)
        {
            result["secureNote"] = new JsonObject { ["type"] = 0 };
        }

        if (kind.PropertyObject() is { } property)
        {
            result[property] = new JsonObject();
        }

        Apply(edit, result, key, now);
        return WireJson.Bytes(result);
    }

    /// <summary>
    /// The body of the update of one item: the item as the sync sent it, with the edit patched in.
    /// </summary>
    /// <exception cref="CompatibilityException">The item is read-only.</exception>
    public static byte[] UpdatedCipher(ReadOnlySpan<byte> raw, CipherEdit edit, SymmetricKeyPair key, DateTimeOffset now)
    {
        var item = Parsed(raw);
        var sealedData = item["data"].Text();
        var isBlob = SealedBlobFormat.IsSealedBlob(sealedData);
        Require(item, isBlob);

        // Optimistic concurrency: the server refuses the edit if someone changed the item meanwhile.
        if (item.TryGetPropertyValue("revisionDate", out var revision))
        {
            item["lastKnownRevisionDate"] = revision?.DeepClone();
        }

        if (isBlob)
        {
            item["data"] = CipherBlob.Unseal(sealedData!, key).Applying(edit, now).Seal(key);
            ApplyMetadata(edit, item);
            return WireJson.Bytes(item);
        }

        // Bitwarden's server also returns the fields as one `data` blob. Sent back, it wins over the fields that were
        // changed: the server answers 200 and keeps the old password and passkey (upstream issue 294). The fields
        // themselves are edited, so the stale copy never goes back.
        item.Remove("data");
        Apply(edit, item, key, now);
        return WireJson.Bytes(item);
    }

    /// <summary>
    /// A personal item encrypted again for an organization, as <c>PUT /ciphers/{id}/share</c> takes it: every field is
    /// decrypted with the item's key and encrypted with the organization's (the per-item key is dropped). Attachments
    /// move with it, their keys wrapped again.
    /// </summary>
    /// <exception cref="CompatibilityException">The item is read-only, or has an attachment without its own key.</exception>
    public static JsonObject SharedCipher(
        ReadOnlySpan<byte> raw, SymmetricKeyPair key, SymmetricKeyPair organizationKey, string organizationId)
    {
        var item = Parsed(raw);
        var sealedData = item["data"].Text();
        var isBlob = SealedBlobFormat.IsSealedBlob(sealedData);
        Require(item, isBlob);

        var attachments = new JsonObject();
        foreach (var attachment in (item["attachments"] as JsonArray ?? []).OfType<JsonObject>())
        {
            byte[]? fileKey = null;
            try
            {
                if (attachment["id"].Text() is not { } id || attachment["key"].Text() is not { } wrapped
                    || (fileKey = Opened(wrapped, key)) is null)
                {
                    throw new CompatibilityException(new CompatibilityError.LegacyAttachment());
                }

                var name = attachment["fileName"].Text() is { } encrypted && Decrypted(encrypted, key) is { } plain
                    ? plain
                    : "attachment";
                attachments[id] = new JsonObject
                {
                    ["fileName"] = EncString.Encrypt(Encoding.UTF8.GetBytes(name), organizationKey).ToString(),
                    ["key"] = EncString.Wrap(fileKey, organizationKey).ToString(),
                };
            }
            finally
            {
                CryptographicOperations.ZeroMemory(fileKey);
            }
        }

        var plainItem = new JsonObject();
        var source = isBlob ? CipherBlob.Unseal(sealedData!, key).PlainDictionary(item) : item;
        foreach (var field in s_shared)
        {
            if (source[field] is { } value)
            {
                plainItem[field] = isBlob ? value.DeepClone() : CipherFields.Decrypt(value, key, field);
            }
        }

        var result = (JsonObject)CipherFields.Encrypt(plainItem, organizationKey)!;
        result["organizationId"] = organizationId;
        result["key"] = null;
        if (attachments.Count > 0)
        {
            result["attachments2"] = attachments;
        }

        if (item.TryGetPropertyValue("revisionDate", out var revision))
        {
            result["lastKnownRevisionDate"] = revision?.DeepClone();
        }

        return result;
    }

    /// <summary>One item of a sync payload, or null when it is not there.</summary>
    public static byte[]? RawCipher(string id, ReadOnlySpan<byte> syncPayload) =>
        SyncCiphers(syncPayload).FirstOrDefault(cipher => Id(cipher) == id) is { } found ? RawData(found) : null;

    /// <summary>Every item of a sync payload, by id.</summary>
    public static IReadOnlyDictionary<string, byte[]> RawCiphers(ReadOnlySpan<byte> syncPayload)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var cipher in SyncCiphers(syncPayload))
        {
            if (Id(cipher) is { } id)
            {
                result[id] = RawData(cipher);
            }
        }

        return result;
    }

    /// <summary>ISO 8601 in UTC, to the second.</summary>
    internal static string Timestamp(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>The same with milliseconds.</summary>
    internal static string PreciseTimestamp(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>Websites as they are saved: trimmed, blank ones dropped.</summary>
    internal static IEnumerable<string> Cleaned(IEnumerable<string> uris) =>
        uris.Select(uri => uri.Trim()).Where(uri => uri.Length > 0);

    private static IEnumerable<JsonObject> SyncCiphers(ReadOnlySpan<byte> payload)
    {
        var root = WireJson.ParseObject(payload);
        return (root?["ciphers"] ?? root?["Ciphers"]) is JsonArray ciphers ? ciphers.OfType<JsonObject>() : [];
    }

    private static string? Id(JsonObject cipher) => (cipher["id"] ?? cipher["Id"]).Text();

    private static byte[] RawData(JsonObject cipher)
    {
        var type = (cipher["type"] ?? cipher["Type"]).Number();
        var named = !string.IsNullOrEmpty((cipher["name"] ?? cipher["Name"]).Text());
        var sealedBlob = SealedBlobFormat.IsSealedBlob((cipher["data"] ?? cipher["Data"]).Text());

        // Unknown schemas are opaque: even changing the case of a nested key can corrupt them.
        var opaque = (!named && !sealedBlob) || type is not { } known || !Enum.IsDefined((CipherKind)known);
        return WireJson.Bytes(opaque ? cipher : WireJson.NormalizedObject(cipher));
    }

    private static JsonObject Parsed(ReadOnlySpan<byte> raw) =>
        WireJson.ParseObject(raw) is { } item
            ? WireJson.NormalizedObject(item)
            : throw new ApiException(new ApiError.UnexpectedResponse(-1, "malformed cipher"));

    private static void Require(JsonObject item, bool isBlob) =>
        RequireSupportedType(item["type"].Number() ?? 0, isBlob || !string.IsNullOrEmpty(item["name"].Text()));

    private static byte[]? Opened(string encrypted, SymmetricKeyPair key)
    {
        try
        {
            return EncString.Parse(encrypted).Decrypt(key);
        }
        catch (CryptoException)
        {
            return null;
        }
    }

    private static string? Decrypted(string? encrypted, SymmetricKeyPair key)
    {
        if (encrypted is null)
        {
            return null;
        }

        try
        {
            return EncString.Parse(encrypted).DecryptString(key);
        }
        catch (CryptoException)
        {
            return null;
        }
    }

    /// <summary>The settings that are not part of a sealed blob.</summary>
    private static void ApplyMetadata(CipherEdit edit, JsonObject item)
    {
        if (edit.Favorite is { } favorite)
        {
            item["favorite"] = favorite;
        }

        if (edit.Reprompt is { } reprompt)
        {
            item["reprompt"] = reprompt ? 1 : 0;
        }

        if (edit.Folder is { } folder)
        {
            item["folderId"] = folder.Id;
        }
    }

    /// <summary>Field by field encryption: V1 accounts and organization vaults.</summary>
    private static void Apply(CipherEdit edit, JsonObject item, SymmetricKeyPair key, DateTimeOffset now)
    {
        JsonNode? Encrypt(string value) =>
            value.Length == 0 ? null : JsonValue.Create(EncString.Encrypt(Encoding.UTF8.GetBytes(value), key).ToString());
        JsonNode? Optional(string? value) => value is null ? null : Encrypt(value);
        string? Decrypt(JsonNode? node) => Decrypted(node.Text(), key);

        if (edit.Name is { } name)
        {
            item["name"] = Encrypt(name);
        }

        if (edit.Notes is { } notes)
        {
            item["notes"] = Encrypt(notes);
        }

        ApplyMetadata(edit, item);

        var type = item["type"].Number() ?? 0;
        if (((CipherKind)type).PropertyObject() is { } property && edit.Properties.Count > 0)
        {
            if (item[property] is not JsonObject properties)
            {
                item[property] = properties = [];
            }

            foreach (var (apiName, value) in edit.Properties)
            {
                properties[apiName] = Encrypt(value);
            }
        }

        if (edit.CustomFields is { } custom)
        {
            var linked = item["fields"].Objects()
                .Where(field => field["type"].Number() == (int)CustomFieldKind.Linked)
                .Select(field => field.DeepClone());
            var added = custom.Where(field => field.Kind != CustomFieldKind.Linked).Select(field => (JsonNode)new JsonObject
            {
                ["name"] = Encrypt(field.Name),
                ["value"] = Encrypt(field.Value),
                ["type"] = (int)field.Kind,
                ["linkedId"] = null,
            });
            item["fields"] = new JsonArray([.. linked.Concat(added)]);
        }

        if (type != (int)CipherKind.Login)
        {
            return;
        }

        if (item["login"] is not JsonObject login)
        {
            item["login"] = login = [];
        }

        if (edit.Username is { } username)
        {
            login["username"] = Encrypt(username);
        }

        if (edit.Totp is { } totp)
        {
            login["totp"] = Encrypt(totp);
        }

        if (edit.Password is { } password)
        {
            if (Decrypt(login["password"]) is { } old && old != password)
            {
                // Keep what was there: the previous password goes to the history, newest first.
                var time = Timestamp(now);
                var history = new JsonArray(new JsonObject { ["password"] = Encrypt(old), ["lastUsedDate"] = time });
                foreach (var entry in item["passwordHistory"].Objects().Take(HistoryLimit - 1))
                {
                    history.Add(entry.DeepClone());
                }

                item["passwordHistory"] = history;
                login["passwordRevisionDate"] = time;
            }

            login["password"] = Encrypt(password);
        }

        if (edit.Uris is { } uris)
        {
            var matches = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            if (edit.UriMatches is { } chosen)
            {
                foreach (var (uri, match) in chosen)
                {
                    matches[uri] = JsonValue.Create((int)match);
                }
            }
            else
            {
                foreach (var row in login["uris"].Objects())
                {
                    if (Decrypt(row["uri"]) is { } plain)
                    {
                        matches[plain] = row["match"];
                    }
                }
            }

            login["uris"] = new JsonArray([.. Cleaned(uris).Select(plain => (JsonNode)new JsonObject
            {
                ["uri"] = Encrypt(plain),
                ["match"] = matches.GetValueOrDefault(plain)?.DeepClone(),
            })]);
        }
        else if (edit.Uri is { } uri)
        {
            List<JsonNode> rows = [.. login["uris"].Objects().Select(row => row.DeepClone())];
            if (uri.Length == 0)
            {
                if (rows.Count > 0)
                {
                    rows.RemoveAt(0);
                }
            }
            else if (rows.Count == 0)
            {
                rows.Add(new JsonObject { ["uri"] = Encrypt(uri), ["match"] = null });
            }
            else
            {
                var first = (JsonObject)rows[0];
                first["uri"] = Encrypt(uri);
                first.Remove("uriChecksum"); // Stale after the change.
            }

            login["uris"] = new JsonArray([.. rows]);
        }

        if (edit.Passkey is { } passkey)
        {
            login["fido2Credentials"] = new JsonArray(new JsonObject
            {
                ["credentialId"] = Encrypt(passkey.CredentialId),
                ["keyType"] = Encrypt("public-key"),
                ["keyAlgorithm"] = Encrypt("ECDSA"),
                ["keyCurve"] = Encrypt("P-256"),
                ["keyValue"] = Encrypt(passkey.KeyValue),
                ["rpId"] = Encrypt(passkey.RpId),
                ["rpName"] = Optional(passkey.RpName),
                ["userHandle"] = Optional(passkey.UserHandle),
                ["userName"] = Optional(passkey.UserName),
                ["userDisplayName"] = Optional(passkey.UserDisplayName),
                ["counter"] = Encrypt(passkey.Counter.ToString(CultureInfo.InvariantCulture)),
                ["discoverable"] = Encrypt(passkey.Discoverable ? "true" : "false"),
                ["creationDate"] = PreciseTimestamp(passkey.CreationDate),
            });
        }

        if (edit.PasskeyCounter is { } counter)
        {
            foreach (var credential in login["fido2Credentials"].Objects())
            {
                if (Decrypt(credential["credentialId"]) == counter.CredentialId)
                {
                    credential["counter"] = Encrypt(counter.Counter.ToString(CultureInfo.InvariantCulture));
                }
            }
        }
    }
}

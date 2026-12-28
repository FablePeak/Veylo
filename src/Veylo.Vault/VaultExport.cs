using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault;

public enum ExportFormat
{
    /// <summary>Password-protected JSON, which any Bitwarden client opens with the file password.</summary>
    EncryptedJson,
    Json,
    Csv,
}

/// <summary>
/// The decrypted vault in Bitwarden's export shapes: the folders (or an organization's collections) and the items.
/// <see cref="Unreadable"/> counts items whose key does not open, which the file does not hold. It holds secrets.
/// </summary>
public sealed class ExportedVault
{
    internal ExportedVault(IReadOnlyList<JsonObject> groups, IReadOnlyList<JsonObject> items, bool organization, int unreadable) =>
        (Groups, Items, IsOrganization, Unreadable) = (groups, items, organization, unreadable);

    public IReadOnlyList<JsonObject> Groups { get; }

    public IReadOnlyList<JsonObject> Items { get; }

    public bool IsOrganization { get; }

    public int Unreadable { get; }

    public override string ToString() => nameof(ExportedVault);
}

/// <summary>
/// A finished export: the bytes of the file (they hold secrets unless it is password-protected), how many items it
/// holds, how many the format cannot carry and how many could not be read.
/// </summary>
public sealed record ExportFile(byte[] Data, int Count, int Skipped, int Unreadable)
{
    private bool PrintMembers(StringBuilder builder) => false;
}

/// <summary>Export in the formats of Bitwarden's official clients. Attachments and the Trash are left out.</summary>
public static class VaultExport
{
    private static readonly JsonWriterOptions s_indented = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>What is written before it moves on, so that little of the file waits in a second buffer.</summary>
    private const int PendingBytes = 64 * 1024;

    private static readonly string[] s_csvHeader =
    [
        "folder", "favorite", "type", "name", "notes", "fields", "reprompt",
        "login_uri", "login_username", "login_password", "login_totp",
    ];

    /// <summary>The personal vault: no organization items, nothing in Trash.</summary>
    /// <exception cref="CompatibilityException">The vault holds an item this client does not understand.</exception>
    /// <exception cref="ApiException">The saved vault cannot be read.</exception>
    public static ExportedVault Personal(byte[] syncData, SymmetricKeyPair userKey) =>
        Read(syncData, userKey, organizationId: null, Whole);

    /// <summary>One organization's vault with its collections: Bitwarden's organization export.</summary>
    /// <exception cref="CompatibilityException">The vault holds an item this client does not understand.</exception>
    /// <exception cref="ApiException">The saved vault cannot be read.</exception>
    public static ExportedVault Organization(byte[] syncData, SymmetricKeyPair userKey, string organizationId) =>
        Read(syncData, userKey, organizationId, Whole);

    private static ExportedVault Whole(VaultReader vault)
    {
        List<JsonObject> items = [.. vault.Items()];
        return new ExportedVault(vault.Groups, items, vault.IsOrganization, vault.Unreadable);
    }

    /// <summary>The file of one vault: the personal one, or an organization's.</summary>
    /// <exception cref="CompatibilityException">The vault holds an item this client does not understand.</exception>
    /// <exception cref="ApiException">The saved vault cannot be read.</exception>
    public static ExportFile File(
        byte[] syncData, SymmetricKeyPair userKey, ExportFormat format, string? filePassword = null, string? organizationId = null)
    {
        if (format == ExportFormat.EncryptedJson && string.IsNullOrEmpty(filePassword))
        {
            throw new ArgumentException("A password-protected export needs a file password.", nameof(filePassword));
        }

        // Each item is decrypted, written and forgotten: a big vault is never in memory as a whole.
        return Read(syncData, userKey, organizationId, vault =>
        {
            using var file = new SegmentedBuffer();
            var (count, skipped) = (0, 0);
            switch (format)
            {
                case ExportFormat.Json:
                    using (var writer = new Utf8JsonWriter(file, s_indented))
                    {
                        count = Write(writer, vault.Groups, vault.Items(), vault.IsOrganization);
                    }

                    break;
                case ExportFormat.EncryptedJson:
                    WriteProtected(file, filePassword!, kdf: null, stream =>
                    {
                        using var writer = new Utf8JsonWriter(stream, s_indented);
                        count = Write(writer, vault.Groups, vault.Items(), vault.IsOrganization);
                    });
                    break;
                default:
                    (count, skipped) = WriteCsv(file, vault.Groups, vault.Items(), vault.IsOrganization);
                    break;
            }

            return new ExportFile(file.ToArray(), count, skipped, vault.Unreadable);
        });
    }

    public static byte[] Json(ExportedVault vault)
    {
        using var file = new SegmentedBuffer();
        using (var writer = new Utf8JsonWriter(file, s_indented))
        {
            Write(writer, vault.Groups, vault.Items, vault.IsOrganization);
        }

        return file.ToArray();
    }

    /// <returns>How many items were written.</returns>
    private static int Write(Utf8JsonWriter writer, IReadOnlyList<JsonObject> groups, IEnumerable<JsonObject> items, bool isOrganization)
    {
        writer.WriteStartObject();
        writer.WriteBoolean("encrypted", false);
        writer.WriteStartArray(isOrganization ? "collections" : "folders");
        foreach (var group in groups) group.WriteTo(writer);
        writer.WriteEndArray();
        writer.WriteStartArray("items");
        var count = 0;
        foreach (var item in items)
        {
            item.WriteTo(writer);
            count++;
            if (writer.BytesPending > PendingBytes) writer.Flush();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        return count;
    }

    /// <summary>Bitwarden's password-protected export: the plain JSON encrypted with a key made from the file password.</summary>
    public static byte[] PasswordProtected(byte[] plainJson, string password, KdfConfig? kdf = null)
    {
        using var file = new SegmentedBuffer();
        WriteProtected(file, password, kdf, stream => stream.Write(plainJson));
        return file.ToArray();
    }

    private static void WriteProtected(SegmentedBuffer file, string password, KdfConfig? kdf, Action<Stream> writePlain)
    {
        kdf ??= new KdfConfig.Pbkdf2(600_000);
        var (type, iterations, memory, parallelism) = kdf switch
        {
            KdfConfig.Pbkdf2(var rounds) => (0, rounds, (int?)null, (int?)null),
            KdfConfig.Argon2Id(var rounds, var size, var lanes) => (1, rounds, size, lanes),
        };
        var salt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        using var key = Kdf.PasswordKey(password, salt, kdf);
        using var writer = new Utf8JsonWriter(file, s_indented);
        writer.WriteStartObject();
        writer.WriteBoolean("encrypted", true);
        writer.WriteBoolean("passwordProtected", true);
        writer.WriteString("salt", salt);
        writer.WriteString(
            "encKeyValidation_DO_NOT_EDIT", EncString.Encrypt(Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("D")), key).ToString());
        writer.WritePropertyName("data");
        LongEncString.Encrypt(key, writePlain, (text, isLast) =>
        {
            writer.WriteStringValueSegment(text, isLast);
            writer.Flush();
        });
        writer.WriteNumber("kdfType", type);
        writer.WriteNumber("kdfIterations", iterations);
        WriteOptional("kdfMemory", memory);
        WriteOptional("kdfParallelism", parallelism);
        writer.WriteEndObject();

        void WriteOptional(string name, int? value)
        {
            if (value is { } number) writer.WriteNumber(name, number);
            else writer.WriteNull(name);
        }
    }

    /// <summary>Bitwarden CSV: logins and secure notes only, as the format holds nothing else.</summary>
    public static (byte[] Data, int Skipped) Csv(ExportedVault vault)
    {
        using var file = new SegmentedBuffer();
        var (_, skipped) = WriteCsv(file, vault.Groups, vault.Items, vault.IsOrganization);
        return (file.ToArray(), skipped);
    }

    private static (int Count, int Skipped) WriteCsv(
        SegmentedBuffer file, IReadOnlyList<JsonObject> groups, IEnumerable<JsonObject> items, bool isOrganization)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            if (group["id"].Text() is { } id)
            {
                names.TryAdd(id, group["name"].Text() ?? "");
            }
        }

        // An organization's file has "collections" (a list of names) instead of "folder", and no "favorite".
        Veylo.Vault.Csv.Write(isOrganization ? ["collections", .. s_csvHeader[2..]] : s_csvHeader, file);
        var (count, skipped) = (0, 0);
        foreach (var item in items)
        {
            var type = (CipherKind)(item["type"].Number() ?? 0);
            if (type is not (CipherKind.Login or CipherKind.SecureNote))
            {
                skipped++;
                continue;
            }

            var login = item["login"] as JsonObject;
            var fields = item["fields"].Objects().Select(field => $"{field["name"].Text()}: {field["value"].Text()}");
            var uris = (login?["uris"].Objects() ?? []).Select(uri => uri["uri"].Text()).OfType<string>();
            var group = isOrganization
                ? string.Join(',', (item["collectionIds"] as JsonArray ?? [])
                    .Select(id => id.Text() is { } known ? names.GetValueOrDefault(known) : null).OfType<string>())
                : item["folderId"].Text() is { } folder ? names.GetValueOrDefault(folder) ?? "" : "";
            string[] start = isOrganization ? [group] : [group, item["favorite"].Boolean() == true ? "1" : ""];
            Veylo.Vault.Csv.Write(
            [
                .. start,
                type == CipherKind.Login ? "login" : "note",
                item["name"].Text() ?? "",
                item["notes"].Text() ?? "",
                string.Join('\n', fields),
                (item["reprompt"].Number() ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture),
                string.Join(',', uris),
                login?["username"].Text() ?? "",
                login?["password"].Text() ?? "",
                login?["totp"].Text() ?? "",
            ], file);
            count++;
        }

        return (count, skipped);
    }

    private static T Read<T>(byte[] syncData, SymmetricKeyPair userKey, string? organizationId, Func<VaultReader, T> use)
    {
        try
        {
            return WireObject.Parse(syncData, json =>
            {
                var profile = SyncResponse.ProfileData.Read(json.RequiredObject("profile"));
                profile.Validate(userKey);
                using var keyring = new Keyring(userKey, profile);
                return use(new VaultReader(json, keyring, organizationId));
            });
        }
        catch (WireFormatException error)
        {
            throw SyncResponse.Unreadable(error);
        }
    }

    /// <summary>Reads one vault of a sync payload. The items are decrypted one at a time, as they are asked for.</summary>
    private sealed class VaultReader
    {
        private readonly WireObject _sync;
        private readonly Keyring _keyring;
        private readonly string? _organizationId;

        public VaultReader(WireObject sync, Keyring keyring, string? organizationId)
        {
            (_sync, _keyring, _organizationId) = (sync, keyring, organizationId);
            if (organizationId is null)
            {
                Groups = [.. SyncResponse.ReadFolders(sync).Select(folder => new JsonObject
                {
                    ["id"] = folder.Id,
                    ["name"] = Decrypted(folder.Name, keyring.UserKey),
                })];
                return;
            }

            var key = keyring.Key(organizationId, null)
                ?? throw new ApiException(new ApiError.UnexpectedResponse(-1, "no key for this organization"));
            Groups = [.. SyncResponse.ReadCollections(sync).Where(collection => collection.OrganizationId == organizationId)
                .Select(collection => new JsonObject
                {
                    ["id"] = collection.Id,
                    ["organizationId"] = organizationId,
                    ["externalId"] = null,
                    ["name"] = Decrypted(collection.Name, key),
                })];
        }

        public bool IsOrganization => _organizationId is not null;

        public IReadOnlyList<JsonObject> Groups { get; }

        /// <summary>How many items so far could not be read.</summary>
        public int Unreadable { get; private set; }

        /// <exception cref="CompatibilityException">
        /// An item is not understood. What was made until then is thrown away: a partial export would pass for a whole one.
        /// </exception>
        public IEnumerable<JsonObject> Items()
        {
            Unreadable = 0;
            foreach (var element in _sync.RequiredElements("ciphers"))
            {
                var cipher = SyncResponse.Cipher.Read(WireObject.From(element, "ciphers"));
                if (cipher.OrganizationId != _organizationId || cipher.DeletedDate is not null)
                {
                    continue;
                }

                CipherEditor.RequireSupportedType(cipher.Type, cipher.HasFieldData);
                if (_keyring.Key(cipher) is { } key && WireJson.ParseObject(JsonMarshal.GetRawUtf8Value(element)) is { } stored
                    && Item(cipher, WireJson.CamelCased(stored), key) is { } item)
                {
                    yield return item;
                }
                else
                {
                    Unreadable++;
                }
            }
        }

        private JsonObject? Item(SyncResponse.Cipher cipher, JsonObject stored, SymmetricKeyPair key)
        {
            JsonObject? plain = null;
            if (cipher.IsSealedBlob && cipher.Data is { } blob)
            {
                try
                {
                    plain = CipherBlob.Unseal(blob, key).PlainDictionary(stored);
                }
                catch (CryptoException)
                {
                    // An item that is only a blob cannot be read field by field either.
                    if (cipher.Name.Length == 0)
                    {
                        return null;
                    }
                }
            }

            var item = Exported(plain ?? Opened(stored, key));
            if (_organizationId is not null)
            {
                item["organizationId"] = _organizationId;
                item["folderId"] = null;
                item["collectionIds"] = stored["collectionIds"]?.DeepClone() ?? new JsonArray();
            }

            return item;
        }

        /// <summary>The fields that an export has. Decrypting the others would be work for nothing.</summary>
        private static JsonObject Opened(JsonObject stored, SymmetricKeyPair key)
        {
            var kind = ((CipherKind)(stored["type"].Number() ?? 0)).PropertyObject();
            var plain = new JsonObject();
            foreach (var (name, value) in stored)
            {
                if (name == kind || name is "login" or "secureNote" || s_exported.Contains(name))
                {
                    plain[name] = CipherFields.Decrypt(value, key, name);
                }
            }

            return plain;
        }
    }

    private static readonly string[] s_exported =
    [
        "id", "organizationId", "folderId", "type", "reprompt", "name", "notes", "favorite", "fields", "passwordHistory",
        "revisionDate", "creationDate", "deletedDate",
    ];

    /// <summary>
    /// The fields Bitwarden's export has, moved out of <paramref name="cipher"/>. The server's own (keys, attachments,
    /// permissions) are left out.
    /// </summary>
    private static JsonObject Exported(JsonObject cipher)
    {
        var item = new JsonObject();
        foreach (var name in s_exported)
        {
            item[name] = Moved(cipher, name);
        }

        item["collectionIds"] = null;
        var type = (CipherKind)(item["type"].Number() ?? 0);
        switch (type)
        {
            case CipherKind.Login:
                var login = Moved(cipher, "login") as JsonObject ?? [];
                login.Remove("passwordRevisionDate");
                if (login["uris"] is JsonArray uris)
                {
                    login["uris"] = new JsonArray([.. uris.OfType<JsonObject>().Select(uri => (JsonNode)new JsonObject
                    {
                        ["uri"] = Moved(uri, "uri"),
                        ["match"] = Moved(uri, "match"),
                    })]);
                }

                item["login"] = login;
                break;
            case CipherKind.SecureNote:
                item["secureNote"] = Moved(cipher, "secureNote") ?? new JsonObject { ["type"] = 0 };
                break;
            default:
                // Cards, identities, SSH keys and the documents, under Bitwarden's own names.
                if (type.PropertyObject() is { } property)
                {
                    item[property] = Moved(cipher, property) ?? new JsonObject();
                }

                break;
        }

        return item;
    }

    private static JsonNode? Moved(JsonObject source, string name)
    {
        source.TryGetPropertyValue(name, out var value);
        source.Remove(name);
        return value;
    }

    private static string Decrypted(string encrypted, SymmetricKeyPair key)
    {
        try
        {
            return EncString.Parse(encrypted).DecryptString(key);
        }
        catch (CryptoException)
        {
            return encrypted;
        }
    }
}

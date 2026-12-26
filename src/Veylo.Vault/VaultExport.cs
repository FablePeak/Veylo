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

    private static readonly string[] s_csvHeader =
    [
        "folder", "favorite", "type", "name", "notes", "fields", "reprompt",
        "login_uri", "login_username", "login_password", "login_totp",
    ];

    /// <summary>The personal vault: no organization items, nothing in Trash.</summary>
    /// <exception cref="CompatibilityException">The vault holds an item this client does not understand.</exception>
    /// <exception cref="ApiException">The saved vault cannot be read.</exception>
    public static ExportedVault Personal(byte[] syncData, SymmetricKeyPair userKey)
    {
        var sync = Read(syncData, userKey);
        using var keyring = new Keyring(userKey, sync.Profile);
        var folders = (sync.Folders ?? []).Select(folder => new JsonObject
        {
            ["id"] = folder.Id,
            ["name"] = Decrypted(folder.Name, userKey),
        }).ToList();
        var (items, unreadable) = Items(syncData, sync, keyring, organizationId: null);
        return new ExportedVault(folders, items, organization: false, unreadable);
    }

    /// <summary>One organization's vault with its collections: Bitwarden's organization export.</summary>
    /// <exception cref="CompatibilityException">The vault holds an item this client does not understand.</exception>
    /// <exception cref="ApiException">The saved vault cannot be read.</exception>
    public static ExportedVault Organization(byte[] syncData, SymmetricKeyPair userKey, string organizationId)
    {
        var sync = Read(syncData, userKey);
        using var keyring = new Keyring(userKey, sync.Profile);
        var key = keyring.Key(organizationId, null)
            ?? throw new ApiException(new ApiError.UnexpectedResponse(-1, "no key for this organization"));
        var collections = (sync.Collections ?? []).Where(collection => collection.OrganizationId == organizationId)
            .Select(collection => new JsonObject
            {
                ["id"] = collection.Id,
                ["organizationId"] = organizationId,
                ["externalId"] = null,
                ["name"] = Decrypted(collection.Name, key),
            }).ToList();
        var (items, unreadable) = Items(syncData, sync, keyring, organizationId);
        return new ExportedVault(collections, items, organization: true, unreadable);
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

        var vault = organizationId is null ? Personal(syncData, userKey) : Organization(syncData, userKey, organizationId);
        byte[] data;
        var skipped = 0;
        switch (format)
        {
            case ExportFormat.Json:
                data = Json(vault);
                break;
            case ExportFormat.EncryptedJson:
                var plain = Json(vault);
                data = PasswordProtected(plain, filePassword!);
                CryptographicOperations.ZeroMemory(plain);
                break;
            default:
                (data, skipped) = Csv(vault);
                break;
        }

        return new ExportFile(data, vault.Items.Count - skipped, skipped, vault.Unreadable);
    }

    public static byte[] Json(ExportedVault vault) => Indented(new JsonObject
    {
        ["encrypted"] = false,
        [vault.IsOrganization ? "collections" : "folders"] = new JsonArray([.. vault.Groups.Select(group => group.DeepClone())]),
        ["items"] = new JsonArray([.. vault.Items.Select(item => item.DeepClone())]),
    });

    /// <summary>Bitwarden's password-protected export: the plain JSON encrypted with a key made from the file password.</summary>
    public static byte[] PasswordProtected(byte[] plainJson, string password, KdfConfig? kdf = null)
    {
        kdf ??= new KdfConfig.Pbkdf2(600_000);
        var salt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        using var key = Kdf.PasswordKey(password, salt, kdf);
        var result = new JsonObject
        {
            ["encrypted"] = true,
            ["passwordProtected"] = true,
            ["salt"] = salt,
            ["encKeyValidation_DO_NOT_EDIT"] = EncString.Encrypt(Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("D")), key).ToString(),
            ["data"] = EncString.Encrypt(plainJson, key).ToString(),
        };
        var (type, iterations, memory, parallelism) = kdf switch
        {
            KdfConfig.Pbkdf2(var rounds) => (0, rounds, (int?)null, (int?)null),
            KdfConfig.Argon2Id(var rounds, var size, var lanes) => (1, rounds, size, lanes),
        };
        result["kdfType"] = type;
        result["kdfIterations"] = iterations;
        result["kdfMemory"] = memory;
        result["kdfParallelism"] = parallelism;
        return Indented(result);
    }

    /// <summary>Bitwarden CSV: logins and secure notes only, as the format holds nothing else.</summary>
    public static (byte[] Data, int Skipped) Csv(ExportedVault vault)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in vault.Groups)
        {
            if (group["id"].Text() is { } id)
            {
                names.TryAdd(id, group["name"].Text() ?? "");
            }
        }

        // An organization's file has "collections" (a list of names) instead of "folder", and no "favorite".
        List<IReadOnlyList<string>> rows =
            [vault.IsOrganization ? ["collections", .. s_csvHeader[2..]] : s_csvHeader];
        var skipped = 0;
        foreach (var item in vault.Items)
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
            var group = vault.IsOrganization
                ? string.Join(',', (item["collectionIds"] as JsonArray ?? [])
                    .Select(id => id.Text() is { } known ? names.GetValueOrDefault(known) : null).OfType<string>())
                : item["folderId"].Text() is { } folder ? names.GetValueOrDefault(folder) ?? "" : "";
            string[] start = vault.IsOrganization ? [group] : [group, item["favorite"].Boolean() == true ? "1" : ""];
            rows.Add(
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
            ]);
        }

        return (Encoding.UTF8.GetBytes(Veylo.Vault.Csv.Write(rows)), skipped);
    }

    private static SyncResponse Read(byte[] syncData, SymmetricKeyPair userKey)
    {
        var sync = SyncResponse.Decode(syncData);
        sync.Profile.Validate(userKey);
        return sync;
    }

    private static (List<JsonObject> Items, int Unreadable) Items(
        byte[] syncData, SyncResponse sync, Keyring keyring, string? organizationId)
    {
        var raw = CipherEditor.RawCiphers(syncData);
        List<JsonObject> items = [];
        var unreadable = 0;
        foreach (var cipher in sync.Ciphers)
        {
            if (cipher.OrganizationId != organizationId || cipher.DeletedDate is not null)
            {
                continue;
            }

            // Before anything is written: a partial export would pass for a whole one.
            CipherEditor.RequireSupportedType(cipher.Type, cipher.HasFieldData);
            if (!raw.TryGetValue(cipher.Id, out var data) || keyring.Key(cipher) is not { } key
                || WireJson.ParseObject(data) is not { } stored)
            {
                unreadable++;
                continue;
            }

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
                        unreadable++;
                        continue;
                    }
                }
            }

            var item = Exported(plain ?? (JsonObject)CipherFields.Decrypt(stored, key)!);
            if (organizationId is not null)
            {
                item["organizationId"] = organizationId;
                item["folderId"] = null;
                item["collectionIds"] = stored["collectionIds"]?.DeepClone() ?? new JsonArray();
            }

            items.Add(item);
        }

        return (items, unreadable);
    }

    /// <summary>The fields Bitwarden's export has. The server's own (keys, attachments, permissions) are left out.</summary>
    private static JsonObject Exported(JsonObject cipher)
    {
        var item = new JsonObject();
        foreach (var name in (ReadOnlySpan<string>)["id", "organizationId", "folderId", "type", "reprompt", "name", "notes",
            "favorite", "fields", "passwordHistory", "revisionDate", "creationDate", "deletedDate"])
        {
            item[name] = cipher[name]?.DeepClone();
        }

        item["collectionIds"] = null;
        var type = (CipherKind)(cipher["type"].Number() ?? 0);
        switch (type)
        {
            case CipherKind.Login:
                var login = cipher["login"] is JsonObject source ? (JsonObject)source.DeepClone() : [];
                login.Remove("passwordRevisionDate");
                if (login["uris"] is JsonArray uris)
                {
                    login["uris"] = new JsonArray([.. uris.OfType<JsonObject>().Select(uri => (JsonNode)new JsonObject
                    {
                        ["uri"] = uri["uri"]?.DeepClone(),
                        ["match"] = uri["match"]?.DeepClone(),
                    })]);
                }

                item["login"] = login;
                break;
            case CipherKind.SecureNote:
                item["secureNote"] = cipher["secureNote"]?.DeepClone() ?? new JsonObject { ["type"] = 0 };
                break;
            default:
                // Cards, identities, SSH keys and the documents, under Bitwarden's own names.
                if (type.PropertyObject() is { } property)
                {
                    item[property] = cipher[property]?.DeepClone() ?? new JsonObject();
                }

                break;
        }

        return item;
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

    private static byte[] Indented(JsonObject node)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, s_indented))
        {
            node.WriteTo(writer);
        }

        return buffer.WrittenSpan.ToArray();
    }
}

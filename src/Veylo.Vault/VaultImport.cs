using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// Reads the files of Bitwarden's official clients (plain, password-protected and account-encrypted JSON, CSV), of
/// browsers and of other password managers, and makes the encrypted bodies that import them.
/// </summary>
public static partial class VaultImport
{
    /// <summary>The most items one request may carry.</summary>
    public const int BatchLimit = 5_000;

    /// <summary>The largest file that is read. A 1Password export with documents can be big.</summary>
    public const int MaxFileBytes = 256 * 1024 * 1024;

    /// <summary>The names of a cipher's values that are not texts.</summary>
    private static readonly string[] s_numbers = ["type", "linkedId", "match", "favorite", "reprompt"];

    /// <param name="password">The file password of a password-protected export.</param>
    /// <param name="accountKey">Opens account-encrypted exports made from the same account.</param>
    /// <exception cref="ImportException">The file cannot be imported.</exception>
    public static ImportPreview Preview(byte[] data, string? password = null, SymmetricKeyPair? accountKey = null)
    {
        if (data.Length > MaxFileBytes)
        {
            throw new ImportException(ImportError.TooLarge);
        }

        if (data.AsSpan().StartsWith("PK\u0003\u0004"u8))
        {
            return OnePux(data);
        }

        // A KeePass database, .kdbx.
        if (data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x03, 0xD9, 0xA2, 0x9A, 0x67, 0xFB, 0x4B, 0xB5]))
        {
            throw new ImportException(ImportError.KeePass);
        }

        // Replacement characters would silently change a password. Trailing spaces are data in CSV.
        if (!Utf8.IsValid(data))
        {
            throw new ImportException(ImportError.Unsupported);
        }

        var text = Trimmed(data);
        if (text.IsEmpty)
        {
            throw new ImportException(ImportError.Empty);
        }

        if (text.Span[0] == '<')
        {
            throw new ImportException(text.Span.IndexOf("<KeePassFile"u8) >= 0 ? ImportError.KeePass : ImportError.Unsupported);
        }

        if (text.Span[0] == '{')
        {
            while (text.Span.EndsWith(s_byteOrderMark)) text = text[..^s_byteOrderMark.Length];
            return BitwardenJson(text, password, accountKey);
        }

        return FromCsv(Encoding.UTF8.GetString(text.Span));
    }

    private static ReadOnlySpan<byte> s_byteOrderMark => [0xEF, 0xBB, 0xBF];

    /// <summary>Without white space and byte order marks at the start.</summary>
    private static ReadOnlyMemory<byte> Trimmed(ReadOnlyMemory<byte> text)
    {
        while (Rune.DecodeFromUtf8(text.Span, out var rune, out var length) == OperationStatus.Done
            && (Rune.IsWhiteSpace(rune) || rune.Value == '\uFEFF'))
        {
            text = text[length..];
        }

        return text;
    }

    // Bitwarden JSON

    private static ImportPreview BitwardenJson(ReadOnlyMemory<byte> text, string? password, SymmetricKeyPair? accountKey)
    {
        using var document = WireJson.ParseDocument(text) ?? throw new ImportException(ImportError.Unsupported);
        var root = document.RootElement;
        var encrypted = root.Field("encrypted") is { ValueKind: JsonValueKind.True };
        if (encrypted && root.Field("passwordProtected") is { ValueKind: JsonValueKind.True })
        {
            return PasswordProtected(root, password);
        }

        var format = ImportFormat.BitwardenJson;
        IReadOnlyList<JsonObject> folderSource = [.. root.Entries("folders").Select(WireJson.Object)];
        // One at a time: the file can hold many thousands.
        var itemSource = root.Entries("items").Select(WireJson.Object);
        if (encrypted)
        {
            if (accountKey is null
                || (root.Field("encKeyValidation_DO_NOT_EDIT").Text() is { } check && Opened(check, accountKey) is null))
            {
                throw new ImportException(ImportError.OtherAccount);
            }

            folderSource = [.. folderSource.Select(folder => (JsonObject)CipherFields.Decrypt(folder, accountKey)!)];
            itemSource = itemSource.Select(item => AccountDecrypted(item, accountKey));
            format = ImportFormat.BitwardenAccountEncrypted;
        }

        // Organization exports group by collection; they import as folders, or as collections into an organization.
        var byCollection = folderSource.Count == 0 && root.Field("collections") is not null;
        IReadOnlyList<JsonObject> groups = byCollection ? [.. root.Entries("collections").Select(WireJson.Object)] : folderSource;
        var folders = groups.Select(group => group["name"].Text() ?? "").ToList();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < groups.Count; i++)
        {
            if (groups[i]["id"].Text() is { } id)
            {
                index.TryAdd(id, i);
            }
        }

        List<ImportedItem> items = [];
        List<ImportProblem> problems = [];
        var number = 0;
        foreach (var raw in itemSource)
        {
            number++;
            var group = byCollection
                ? raw["collectionIds"] is JsonArray { Count: > 0 } ids ? ids[0].Text() : null
                : raw["folderId"].Text();
            if (Importable(raw) is not { } item)
            {
                problems.Add(new ImportProblem.UnknownType(number));
                continue;
            }

            items.Add(new ImportedItem(item, group is not null && index.TryGetValue(group, out var folder) ? folder : null));
        }

        if (items.Count == 0 && folders.Count == 0)
        {
            throw new ImportException(problems.Count == 0 ? ImportError.Empty : ImportError.Unsupported);
        }

        return new ImportPreview(format, folders, items, problems);
    }

    private static ImportPreview PasswordProtected(JsonElement root, string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new ImportException(ImportError.PasswordRequired);
        }

        if (root.Field("salt").Text() is not { } salt || root.Field("data") is not { ValueKind: JsonValueKind.String } data
            || root.Field("encKeyValidation_DO_NOT_EDIT").Text() is not { } check)
        {
            throw new ImportException(ImportError.Unsupported);
        }

        KdfConfig kdf = root.Field("kdfType").Number() == 1
            ? new KdfConfig.Argon2Id(
                root.Field("kdfIterations").Number() ?? 3, root.Field("kdfMemory").Number() ?? 64,
                root.Field("kdfParallelism").Number() ?? 4)
            : new KdfConfig.Pbkdf2(root.Field("kdfIterations").Number() ?? 600_000);
        SymmetricKeyPair key;
        try
        {
            key = Kdf.PasswordKey(password, salt, kdf);
        }
        catch (CryptoException)
        {
            // Settings outside the limits.
            throw new ImportException(ImportError.Unsupported);
        }

        using (key)
        {
            if (Opened(check, key) is null || Opened(data, key) is not { } plain)
            {
                throw new ImportException(ImportError.WrongPassword);
            }

            try
            {
                return BitwardenJson(plain, password: null, accountKey: null) with { Format = ImportFormat.BitwardenPasswordProtected };
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
            }
        }
    }

    private static ArraySegment<byte>? Opened(JsonElement encrypted, SymmetricKeyPair key)
    {
        try
        {
            // The text of the file itself, unless a program wrote "+" or "/" as an escape.
            var text = JsonMarshal.GetRawUtf8Value(encrypted)[1..^1];
            return LongEncString.Decrypt(text.Contains((byte)'\\') ? Encoding.UTF8.GetBytes(encrypted.GetString()!) : text, key);
        }
        catch (CryptoException)
        {
            return null;
        }
    }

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

    /// <summary>One item of an account-encrypted export. Items with their own key are opened with it.</summary>
    private static JsonObject AccountDecrypted(JsonObject item, SymmetricKeyPair accountKey)
    {
        SymmetricKeyPair? itemKey = null;
        try
        {
            if (item["key"].Text() is { } wrapped && Opened(wrapped, accountKey) is { } raw)
            {
                try
                {
                    itemKey = SymmetricKeyPair.FromCombined(raw);
                }
                catch (CryptoException)
                {
                    // Not a key: the fields are tried with the account key.
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(raw);
                }
            }

            var key = itemKey ?? accountKey;
            if (item["data"].Text() is { } blob && SealedBlobFormat.IsSealedBlob(blob))
            {
                try
                {
                    return CipherBlob.Unseal(blob, key).PlainDictionary(item);
                }
                catch (CryptoException)
                {
                    // Read field by field instead.
                }
            }

            return (JsonObject)CipherFields.Decrypt(item, key)!;
        }
        finally
        {
            itemKey?.Dispose();
        }
    }

    /// <summary>The parts of an export item that a new cipher takes. Ids, dates and collections are the server's.</summary>
    private static JsonObject? Importable(JsonObject raw)
    {
        if (raw["type"].Number() is not { } type || !Enum.IsDefined((CipherKind)type))
        {
            return null;
        }

        var item = new JsonObject
        {
            ["type"] = type,
            ["favorite"] = raw["favorite"].Boolean() ?? false,
            ["reprompt"] = raw["reprompt"].Number() ?? 0,
            ["name"] = raw["name"].Text() is { Length: > 0 } name ? name : "--",
        };
        foreach (var field in (ReadOnlySpan<string>)["notes", "fields", "passwordHistory"])
        {
            if (raw[field] is { } value)
            {
                item[field] = value.DeepClone();
            }
        }

        switch ((CipherKind)type)
        {
            case CipherKind.Login:
                var login = raw["login"] is JsonObject source ? (JsonObject)source.DeepClone() : [];
                login.Remove("passwordRevisionDate");
                if (login["uris"].Objects() is { Count: > 0 } uris)
                {
                    login["uris"] = new JsonArray([.. uris.Select(uri => (JsonNode)new JsonObject
                    {
                        ["uri"] = uri["uri"]?.DeepClone(),
                        ["match"] = uri["match"]?.DeepClone(),
                    })]);
                }

                item["login"] = login;
                break;
            case CipherKind.SecureNote:
                item["secureNote"] = raw["secureNote"] is JsonObject note ? note.DeepClone() : new JsonObject { ["type"] = 0 };
                break;
            case var other when other.PropertyObject() is { } property:
                item[property] = raw[property] is JsonObject properties ? properties.DeepClone() : new JsonObject();
                break;
        }

        Stringify(item);
        return item;
    }

    /// <summary>
    /// Only texts are encrypted before they are sent. A file that writes a value as a number (a card month, say) would
    /// send it in the clear, so such values become texts.
    /// </summary>
    private static void Stringify(JsonNode node)
    {
        switch (node)
        {
            case JsonObject value:
                foreach (var name in value.Select(pair => pair.Key).ToList())
                {
                    if (value[name] is JsonValue scalar && scalar.Text() is null)
                    {
                        if (!s_numbers.Contains(name))
                        {
                            value[name] = scalar.ToJsonString();
                        }
                    }
                    else if (value[name] is { } child)
                    {
                        Stringify(child);
                    }
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonValue scalar && scalar.Text() is null)
                    {
                        array[i] = scalar.ToJsonString();
                    }
                    else if (array[i] is { } child)
                    {
                        Stringify(child);
                    }
                }

                break;
        }
    }

    // Requests

    /// <summary>
    /// Splits a large import into requests of at most <paramref name="limit"/> items. Items are grouped by folder, and
    /// a folder that fits stays in one batch, so that it is created once.
    /// </summary>
    /// <param name="folders">When given, folders of the same name count as one.</param>
    public static IReadOnlyList<IReadOnlyList<ImportedItem>> Batches(
        IReadOnlyList<ImportedItem> items, int limit = BatchLimit, IReadOnlyList<string>? folders = null)
    {
        if (items.Count <= limit)
        {
            return [items];
        }

        var first = FirstOf(folders ?? []);
        List<List<ImportedItem>> batches = [[]];
        foreach (var group in items.GroupBy(item => item.Folder is not { } folder ? -1 : folders is null ? folder : first[folders[folder]]).OrderBy(group => group.Key))
        {
            foreach (var part in group.Chunk(limit))
            {
                if (batches[^1].Count + part.Length > limit)
                {
                    batches.Add([]);
                }

                batches[^1].AddRange(part);
            }
        }

        return [.. batches.Where(batch => batch.Count > 0)];
    }

    /// <summary>
    /// The requests of an import with how many items each holds. All of them are encrypted before the first is sent, so
    /// that an item that cannot be encrypted leaves nothing half imported.
    /// </summary>
    /// <param name="key">The user key, or the organization's when <paramref name="organizationId"/> is given.</param>
    /// <param name="existing">
    /// The folders of the personal vault, or the collections of the organization that the user manages: items go into
    /// those of the same name.
    /// </param>
    public static IReadOnlyList<(byte[] Body, int Count)> Bodies(
        IReadOnlyList<ImportedItem> items,
        IReadOnlyList<string> folders,
        SymmetricKeyPair key,
        string? organizationId = null,
        IReadOnlyList<Grouping>? existing = null) =>
        [.. Batches(items, folders: folders).Select(batch => (
            organizationId is null
                ? RequestBody(batch, folders, key, existing)
                : OrganizationRequestBody(batch, folders, organizationId, key, existing),
            batch.Count))];

    /// <summary>
    /// The <c>POST /api/ciphers/import</c> body: every item and folder encrypted with the user key. A folder that the
    /// vault has already goes with its id: the server then uses that one, and makes a new one only without it.
    /// </summary>
    public static byte[] RequestBody(
        IReadOnlyList<ImportedItem> items,
        IReadOnlyList<string> folders,
        SymmetricKeyPair key,
        IReadOnlyList<Grouping>? existing = null)
    {
        return Request(items, folders, key, existing, organizationId: null);
    }

    /// <summary>
    /// The <c>POST /api/ciphers/import-organization</c> body: items and collections encrypted with the organization
    /// key. Folders of the file become collections, as in Bitwarden. One that is there already goes with its id. Servers
    /// refuse the whole import when the user does not manage it, so <paramref name="existing"/> leaves those out.
    /// </summary>
    public static byte[] OrganizationRequestBody(
        IReadOnlyList<ImportedItem> items,
        IReadOnlyList<string> collections,
        string organizationId,
        SymmetricKeyPair key,
        IReadOnlyList<Grouping>? existing = null)
    {
        return Request(items, collections, key, existing, organizationId);
    }

    private static byte[] Request(
        IReadOnlyList<ImportedItem> items,
        IReadOnlyList<string> folders,
        SymmetricKeyPair key,
        IReadOnlyList<Grouping>? existing,
        string? organizationId)
    {
        var first = FirstOf(folders);
        var used = items.Select(item => item.Folder).OfType<int>().Select(folder => first[folders[folder]]).Distinct().Order().ToList();
        var ids = Ids(existing);
        using var body = new SegmentedBuffer();
        using (var writer = WireJson.Writer(body))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("ciphers");
            foreach (var item in items)
            {
                // Encrypted, written and forgotten, one at a time.
                var json = item.Json;
                json["folderId"] = null;
                json["organizationId"] = organizationId;
                CipherFields.Encrypt(json, key)!.WriteTo(writer);
                if (writer.BytesPending > 64 * 1024) writer.Flush();
            }

            writer.WriteEndArray();
            writer.WriteStartArray(organizationId is null ? "folders" : "collections");
            foreach (var index in used)
            {
                writer.WriteStartObject();
                writer.WriteString("name", Encrypted(folders[index], key));
                if (organizationId is not null)
                {
                    writer.WriteString("organizationId", organizationId);
                    // Vaultwarden 1.30.5 requires both arrays even when no access grants are imported.
                    writer.WriteStartArray("groups");
                    writer.WriteEndArray();
                    writer.WriteStartArray("users");
                    writer.WriteEndArray();
                }

                if (ids.TryGetValue(folders[index], out var id))
                {
                    writer.WriteString("id", id);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            var places = used.Index().ToDictionary(entry => entry.Item, entry => entry.Index);
            writer.WriteStartArray(organizationId is null ? "folderRelationships" : "collectionRelationships");
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Folder is { } folder)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("key", i);
                    writer.WriteNumber("value", places[first[folders[folder]]]);
                    writer.WriteEndObject();
                }
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return body.ToArray();
    }

    private static string Encrypted(string text, SymmetricKeyPair key) =>
        EncString.Encrypt(Encoding.UTF8.GetBytes(text), key).ToString();

    /// <summary>The number of the first folder of each name.</summary>
    private static Dictionary<string, int> FirstOf(IReadOnlyList<string> folders)
    {
        Dictionary<string, int> first = [with(StringComparer.Ordinal)];
        for (var i = 0; i < folders.Count; i++)
        {
            first.TryAdd(folders[i], i);
        }

        return first;
    }

    /// <summary>The ids by name. Of several with one name, the first is used.</summary>
    private static Dictionary<string, string> Ids(IReadOnlyList<Grouping>? existing)
    {
        Dictionary<string, string> ids = [with(StringComparer.Ordinal)];
        foreach (var group in existing ?? [])
        {
            ids.TryAdd(group.Name, group.Id);
        }

        return ids;
    }

    /// <summary>The host of a website, with or without a scheme, without "www.". Null when there is none.</summary>
    public static string? Host(string website)
    {
        if (!Uri.TryCreate(WebAddress.WithScheme(website), UriKind.Absolute, out var address) || address.Host.Length == 0)
        {
            return null;
        }

        return address.Host.StartsWith("www.", StringComparison.Ordinal) ? address.Host[4..] : address.Host;
    }

    private static bool IsFlag(string text) => string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);

    private static int Whole(string text) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : 0;
}

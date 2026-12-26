using System.Collections.Frozen;
using System.Text;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// Decrypts or encrypts every text of a cipher object at once, for moving an item to another key. Import and export
/// use the same rules in a later phase.
/// </summary>
internal static class CipherFields
{
    /// <summary>In the clear both in the API and in exports.</summary>
    private static readonly FrozenSet<string> s_plain = FrozenSet.ToFrozenSet(
    [
        "id", "organizationId", "folderId", "collectionIds", "revisionDate", "creationDate", "deletedDate",
        "lastUsedDate", "passwordRevisionDate", "object", "uriChecksum",
    ], StringComparer.Ordinal);

    /// <summary>A text that this key does not open stays as it is.</summary>
    public static JsonNode? Decrypt(JsonNode? node, SymmetricKeyPair key, string? field = null)
    {
        switch (node)
        {
            case JsonObject value:
                var result = new JsonObject();
                foreach (var (name, child) in value)
                {
                    result[name] = Decrypt(child, key, name);
                }

                return result;
            case JsonArray array:
                return new JsonArray([.. array.Select(item => Decrypt(item, key, field))]);
            default:
                if (field is not null && !s_plain.Contains(field) && node.Text() is { } text)
                {
                    try
                    {
                        return JsonValue.Create(EncString.Parse(text).DecryptString(key));
                    }
                    catch (CryptoException)
                    {
                        // Not an encrypted text.
                    }
                }

                return node?.DeepClone();
        }
    }

    public static JsonNode? Encrypt(JsonNode? node, SymmetricKeyPair key, string? field = null)
    {
        switch (node)
        {
            case JsonObject value:
                var result = new JsonObject();
                foreach (var (name, child) in value)
                {
                    result[name] = Encrypt(child, key, name);
                }

                return result;
            case JsonArray array:
                return new JsonArray([.. array.Select(item => Encrypt(item, key, field))]);
            default:
                if (field is null || s_plain.Contains(field) || node.Text() is not { } text)
                {
                    return node?.DeepClone();
                }

                return text.Length == 0 ? null : JsonValue.Create(EncString.Encrypt(Encoding.UTF8.GetBytes(text), key).ToString());
        }
    }
}

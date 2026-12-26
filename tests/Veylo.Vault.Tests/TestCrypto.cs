using System.Text;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault.Tests;

/// <summary>Keys and short forms the writing tests share.</summary>
internal static class TestCrypto
{
    public static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 30, 15, 250, TimeSpan.Zero);

    public static SymmetricKeyPair Key() => SymmetricKeyPair.FromCombined([.. Enumerable.Range(0, 64).Select(index => (byte)index)]);

    public static SymmetricKeyPair OrganizationKey() =>
        SymmetricKeyPair.FromCombined([.. Enumerable.Range(0, 64).Select(index => (byte)(200 - index))]);

    public static string Enc(string text, SymmetricKeyPair key) => EncString.Encrypt(Encoding.UTF8.GetBytes(text), key).ToString();

    /// <summary>The text behind an encrypted JSON value, or null when the value does not open.</summary>
    public static string? Dec(JsonNode? node, SymmetricKeyPair key)
    {
        if (node is not JsonValue value || !value.TryGetValue<string>(out var text))
        {
            return null;
        }

        try
        {
            return EncString.Parse(text).DecryptString(key);
        }
        catch (CryptoException)
        {
            return null;
        }
    }

    public static JsonObject Json(byte[] utf8) => JsonNode.Parse(utf8)!.AsObject();

    public static JsonObject Json(string text) => JsonNode.Parse(text)!.AsObject();

    public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>The kind of a JSON value's text, or null.</summary>
    public static string? String(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}

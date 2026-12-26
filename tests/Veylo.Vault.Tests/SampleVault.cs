using System.Text.Json.Nodes;
using Veylo.Crypto;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

/// <summary>Made-up sync payloads, encrypted with the test key.</summary>
internal static class SampleVault
{
    public const string Email = "usagi@example.com";

    public const string Password = "correct horse battery staple";

    public static JsonObject Login(SymmetricKeyPair key, string id, string name, string password = "hunter2", string? folder = null) => new()
    {
        ["id"] = id,
        ["type"] = 1,
        ["name"] = Enc(name, key),
        ["folderId"] = folder,
        ["revisionDate"] = "2026-12-01T08:00:00.123456Z",
        ["login"] = new JsonObject
        {
            ["username"] = Enc(Email, key),
            ["password"] = Enc(password, key),
            ["uris"] = new JsonArray(new JsonObject { ["uri"] = Enc("https://example.com/login", key), ["match"] = null }),
        },
    };

    public static byte[] Payload(SymmetricKeyPair key, IEnumerable<JsonObject> ciphers, JsonArray? folders = null, JsonArray? sends = null) =>
        Utf8(new JsonObject
        {
            ["profile"] = new JsonObject { ["id"] = "u1", ["email"] = Email, ["key"] = "2.a|b|c" },
            ["ciphers"] = new JsonArray([.. ciphers]),
            ["folders"] = folders ?? [],
            ["sends"] = sends ?? [],
        }.ToJsonString());
}

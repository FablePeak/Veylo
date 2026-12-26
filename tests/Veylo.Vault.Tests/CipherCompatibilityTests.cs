using System.Text.Json.Nodes;
using Veylo.Crypto;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

/// <summary>
/// Upstream CipherCompatibilityTests. Left out: <c>unknownTypeCannotBecomeAPartialExport</c> and the export half of
/// <c>nullableCipherNameDoesNotBlockOtherItems</c>, which need the export of Phase 13.
/// </summary>
public class CipherCompatibilityTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(9)]
    [InlineData(99)]
    public void Unknown_types_cannot_be_patched_or_encrypted_again(int type)
    {
        using var key = TestCrypto.Key();
        var raw = Utf8($$$"""{"id":"future","type":{{{type}}},"name":"opaque","futurePayload":{"token":"opaque"}}""");

        var patch = Assert.Throws<CompatibilityException>(() =>
            CipherEditor.UpdatedCipher(raw, new CipherEdit { Favorite = true }, key, Now));
        var share = Assert.Throws<CompatibilityException>(() => CipherEditor.SharedCipher(raw, key, key, "org"));

        Assert.Equal(new CompatibilityError.UnsupportedType(type), patch.Error);
        Assert.Equal(new CompatibilityError.UnsupportedType(type), share.Error);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Known_types_keep_future_fields_when_patched(int type)
    {
        using var key = TestCrypto.Key();
        var raw = Utf8($$$"""
            {"id":"known","name":"encrypted","type":{{{type}}},"revisionDate":"2026-10-12T00:00:00Z",
             "future":{"nested":[null,false,0,"",{"token":"opaque"}],"unicode":"測試"},
             "login":{"future":{"enabled":false}},"favorite":false}
            """);

        var original = Json(raw);
        var patched = Json(CipherEditor.UpdatedCipher(raw, new CipherEdit { Favorite = true }, key, Now));

        Assert.True(JsonNode.DeepEquals(original["future"], patched["future"]));
        Assert.True(JsonNode.DeepEquals(original["login"], patched["login"]));
        Assert.Equal(type, (int)patched["type"]!);
        Assert.True((bool)patched["favorite"]!);
        Assert.Equal((string?)original["revisionDate"], (string?)patched["lastKnownRevisionDate"]);
    }

    /// <summary>
    /// Upstream issue 294: Bitwarden's cloud returns the fields again as a <c>data</c> blob and prefers it over
    /// <c>login</c> on save, so sending it back answered 200 while keeping the old password and passkey.
    /// </summary>
    [Fact]
    public void Edits_never_send_the_servers_data_blob_back()
    {
        using var key = TestCrypto.Key();
        var raw = Utf8("""
            {"id":"known","name":"encrypted","type":1,"revisionDate":"2026-10-12T00:00:00Z","favorite":false,
             "login":{"username":"u","password":"old"},
             "data":"{\"Username\":\"u\",\"Password\":\"old\"}"}
            """);
        var edit = new CipherEdit
        {
            Password = "new",
            Passkey = new PasskeyCredential { CredentialId = "id", KeyValue = "key", RpId = "example.com", CreationDate = Now },
        };

        var patched = Json(CipherEditor.UpdatedCipher(raw, edit, key, Now));

        Assert.False(patched.ContainsKey("data"));
        Assert.Equal("new", Dec(patched["login"]!["password"], key));
        Assert.Single(patched["login"]!["fido2Credentials"]!.AsArray());
    }

    [Fact]
    public void Opaque_keys_survive_raw_extraction()
    {
        const string Future = """
            {"Id":"future","Type":99,"Name":"opaque","FuturePayload":{"UPPER":"opaque","NestedKey":[false,null,""]}}
            """;

        var extracted = CipherEditor.RawCiphers(Utf8($$"""{"Ciphers":[{{Future}}]}"""))["future"];

        Assert.True(JsonNode.DeepEquals(Json(Future), Json(extracted)));
    }

    [Fact]
    public void Unknown_payload_shapes_do_not_break_the_vault()
    {
        var payload = Utf8("""
            {"profile":{"id":"user","email":"synthetic@example.com","key":""},
             "ciphers":[{"id":"future","type":99,"name":"opaque","notes":{"new":"shape"},
                         "login":"opaque","fields":false,"attachments":42,"passwordHistory":{}},
                        {"id":"known","type":1,"name":"opaque","login":{"username":"opaque"}}]}
            """);

        var decoded = SyncResponse.Decode(payload);

        Assert.Equal(2, decoded.Ciphers.Count);
        Assert.Equal(99, decoded.Ciphers[0].Type);
        Assert.Null(decoded.Ciphers[0].Login);
        Assert.Null(decoded.Ciphers[0].Fields);
        Assert.Equal("opaque", decoded.Ciphers[1].Login!.Username);
        var future = Json(CipherEditor.RawCiphers(payload)["future"]);
        Assert.Equal("opaque", (string?)future["login"]);
        Assert.Equal(42, (int)future["attachments"]!);
    }

    [Fact]
    public void A_missing_name_does_not_block_other_items()
    {
        using var key = TestCrypto.Key();
        var payload = Utf8("""
            {"profile":{"id":"u","email":"u@example.com","key":""},"ciphers":[
              {"id":"opaque","type":1,"name":null,"data":"{\"format_version\":1}","login":{"username":"unavailable"}},
              {"Id":"limited","Type":1,"PartialData":"restricted"},
              {"id":"other","type":1,"name":"encrypted","login":{"username":"usable"}}]}
            """);

        var sync = SyncResponse.Decode(payload);

        Assert.Equal(["opaque", "limited", "other"], sync.Ciphers.Select(cipher => cipher.Id));
        Assert.Equal("usable", sync.Ciphers[^1].Login!.Username);
        var raw = CipherEditor.RawCiphers(payload);
        foreach (var cipher in sync.Ciphers.Take(2))
        {
            Assert.False(cipher.HasFieldData);
            Assert.Null(cipher.Login);
            var patch = Assert.Throws<CompatibilityException>(() =>
                CipherEditor.UpdatedCipher(raw[cipher.Id], new CipherEdit { Favorite = true }, key, Now));
            var share = Assert.Throws<CompatibilityException>(() => CipherEditor.SharedCipher(raw[cipher.Id], key, key, "org"));
            Assert.Equal(new CompatibilityError.UnavailableFields(), patch.Error);
            Assert.Equal(new CompatibilityError.UnavailableFields(), share.Error);
        }

        var blob = Json(raw["opaque"]);
        Assert.Null(blob["name"]);
        Assert.Equal("""{"format_version":1}""", (string?)blob["data"]);
    }

    [Fact]
    public void A_name_of_the_wrong_type_is_still_an_error() => Assert.Throws<ApiException>(() => SyncResponse.Decode(
        Utf8("""{"profile":{"id":"u","email":"u@example.com","key":""},"ciphers":[{"id":"bad","type":1,"name":42}]}""")));
}

/// <summary>
/// Upstream CipherWriteBodyTests. Every cipher write names the account it belongs to: Vaultwarden 1.37 refuses a body
/// without <c>encryptedFor</c> with 422, on create, edit, share and import alike.
/// </summary>
public class CipherWriteBodyTests
{
    private const string Owner = "bbf61681-e775-4807-8ae7-48f860b6986a";

    [Fact]
    public void The_owner_is_the_access_tokens_subject()
    {
        var claims = System.Buffers.Text.Base64Url.EncodeToString(Utf8($$"""{"email":"usagi@chiikawarden.test","sub":"{{Owner}}"}"""));

        Assert.Equal(Owner, Tokens.Claim("sub", $"header.{claims}.signature"));
    }

    [Fact]
    public void A_new_item_names_its_owner_and_keeps_its_shape()
    {
        var body = Utf8("""{"type":2,"name":"2.x|y|z","folderId":null,"favorite":false,"secureNote":{"type":0}}""");

        var item = Json(VaultClient.CipherBody(body, Owner));

        Assert.Equal(Owner, (string?)item["encryptedFor"]);
        Assert.Equal(2, (int)item["type"]!);
        Assert.Equal(0, (int)item["secureNote"]!["type"]!);
        Assert.True(item.ContainsKey("folderId"));
        Assert.Null(item["folderId"]);
    }

    [Fact]
    public void An_edited_item_names_its_owner()
    {
        // The update body is the server's own JSON with the edit patched in, and the server never sends this back.
        var body = Utf8("""
            {"id":"c1","type":1,"name":"2.x|y|z","login":{"username":"2.a|b|c"},"revisionDate":"2026-10-12T00:00:00Z"}
            """);

        var item = Json(VaultClient.CipherBody(body, Owner));

        Assert.Equal(Owner, (string?)item["encryptedFor"]);
        Assert.Equal("c1", (string?)item["id"]);
        Assert.Equal("2.a|b|c", (string?)item["login"]!["username"]);
    }

    [Fact]
    public void Every_imported_item_names_its_owner()
    {
        var body = Utf8("""
            {"ciphers":[{"type":1,"name":"a"},{"type":2,"name":"b"}],"folders":[{"name":"c"}],"folderRelationships":[{"key":0,"value":0}]}
            """);

        var root = Json(VaultClient.ImportBody(body, Owner));

        var ciphers = root["ciphers"]!.AsArray();
        Assert.Equal(2, ciphers.Count);
        Assert.All(ciphers, cipher => Assert.Equal(Owner, (string?)cipher!["encryptedFor"]));
        Assert.Single(root["folders"]!.AsArray());
        Assert.Single(root["folderRelationships"]!.AsArray());
    }

    [Fact]
    public void Bodies_without_an_owner_are_left_alone()
    {
        var body = Utf8("""{"type":2,"name":"x"}""");

        Assert.Same(body, VaultClient.CipherBody(body, null));
        Assert.Same(body, VaultClient.ImportBody(body, null));
    }
}

using System.Text.Json.Nodes;
using Veylo.Crypto;
using static Veylo.Vault.Tests.TestCrypto;
using Vectors = Veylo.Vault.Tests.CipherBlobVectors;

namespace Veylo.Vault.Tests;

/// <summary>
/// Upstream CipherBlobTests. Left out: <c>importsAccountEncryptedJSONWithSealedBlobItems</c>, which needs the import
/// of Phase 13.
/// </summary>
public class CipherBlobTests
{
    private static CipherBlob Unsealed(string cek, string envelope)
    {
        using var key = ContentEncryptionKey.Parse(Convert.FromBase64String(cek));
        return CipherBlob.FromCbor(DataEnvelope.Unseal(envelope, key));
    }

    private static SymmetricKeyPair V2UserKey() => SymmetricKeyPair.FromCombined(Convert.FromBase64String(Vectors.V2UserKey));

    [Fact]
    public void Decodes_all_eight_official_blob_vectors()
    {
        var login = Unsealed(Vectors.LoginCek, Vectors.LoginEnvelope);
        Assert.Equal(CipherKind.Login, login.Kind);
        Assert.Equal("Test Login", login.Name);
        Assert.Equal("Login notes", login.Notes);
        var data = login.Login!;
        Assert.Equal("testuser@example.com", data.Username);
        Assert.Equal("p@ssw0rd123", data.Password);
        Assert.Equal(["https://example.com/login"], data.Uris);
        Assert.Equal("otpauth://totp/test?secret=JBSWY3DPEHPK3PXP", data.Totp);
        var passkey = Assert.Single(data.Passkeys);
        Assert.Equal("example.com", passkey.RpId);
        Assert.Equal(42, passkey.Counter);
        Assert.Equal((int)CustomFieldKind.Linked, Assert.Single(login.Fields).Type);
        Assert.Equal("old-password-1", login.PasswordHistory[0].Password);

        var note = Unsealed(Vectors.NoteCek, Vectors.NoteEnvelope);
        Assert.Equal((CipherKind.SecureNote, "Test Secure Note", "Some notes"), (note.Kind!.Value, note.Name, note.Notes));

        var card = Unsealed(Vectors.CardCek, Vectors.CardEnvelope);
        Assert.Equal(CipherKind.Card, card.Kind);
        Assert.Equal("4111111111111111", card.StringProperties["number"]);
        Assert.Equal("Visa", card.StringProperties["brand"]);

        var identity = Unsealed(Vectors.IdentityCek, Vectors.IdentityEnvelope);
        Assert.Equal(CipherKind.Identity, identity.Kind);
        Assert.Equal("john.doe@example.com", identity.StringProperties["email"]);

        var ssh = Unsealed(Vectors.SshCek, Vectors.SshEnvelope);
        Assert.Equal(CipherKind.SshKey, ssh.Kind);
        Assert.Equal("SHA256:abcdefghijklmnopqrstuvwxyz012345678901234567", ssh.StringProperties["keyFingerprint"]);

        var bank = Unsealed(Vectors.BankCek, Vectors.BankEnvelope);
        Assert.Equal(CipherKind.BankAccount, bank.Kind);
        Assert.Equal("US12345678901234567890", bank.StringProperties["iban"]);

        var passport = Unsealed(Vectors.PassportCek, Vectors.PassportEnvelope);
        Assert.Equal(CipherKind.Passport, passport.Kind);
        Assert.Equal("P12345678", passport.StringProperties["passportNumber"]);

        var license = Unsealed(Vectors.DlCek, Vectors.DlEnvelope);
        Assert.Equal(CipherKind.DriversLicense, license.Kind);
        Assert.Equal("DL-987654", license.StringProperties["licenseNumber"]);
    }

    [Fact]
    public void Unseals_edits_and_shares_a_keyed_blob_item_of_a_V2_account()
    {
        using var userKey = V2UserKey();
        var payload = new JsonObject
        {
            ["profile"] = new JsonObject
            {
                ["id"] = "bc010600-0000-4000-8000-000000000000", ["email"] = "v2-argon2id-blob@test.bitwarden.com", ["key"] = "",
            },
            ["ciphers"] = new JsonArray(new JsonObject
            {
                ["id"] = "bc020600-0000-4000-8000-000000000000",
                ["type"] = 1,
                ["name"] = null,
                ["data"] = Vectors.V2SealedData,
                ["key"] = Vectors.V2WrappedCipherKey,
                ["favorite"] = false,
                ["reprompt"] = 0,
                ["revisionDate"] = "2024-06-15T12:30:00Z",
                ["creationDate"] = "2024-01-08T00:00:00Z",
            }),
        };
        var syncData = Utf8(payload.ToJsonString());
        var sync = SyncResponse.Decode(syncData);
        var cipher = Assert.Single(sync.Ciphers);
        Assert.True(cipher.IsSealedBlob);
        Assert.True(cipher.HasFieldData);

        using var keyring = new Keyring(userKey, sync.Profile);
        var cipherKey = keyring.Key(cipher)!;
        var blob = CipherBlob.Unseal(cipher.Data!, cipherKey);
        Assert.Equal("Keyed Login", blob.Name);
        Assert.Equal("Encrypted under a per-item cipher key", blob.Notes);
        Assert.Equal("keyed@example.com", blob.Login!.Username);
        Assert.Equal("keyed-password", blob.Login.Password);

        // An edit seals the data again, keeps the name null and moves the old password to the history.
        var raw = CipherEditor.RawCiphers(syncData)[cipher.Id];
        var edit = new CipherEdit
        {
            Name = "Keyed Login (edited)",
            Password = "new-password",
            Favorite = true,
            Uris = ["https://example.com", "https://www.example.com"],
            UriMatches = new Dictionary<string, UriMatch> { ["https://example.com"] = UriMatch.Exact },
        };
        var updated = Json(CipherEditor.UpdatedCipher(raw, edit, cipherKey, Now));
        Assert.True(updated.ContainsKey("name"));
        Assert.Null(updated["name"]);
        Assert.True((bool)updated["favorite"]!);
        Assert.Equal("2024-06-15T12:30:00Z", (string?)updated["lastKnownRevisionDate"]);
        var reopened = CipherBlob.Unseal((string)updated["data"]!, cipherKey);
        Assert.Equal("Keyed Login (edited)", reopened.Name);
        Assert.Equal("Encrypted under a per-item cipher key", reopened.Notes);
        Assert.Equal("keyed@example.com", reopened.Login!.Username);
        Assert.Equal("new-password", reopened.Login.Password);
        Assert.Equal(["https://example.com", "https://www.example.com"], reopened.Login.Uris);
        Assert.Equal([3, null], reopened.Login.UriMatches);
        Assert.Equal("keyed-password", reopened.PasswordHistory[0].Password);

        // Sharing converts the blob to the organization's field encryption.
        using var organizationKey = TestCrypto.Key();
        var shared = CipherEditor.SharedCipher(raw, cipherKey, organizationKey, "org-1");
        Assert.Equal("org-1", (string?)shared["organizationId"]);
        Assert.Equal("Keyed Login", Dec(shared["name"], organizationKey));
        Assert.Equal("keyed-password", Dec(shared["login"]!["password"], organizationKey));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("not json", false)]
    [InlineData("""{"format_version":1}""", false)]
    [InlineData("""{"format_version":2,"wrapped_cek":"x","envelope":"y"}""", false)]
    [InlineData("""{"format_version":1,"wrapped_cek":"x","envelope":"y"}""", true)]
    public void Recognizes_only_complete_supported_blobs(string? data, bool expected) =>
        Assert.Equal(expected, SealedBlobFormat.IsSealedBlob(data));

    [Fact]
    public void A_legacy_data_object_still_decodes()
    {
        // Vaultwarden 1.30.5 sends `data` as a JSON object that mirrors the legacy fields.
        var sync = SyncResponse.Decode(Utf8("""
            {"profile":{"id":"u1","email":"u@example.com","key":""},
             "ciphers":[{"id":"c1","type":1,"name":"2.iv|ct|mac","data":{"Name":"2.iv|ct|mac"}}]}
            """));
        var cipher = Assert.Single(sync.Ciphers);
        Assert.Null(cipher.Data);
        Assert.False(cipher.IsSealedBlob);
        Assert.True(cipher.HasFieldData);
    }

    [Fact]
    public void A_new_item_is_a_sealed_blob_for_V2_and_fields_for_V1()
    {
        using var v2Key = V2UserKey();
        using var v1Key = TestCrypto.Key();
        var edit = new CipherEdit
        {
            Name = "New V2 Login", Notes = "hello", Username = "alice", Password = "pw1", Uri = "https://example.com",
            Favorite = true,
        };

        var v2 = Json(CipherEditor.NewCipher(CipherKind.Login, edit, v2Key, Now));
        Assert.False(v2.ContainsKey("name"));
        Assert.False(v2.ContainsKey("login"));
        Assert.True((bool)v2["favorite"]!);
        using var itemKey = SymmetricKeyPair.FromCombined(EncString.Parse((string)v2["key"]!).Decrypt(v2Key));
        var blob = CipherBlob.Unseal((string)v2["data"]!, itemKey);
        Assert.Equal("New V2 Login", blob.Name);
        Assert.Equal("alice", blob.Login!.Username);
        Assert.Equal("pw1", blob.Login.Password);
        Assert.Equal(["https://example.com"], blob.Login.Uris);

        var v1 = Json(CipherEditor.NewCipher(CipherKind.Login, edit, v1Key, Now));
        Assert.False(v1.ContainsKey("data"));
        Assert.Equal("New V2 Login", Dec(v1["name"], v1Key));
    }

    [Fact]
    public void An_item_send_blob_decodes()
    {
        var material = SendCrypto.NewKeyMaterial();
        using var sendKey = SendCrypto.Key(material);
        var blob = CipherBlob.Create(
            CipherKind.Login, new CipherEdit { Name = "Shared Login", Username = "bob", Password = "secret" }, Now);
        var send = new JsonObject
        {
            ["id"] = "send-1",
            ["accessId"] = "acc-1",
            ["type"] = 2,
            ["name"] = Enc("Shared Login", sendKey),
            ["data"] = new JsonObject { ["encryptionVersion"] = 1, ["data"] = blob.Seal(sendKey) },
        };

        var response = WireObject.Parse(Utf8(send.ToJsonString()), SendResponse.Read);
        Assert.Equal(2, response.Type);
        var unsealed = CipherBlob.Unseal(response.Data!.Data!, sendKey);
        Assert.Equal("Shared Login", unsealed.Name);
        Assert.Equal("bob", unsealed.Login!.Username);
        Assert.Equal("secret", unsealed.Login.Password);
    }

    [Fact]
    public void Editing_a_blob_keeps_what_it_does_not_know()
    {
        using var key = TestCrypto.Key();
        var login = Unsealed(Vectors.LoginCek, Vectors.LoginEnvelope);
        var content = CborValue.Map([.. login.Content, (CborValue.Text("futureContent"), CborValue.Int(7))]);
        var withUnknown = CipherBlob.FromCbor(CborValue.Map((CborValue.Text("version"), CborValue.Text("1")),
            (CborValue.Text("content"), content)));

        var edited = CipherBlob.Unseal(withUnknown.Applying(new CipherEdit { Name = "Renamed" }, Now).Seal(key), key);

        Assert.Equal("Renamed", edited.Name);
        Assert.Equal(CborValue.Int(7), edited.Content.Single(pair => pair.Key == CborValue.Text("futureContent")).Value);
        Assert.Equal(
            login.TypeData.Where(pair => pair.Key != CborValue.Text("name")),
            edited.TypeData.Where(pair => pair.Key != CborValue.Text("name")));
    }
}

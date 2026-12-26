using System.Security.Cryptography;
using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault.Tests;

/// <summary>Upstream DecodingTests.swift where it needs keys, and the lookups that read encrypted fields.</summary>
public class KeyringTests
{
    private static SymmetricKeyPair Legacy(int start) =>
        SymmetricKeyPair.FromCombined([.. Enumerable.Range(0, 64).Select(i => (byte)(start + i))]);

    private static SyncResponse Sync(string profileFields = "") => SyncResponse.Decode(Encoding.UTF8.GetBytes(
        $$"""{"profile":{"id":"u","email":"u@example.com","key":""{{profileFields}}},"ciphers":[]}"""));

    [Fact]
    public void Kdf_mapping()
    {
        var prelogin = WireObject.Parse(
            """{"Kdf":1,"KdfIterations":3,"KdfMemory":64,"KdfParallelism":4}"""u8.ToArray(), PreloginResponse.Read);

        Assert.Equal(new KdfConfig.Argon2Id(3, 64, 4), prelogin.Config());
    }

    [Fact]
    public void Compact_cipher_metadata_resolves_the_same_key()
    {
        using var userKey = Legacy(0);
        using var itemKey = Legacy(100);
        var wrapped = EncString.Encrypt(itemKey.Combined(), userKey).ToString();
        using var ring = new Keyring(userKey, Sync().Profile);

        Assert.Equal(userKey, ring.Key(organizationId: null, itemKey: null));
        Assert.Equal(itemKey, ring.Key(organizationId: null, itemKey: wrapped));
        Assert.Same(ring.Key(null, wrapped), ring.Key(null, wrapped));
        Assert.Null(ring.Key(organizationId: "missing", itemKey: null));
        Assert.Null(ring.Key(organizationId: null, itemKey: "2.broken"));
    }

    [Fact]
    public void Organization_keys_open_with_the_private_key()
    {
        using var userKey = Legacy(0);
        using var organizationKey = Legacy(50);
        using var itemKey = Legacy(100);
        using var rsa = RSA.Create(2048);
        var privateKey = EncString.EncryptBytes(rsa.ExportPkcs8PrivateKey(), userKey).ToString();
        var wrapped = "4." + Convert.ToBase64String(rsa.Encrypt(organizationKey.Combined(), RSAEncryptionPadding.OaepSHA1));
        var profile = Sync($$"""
            ,"privateKey":"{{privateKey}}","organizations":[{"id":"o","key":"{{wrapped}}"},{"id":"broken","key":"4.AAAA"},{"id":"keyless"}]
            """).Profile;

        var ring = new Keyring(userKey, profile);

        Assert.Equal(["broken", "keyless"], ring.FailedOrganizations.Order(StringComparer.Ordinal));
        Assert.Equal(organizationKey, ring.Key("o", null));
        var wrappedItemKey = EncString.Encrypt(itemKey.Combined(), organizationKey).ToString();
        var opened = ring.Key("o", wrappedItemKey)!;
        Assert.Equal(itemKey, opened);
        ring.Dispose();
        Assert.Throws<ObjectDisposedException>(() => opened.EncryptionKey.Length);
        Assert.NotEqual(0, userKey.EncryptionKey.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData(""","privateKey":"2.broken" """)]
    public void Without_a_private_key_every_organization_fails(string privateKey)
    {
        using var userKey = Legacy(0);

        using var ring = new Keyring(userKey, Sync(privateKey + ""","organizations":[{"id":"o","key":"4.AAAA"}]""").Profile);

        Assert.Equal(["o"], ring.FailedOrganizations);
    }

    [Theory]
    [InlineData("")]
    [InlineData(""","accountKeys":null""")]
    [InlineData(""","accountKeys":{}""")]
    [InlineData(""","accountKeys":{"publicKeyEncryptionKeyPair":{"wrappedPrivateKey":"2.fake","publicKey":null}}""")]
    [InlineData(""","accountKeys":{"publicKeyEncryptionKeyPair":{"wrappedPrivateKey":"2.fake"}}""")]
    [InlineData(""","accountKeys":{"signatureKeyPair":null,"publicKeyEncryptionKeyPair":{"wrappedPrivateKey":"2.fake","publicKey":"YWJj","signedPublicKey":null},"securityState":null}""")]
    public void The_account_proof_depends_on_the_user_key(string fields)
    {
        var profile = SyncResponse.Decode(Encoding.UTF8.GetBytes(
            $$"""{"profile":{"id":"a","email":"test@example.com","key":"2.fake"{{fields}}},"ciphers":[]}""")).Profile;
        using var legacy = SymmetricKeyPair.FromCombined(Enumerable.Repeat((byte)5, 64).ToArray());
        profile.Validate(legacy);
        var tokenFields = fields.Replace("accountKeys", "AccountKeys", StringComparison.Ordinal);
        WireObject.Parse(
            Encoding.UTF8.GetBytes($$"""{"access_token":"test","expires_in":10{{tokenFields}}}"""), TokenResponse.Read);

        // SDK account fixture from bitwarden-core/src/key_management/crypto.rs.
        using var key = SymmetricKeyPair.FromCombined(Convert.FromBase64String(
            "pQEEAlCxZkKFDpp70P5mWPmOjf3xAzoAARF5BIQDBAUGIFggCFcd6XLISUfLaITyU9yimrYHacdS5XhBayO2663jdSUB"));
        var error = Assert.Throws<ApiException>(() => profile.Validate(key));
        Assert.IsType<ApiError.AccountVerificationFailed>(error.Error);
    }

    [Fact]
    public void An_attachment_has_its_own_key_or_the_items()
    {
        using var itemKey = Legacy(0);
        using var fileKey = Legacy(70);
        var own = new SyncResponse.Attachment("a", null, null, EncString.Encrypt(fileKey.Combined(), itemKey).ToString(), null, null);
        var old = own with { Key = null };

        using var opened = own.FileKey(itemKey);

        Assert.Equal(fileKey, opened);
        Assert.Same(itemKey, old.FileKey(itemKey));
    }

    [Fact]
    public void A_stored_passkey_is_decrypted()
    {
        using var key = Legacy(0);
        string Sealed(string text) => EncString.Encrypt(Encoding.UTF8.GetBytes(text), key).ToString();
        var stored = new SyncResponse.Fido2Credential(
            Sealed("id"), Sealed("public-key"), Sealed("ECDSA"), Sealed("P-256"), Sealed("value"), Sealed("example.com"),
            Sealed("Example"), Sealed("handle"), Sealed("user"), Sealed("User"), Sealed("5"), Sealed("false"),
            "2024-01-15T12:00:00.123Z");

        var passkey = stored.Decrypted(key)!;

        Assert.Equal("id", passkey.CredentialId);
        Assert.Equal("value", passkey.KeyValue);
        Assert.Equal("example.com", passkey.RpId);
        Assert.Equal("Example", passkey.RpName);
        Assert.Equal(5, passkey.Counter);
        Assert.False(passkey.Discoverable);
        Assert.Equal(new DateTimeOffset(2024, 1, 15, 12, 0, 0, 123, TimeSpan.Zero), passkey.CreationDate);
        Assert.Null((stored with { KeyAlgorithm = Sealed("RSA") }).Decrypted(key));
        Assert.Null((stored with { KeyValue = "2.broken" }).Decrypted(key));
        var sparse = (stored with { KeyAlgorithm = null, KeyCurve = null, Counter = null, Discoverable = null, CreationDate = null })
            .Decrypted(key)!;
        Assert.Equal(0, sparse.Counter);
        Assert.True(sparse.Discoverable);
        Assert.Equal(DateTimeOffset.MinValue, sparse.CreationDate);
    }
}

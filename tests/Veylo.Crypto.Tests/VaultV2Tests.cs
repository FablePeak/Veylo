using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Veylo.Crypto.Tests;

/// <summary>
/// Upstream VaultV2Tests.swift. The fixtures in VaultV2.json are Bitwarden's public V2 interoperability data
/// (sdk-internal, GPL-3.0).
/// </summary>
public class VaultV2Tests
{
    private static readonly (string UserKey, AccountKeys Account) s_fixture = Load();

    [Fact]
    public void Official_account_keys()
    {
        using var key = UserKey();

        Assert.True(key.IsV2);
        Assert.Equal(s_fixture.UserKey, Convert.ToBase64String(key.Combined()));
        s_fixture.Account.Validate(key, privateKey: null);
        s_fixture.Account.Validate(key, s_fixture.Account.WrappedPrivateKey);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_changed_signature_is_refused(bool securityState)
    {
        using var key = UserKey();
        var account = s_fixture.Account;
        var changed = securityState
            ? account with
            {
                SecurityState = account.SecurityState! with
                {
                    SecurityState = FlipLastByte(account.SecurityState.SecurityState),
                },
            }
            : account with
            {
                Encryption = account.Encryption! with
                {
                    SignedPublicKey = FlipLastByte(account.Encryption.SignedPublicKey!),
                },
            };

        TestData.AssertFails<CryptoError.MacMismatch>(() => changed.Validate(key, null));
    }

    [Fact]
    public void Another_private_key_in_the_profile_is_refused()
    {
        using var key = UserKey();

        TestData.AssertFails<CryptoError.MalformedEncString>(() => s_fixture.Account.Validate(key, "wrong"));
    }

    public static TheoryData<string> Texts => ["", "🔑測試", new string('x', 32), new string('a', 65536)];

    [Theory]
    [MemberData(nameof(Texts))]
    public void A_text_round_trips(string text)
    {
        using var key = UserKey();
        using var legacy = SymmetricKeyPair.FromCombined(Enumerable.Repeat((byte)9, 64).ToArray());

        var sealedValue = EncString.Encrypt(Encoding.UTF8.GetBytes(text), key);

        Assert.StartsWith("7.", sealedValue.ToString(), StringComparison.Ordinal);
        var parsed = EncString.Parse(sealedValue.ToString());
        Assert.Equal(text, parsed.DecryptString(key));
        TestData.AssertFails<CryptoError.MalformedEncString>(() => parsed.Decrypt(legacy));
        var changed = sealedValue.Ciphertext.ToArray();
        changed[^1] ^= 1;
        TestData.AssertFails<CryptoError.MacMismatch>(
            () => EncString.Parse("7." + Convert.ToBase64String(changed)).Decrypt(key));
    }

    [Fact]
    public void Keys_and_files_round_trip()
    {
        var raw = Convert.FromBase64String(s_fixture.UserKey);
        using var key = UserKey();
        using var legacy = SymmetricKeyPair.FromCombined(Enumerable.Repeat((byte)9, 64).ToArray());

        var wrapped = EncString.Wrap(legacy.Combined(), key);
        Assert.Equal(legacy.Combined(), wrapped.Decrypt(key));
        var protectedKey = EncString.Encrypt(raw, legacy);
        using (var unwrapped = SymmetricKeyPair.FromCombined(protectedKey.Decrypt(legacy)))
        {
            Assert.True(unwrapped.Equals(key));
            Assert.False(unwrapped.Equals(legacy));
        }

        var binary = EncArrayBuffer.Encrypt(raw, key);
        Assert.Equal(7, binary[0]);
        Assert.Equal(raw, EncArrayBuffer.Decrypt(binary, key));
        TestData.AssertFails<CryptoError.MalformedEncString>(() => EncArrayBuffer.Decrypt(binary, legacy));
        TestData.AssertFails<CryptoError.MalformedEncString>(
            () => EncArrayBuffer.Decrypt(EncArrayBuffer.Encrypt(raw, legacy), key));

        TestData.AssertFails<CryptoError.InvalidKeyLength>(() => SymmetricKeyPair.FromCombined(raw.AsSpan(..^1)));
        var otherId = raw.ToArray();
        otherId[5] ^= 1;
        using (var other = SymmetricKeyPair.FromCombined(otherId))
        {
            Assert.False(other.Equals(key));
            TestData.AssertFails<CryptoError.MalformedEncString>(() => wrapped.Decrypt(other));
        }
    }

    [Fact]
    public void A_v2_key_does_not_read_type_2()
    {
        using var key = UserKey();
        using var legacy = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        var value = EncString.Encrypt("text"u8, legacy);

        TestData.AssertFails<CryptoError.MalformedEncString>(() => value.Decrypt(key));
    }

    /// <summary>
    /// A V2 key has no MAC key. Anyone can compute a MAC under an empty key, so type 2 has to be refused before
    /// the MAC is looked at.
    /// </summary>
    [Fact]
    public void A_v2_key_refuses_type_2_that_is_authenticated_with_an_empty_key()
    {
        using var key = UserKey();
        var iv = TestData.Ascending(0, 16);
        var ciphertext = TestData.Ascending(16, 16);
        var mac = HMACSHA256.HashData([], [.. iv, .. ciphertext]);
        var value = new EncString(iv, ciphertext, mac);

        TestData.AssertFails<CryptoError.MalformedEncString>(() => value.Decrypt(key));
        TestData.AssertFails<CryptoError.MalformedEncString>(
            () => EncArrayBuffer.Decrypt([2, .. iv, .. mac, .. ciphertext], key));
    }

    [Fact]
    public void A_v1_key_does_not_open_type_7()
    {
        using var key = UserKey();
        using var legacy = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        var value = EncString.Encrypt("text"u8, key);
        var file = EncArrayBuffer.Encrypt("file"u8, key);

        TestData.AssertFails<CryptoError.MalformedEncString>(() => value.Decrypt(legacy));
        TestData.AssertFails<CryptoError.MalformedEncString>(() => EncArrayBuffer.Decrypt(file, legacy));
    }

    [Fact]
    public void A_disposed_v2_key_is_cleared_and_never_printed()
    {
        var key = UserKey();
        var held = key.EncryptionKey;
        Assert.Equal(typeof(SymmetricKeyPair).FullName, key.ToString());

        key.Dispose();

        Assert.False(held.ContainsAnyExcept((byte)0));
        Assert.Throws<ObjectDisposedException>(() => key.Combined());
    }

    [Fact]
    public void Every_truncation_is_refused()
    {
        using var key = UserKey();
        var message = EncString.Wrap(TestData.Ascending(0, 64), key).Ciphertext.ToArray();

        for (var length = 0; length < message.Length; length++)
        {
            var truncated = "7." + Convert.ToBase64String(message, 0, length);
            Assert.Throws<CryptoException>(() => EncString.Parse(truncated).Decrypt(key));
        }
    }

    [Fact]
    public void Bytes_after_the_message_are_refused()
    {
        using var key = UserKey();
        byte[] longer = [.. EncString.Encrypt("text"u8, key).Ciphertext, 0];

        TestData.AssertFails<CryptoError.MalformedEncString>(
            () => EncString.Parse("7." + Convert.ToBase64String(longer)).Decrypt(key));
    }

    [Theory]
    [InlineData((int)VaultV2.Format.Text)]
    [InlineData((int)VaultV2.Format.Binary)]
    [InlineData((int)VaultV2.Format.LegacyKey)]
    [InlineData((int)VaultV2.Format.CoseKey)]
    [InlineData((int)VaultV2.Format.PrivateKey)]
    [InlineData((int)VaultV2.Format.Cbor)]
    public void Each_content_format_is_read_back(int format)
    {
        var keyId = RandomNumberGenerator.GetBytes(16);
        var secret = RandomNumberGenerator.GetBytes(32);

        var message = VaultV2.Seal("content"u8, keyId, secret, (VaultV2.Format)format);
        var (plain, read) = VaultV2.Open(message, keyId, secret);

        Assert.Equal("content"u8.ToArray(), plain);
        Assert.Equal((VaultV2.Format)format, read);
    }

    [Theory]
    [InlineData(68)]
    [InlineData(70)]
    [InlineData(32)]
    public void A_key_of_another_length_is_refused(int length)
    {
        TestData.AssertFails<CryptoError.InvalidKeyLength>(
            () => SymmetricKeyPair.FromCombined(new byte[length]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    [InlineData(68)]
    public void A_key_with_another_layout_is_refused(int position)
    {
        var raw = Convert.FromBase64String(s_fixture.UserKey);
        raw[position] ^= 1;

        TestData.AssertFails<CryptoError.InvalidKeyLength>(() => SymmetricKeyPair.FromCombined(raw));
    }

    private static SymmetricKeyPair UserKey() =>
        SymmetricKeyPair.FromCombined(Convert.FromBase64String(s_fixture.UserKey));

    private static string FlipLastByte(string base64)
    {
        var bytes = Convert.FromBase64String(base64);
        bytes[^1] ^= 1;
        return Convert.ToBase64String(bytes);
    }

    private static (string, AccountKeys) Load()
    {
        using var stream = typeof(VaultV2Tests).Assembly.GetManifestResourceStream("VaultV2.json")!;
        using var document = JsonDocument.Parse(stream);
        var keys = document.RootElement.GetProperty("accountKeys");
        var signature = keys.GetProperty("signatureKeyPair");
        var encryption = keys.GetProperty("publicKeyEncryptionKeyPair");
        var state = keys.GetProperty("securityState");
        return (
            document.RootElement.GetProperty("userKey").GetString()!,
            new AccountKeys(
                new AccountKeys.SignatureKeyPair(
                    signature.GetProperty("wrappedSigningKey").GetString()!,
                    signature.GetProperty("verifyingKey").GetString()!),
                new AccountKeys.EncryptionKeyPair(
                    encryption.GetProperty("wrappedPrivateKey").GetString()!,
                    encryption.GetProperty("publicKey").GetString(),
                    encryption.GetProperty("signedPublicKey").GetString()),
                new AccountKeys.SecurityStateProof(
                    state.GetProperty("securityState").GetString()!,
                    state.GetProperty("securityVersion").GetInt32())));
    }
}

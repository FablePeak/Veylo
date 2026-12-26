using System.Security.Cryptography;
using System.Text;

namespace Veylo.Crypto.Tests;

/// <summary>Upstream PublicKeyTests.swift.</summary>
public class PublicKeyTests
{
    [Fact]
    public void Wraps_for_the_holder_of_the_private_key()
    {
        using var mine = RsaPrivateKey.Generate();
        var spki = mine.PublicKeySpki();
        Assert.Equal([0x30, 0x82, 0x01, 0x22], spki[..4]); // 2048-bit SubjectPublicKeyInfo

        using var theirs = new RsaPublicKey(spki);
        var secret = TestData.Ascending(0, 64);
        var wrapped = theirs.Encrypt(secret);

        Assert.StartsWith("4.", wrapped, StringComparison.Ordinal);
        Assert.Equal(secret, mine.Decrypt(wrapped));
    }

    [Fact]
    public void Fingerprint_is_five_words_and_stable()
    {
        byte[] spki = [.. Enumerable.Range(0, 294).Select(i => (byte)(i % 251))];

        var first = Fingerprint.Phrase(spki, "user-1");

        Assert.Equal(5, first.Count);
        Assert.All(first, word => Assert.NotEmpty(word));
        Assert.Equal(first, Fingerprint.Phrase(spki, "user-1"));
        Assert.NotEqual(first, Fingerprint.Phrase(spki, "user-2"));
        // Computed independently with Node's crypto module.
        Assert.Equal(["unclasp", "cornflake", "mourner", "unrobed", "gallery"], first);
    }

    /// <summary>Base-7,776 digits of a known number: 7,776² + 3 × 7,776 + 5 → words 5, 3, 1, 0, 0.</summary>
    [Fact]
    public void Words_are_base_7776_digits_least_significant_first()
    {
        const long n = 7_776L * 7_776 + 3 * 7_776 + 5;
        byte[] bytes = [unchecked((byte)(n >> 24)), unchecked((byte)(n >> 16)), unchecked((byte)(n >> 8)), unchecked((byte)n)];
        var list = PassphraseGenerator.WordList;

        Assert.Equal([list[5], list[3], list[1], list[0], list[0]], Fingerprint.Words(bytes));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Each_type_picks_its_oaep_hash(int type)
    {
        using var rsa = RSA.Create(2048);
        using var key = new RsaPrivateKey(rsa.ExportPkcs8PrivateKey());
        var padding = type is 4 or 6 ? RSAEncryptionPadding.OaepSHA1 : RSAEncryptionPadding.OaepSHA256;
        var wrapped = $"{type}.{Convert.ToBase64String(rsa.Encrypt("organization key"u8.ToArray(), padding))}";

        Assert.Equal("organization key"u8.ToArray(), key.Decrypt(wrapped));
        // A MAC after "|" is ignored, as upstream does.
        Assert.Equal("organization key"u8.ToArray(), key.Decrypt(wrapped + "|AAAA"));
    }

    [Fact]
    public void Wrong_input_is_refused()
    {
        using var key = RsaPrivateKey.Generate();

        TestData.AssertFails<CryptoError.UnsupportedEncType>(() => key.Decrypt("2.AAAA"));
        TestData.AssertFails<CryptoError.MalformedEncString>(() => key.Decrypt("4"));
        TestData.AssertFails<CryptoError.MalformedEncString>(() => key.Decrypt("4.not base64"));
        TestData.AssertFails<CryptoError.MacMismatch>(() => key.Decrypt("4.AAAA"));
        TestData.AssertFails<CryptoError.MalformedEncString>(() => new RsaPrivateKey([1, 2, 3]));
        TestData.AssertFails<CryptoError.MalformedEncString>(() => new RsaPublicKey([1, 2, 3]));
    }
}

public class SendCryptoTests
{
    // Reference values computed independently with Node's crypto module.
    [Fact]
    public void Key_and_password_hash()
    {
        var material = TestData.Ascending(0, 16);

        using var key = SendCrypto.Key(material);

        Assert.Equal(
            "063a955a1c01b4e1aacb7cd359c919b2cb61041c0c05c94c0eb76fb9a9e144b3fbeca074de1437a1a2330ad2833138abf3be2561a3a30ae1f33e15e1a2f7ca04",
            Convert.ToHexStringLower(key.Combined()));
        Assert.Equal("1UQiWD7fXluOuOQxGQIQL7KvTQJs2m8Z3ChYm8sbzgA=", SendCrypto.PasswordHash("hunter2 é", material));
    }

    [Fact]
    public void Key_material_is_16_random_bytes()
    {
        var first = SendCrypto.NewKeyMaterial();

        Assert.Equal(16, first.Length);
        Assert.NotEqual(first, SendCrypto.NewKeyMaterial());
    }
}

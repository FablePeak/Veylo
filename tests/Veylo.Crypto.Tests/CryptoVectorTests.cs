using System.Security.Cryptography;
using System.Text;

namespace Veylo.Crypto.Tests;

/// <summary>
/// Upstream CryptoVectorTests.swift. Its vectors were generated independently with Python's hashlib and
/// cryptography.
/// </summary>
public class CryptoVectorTests
{
    private const string Password = "correct horse battery staple";
    private const string Email = "Usagi@Example.com ";

    private const string ProtectedUserKey =
        "2.ZGVmZ2hpamtsbW5vcHFycw==|jZ6MneNz7c3XjtcxcOu6sfZ44ehOnOQMv+MKsW4grVKhTI9Zki3l3V4g2C4nMERCrVdQnnV0IR8H1F7unUPmqKvC1mEPP8xlcOmnuqTurQ0=|2w5uJV1rPnBTSMQdZFLZIskgpte24FNQqJbBbG0+7io=";

    private const string ProtectedName =
        "2.AAECAwQFBgcICQoLDA0ODw==|jKfvVupjU0mVa5/2hY3AJg==|GLOSjVfpNbfRdI1N1eJ92VmXUEj9BFR7r79rZ8d6dJA=";

    [Fact]
    public void Master_key_and_login_hash()
    {
        var masterKey = Kdf.MasterKey(Password, Email, new KdfConfig.Pbkdf2(600_000));

        Assert.Equal("3898203f6009bc75069cef1c27d71969bf108de2bec508cdb1ac07560101cfdc", Convert.ToHexStringLower(masterKey));
        Assert.Equal("tM3u7z89mYXDV19ySBwfDaI4vqo34N/6uwOJpzt8STU=", Kdf.MasterPasswordHash(masterKey, Password));
    }

    [Fact]
    public void Argon2id_master_key()
    {
        var masterKey = Kdf.MasterKey(Password, "usagi@example.com", new KdfConfig.Argon2Id(3, 64, 4));

        Assert.Equal("e9ff586b6f91d9a01a3f44615bff852c3858e680b1c817fea514081e4e779787", Convert.ToHexStringLower(masterKey));
    }

    [Fact]
    public void Stretch_and_unwrap_the_user_key()
    {
        var masterKey = Convert.FromHexString("3898203f6009bc75069cef1c27d71969bf108de2bec508cdb1ac07560101cfdc");
        using var stretched = SymmetricKeyPair.Stretched(masterKey);

        Assert.Equal("adea54e90448cc15d2e8b88c6f002349f9040405675044d16c5fb3b9b18e531e", Convert.ToHexStringLower(stretched.EncryptionKey));
        Assert.Equal("271a61ce4037d9716749948001776d6948a9b95b9bb2f213e973c72e9bced896", Convert.ToHexStringLower(stretched.MacKey));

        using var userKey = SymmetricKeyPair.FromCombined(EncString.Parse(ProtectedUserKey).Decrypt(stretched));
        Assert.Equal(TestData.Ascending(0, 32), userKey.EncryptionKey.ToArray());

        Assert.Equal("GitHub", EncString.Parse(ProtectedName).DecryptString(userKey));
    }

    [Fact]
    public void A_changed_mac_is_rejected()
    {
        using var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        var good = EncString.Encrypt("hi"u8, key);
        var mac = good.Mac.ToArray();
        mac[0] ^= 1;
        var bad = new EncString(good.Iv.ToArray(), good.Ciphertext.ToArray(), mac);

        TestData.AssertFails<CryptoError.MacMismatch>(() => bad.Decrypt(key));
    }

    [Fact]
    public void Round_trip_and_serialization()
    {
        using var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64).Reverse().ToArray());
        var encrypted = EncString.Encrypt(Encoding.UTF8.GetBytes("ちいかわ"), key);

        Assert.Equal("ちいかわ", EncString.Parse(encrypted.ToString()).DecryptString(key));
    }

    [Theory]
    [MemberData(nameof(Downgrades))]
    public void A_kdf_downgrade_is_rejected(string name)
    {
        KdfConfig config = name switch
        {
            "pbkdf2 5000" => new KdfConfig.Pbkdf2(5_000),
            "argon2id t1" => new KdfConfig.Argon2Id(1, 64, 4),
            _ => new KdfConfig.Argon2Id(3, 4, 4),
        };

        TestData.AssertFails<CryptoError.KdfOutOfBounds>(() => config.Validate());
    }

    public static TheoryData<string> Downgrades => new("pbkdf2 5000", "argon2id t1", "argon2id m4");

    [Fact]
    public void Legacy_encryption_types_are_rejected()
    {
        var error = TestData.AssertFails<CryptoError.UnsupportedEncType>(() => EncString.Parse("0.AAAA|BBBB"));

        Assert.Equal(0, error.Type);
    }

    // Plan, Phase 1 "Done when": one flipped bit in the iv, the ciphertext or the mac is refused.
    [Theory]
    [InlineData("iv")]
    [InlineData("ciphertext")]
    [InlineData("mac")]
    public void Any_flipped_bit_is_refused(string part)
    {
        using var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        var good = EncString.Encrypt("a secret longer than one block of sixteen bytes"u8, key);
        var length = part switch { "iv" => good.Iv.Length, "mac" => good.Mac.Length, _ => good.Ciphertext.Length };

        for (var bit = 0; bit < length * 8; bit++)
        {
            byte[] iv = good.Iv.ToArray(), ciphertext = good.Ciphertext.ToArray(), mac = good.Mac.ToArray();
            var target = part switch { "iv" => iv, "mac" => mac, _ => ciphertext };
            target[bit / 8] ^= (byte)(1 << (bit % 8));
            var bad = EncString.Parse(new EncString(iv, ciphertext, mac).ToString());

            TestData.AssertFails<CryptoError.MacMismatch>(() => bad.Decrypt(key));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("2")]
    [InlineData("x.AAAA")]
    [InlineData("2.AAAA|BBBB")]
    [InlineData("2.AAECAwQFBgcICQoLDA0ODw==|jKfvVupjU0mVa5/2hY3AJg==|GLOSjVfpNbfRdI1N1eJ92VmXUEj9BFR7r79rZ8d6dJA=|x")]
    [InlineData("2.AAECAwQFBgcICQoLDA0ODw==| jKfvVupjU0mVa5/2hY3AJg==|GLOSjVfpNbfRdI1N1eJ92VmXUEj9BFR7r79rZ8d6dJA=")]
    [InlineData("2.AAECAw==|jKfvVupjU0mVa5/2hY3AJg==|GLOSjVfpNbfRdI1N1eJ92VmXUEj9BFR7r79rZ8d6dJA=")]
    [InlineData("7.AAAA")]
    [InlineData("7.not base64")]
    [InlineData("2.AAECAwQFBgcICQoLDA0ODw==|jKfvVupjU0mVa5/2hY3AJg==|GLOSjVfpNbfRdI1N1eJ92VmXUEj9BFR7r79rZ8d6dJA=|")]
    public void Malformed_strings_are_rejected(string text)
    {
        TestData.AssertFails<CryptoError.MalformedEncString>(() => EncString.Parse(text));
    }

    [Fact]
    public void Other_encryption_types_are_rejected()
    {
        foreach (var type in new[] { 1, 3, 4, 5, 6, 8, -1 })
        {
            TestData.AssertFails<CryptoError.UnsupportedEncType>(() => EncString.Parse($"{type}.AAAA"));
        }
    }

    [Fact]
    public void The_wrong_key_does_not_decrypt()
    {
        using var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        using var other = SymmetricKeyPair.FromCombined(TestData.Ascending(1, 64));
        var encrypted = EncString.Encrypt("hi"u8, key);

        TestData.AssertFails<CryptoError.MacMismatch>(() => encrypted.Decrypt(other));
    }

    [Fact]
    public void A_disposed_key_is_cleared_and_unusable()
    {
        var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        var encrypted = EncString.Encrypt("hi"u8, key);
        key.Dispose();

        Assert.Throws<ObjectDisposedException>(() => encrypted.Decrypt(key));
        Assert.Throws<ObjectDisposedException>(() => key.Combined());
    }

    // Plan, Phase 1 "Done when": no exception contains plaintext.
    [Fact]
    public void Exceptions_carry_no_secret()
    {
        const string secret = "s3cr3t-plaintext-marker";
        using var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        var good = EncString.Encrypt(Encoding.UTF8.GetBytes(secret), key);
        var mac = good.Mac.ToArray();
        mac[0] ^= 1;
        var notText = EncString.Encrypt([0xff, 0xfe, .. Encoding.UTF8.GetBytes(secret)], key);
        using var rsa = RsaPrivateKey.Generate();

        Exception[] failures =
        [
            Assert.ThrowsAny<Exception>(() => new EncString(good.Iv.ToArray(), good.Ciphertext.ToArray(), mac).Decrypt(key)),
            Assert.ThrowsAny<Exception>(() => notText.DecryptString(key)),
            Assert.ThrowsAny<Exception>(() => EncString.Parse(secret)),
            Assert.ThrowsAny<Exception>(() => Kdf.MasterKey(secret, "a@b.example", new KdfConfig.Pbkdf2(1))),
            Assert.ThrowsAny<Exception>(() => rsa.Decrypt("4." + Convert.ToBase64String(Encoding.UTF8.GetBytes(secret)))),
            Assert.ThrowsAny<Exception>(() => SymmetricKeyPair.FromCombined(Encoding.UTF8.GetBytes(secret))),
        ];

        foreach (var failure in failures)
        {
            Assert.DoesNotContain(secret, failure.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(secret)), failure.ToString(), StringComparison.Ordinal);
        }
    }
}

public class KdfRulesTests
{
    [Theory]
    [InlineData(599_999, false)]
    [InlineData(600_000, true)]
    [InlineData(2_000_000, true)]
    [InlineData(2_000_001, false)]
    public void Pbkdf2_limits_at_sign_in(int iterations, bool allowed)
    {
        AssertAllowed(new KdfConfig.Pbkdf2(iterations), forFile: false, allowed);
    }

    [Theory]
    [InlineData(4_999, false)]
    [InlineData(5_000, true)]
    [InlineData(2_000_000, true)]
    [InlineData(2_000_001, false)]
    public void Pbkdf2_limits_for_export_files(int iterations, bool allowed)
    {
        AssertAllowed(new KdfConfig.Pbkdf2(iterations), forFile: true, allowed);
    }

    [Theory]
    [InlineData(2, 16, 1, true)]
    [InlineData(10, 1024, 16, true)]
    [InlineData(1, 16, 1, false)]
    [InlineData(11, 16, 1, false)]
    [InlineData(2, 15, 1, false)]
    [InlineData(2, 1025, 1, false)]
    [InlineData(2, 16, 0, false)]
    [InlineData(2, 16, 17, false)]
    public void Argon2id_limits(int iterations, int memory, int parallelism, bool allowed)
    {
        AssertAllowed(new KdfConfig.Argon2Id(iterations, memory, parallelism), forFile: false, allowed);
        AssertAllowed(new KdfConfig.Argon2Id(iterations, memory, parallelism), forFile: true, allowed);
    }

    private static void AssertAllowed(KdfConfig config, bool forFile, bool allowed)
    {
        if (allowed)
        {
            config.Validate(forFile);
        }
        else
        {
            TestData.AssertFails<CryptoError.KdfOutOfBounds>(() => config.Validate(forFile));
        }
    }

    [Fact]
    public void A_server_salt_is_used_exactly_as_sent()
    {
        var config = new KdfConfig.Pbkdf2(600_000);
        var expected = Rfc2898DeriveBytes.Pbkdf2("pw"u8, " Salt@X "u8, 600_000, HashAlgorithmName.SHA256, 32);

        Assert.Equal(expected, Kdf.MasterKey("pw", "someone@example.com", config, " Salt@X "));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_salt_is_refused(string email)
    {
        TestData.AssertFails<CryptoError.KdfOutOfBounds>(
            () => Kdf.MasterKey("pw", email, new KdfConfig.Pbkdf2(600_000)));
        TestData.AssertFails<CryptoError.KdfOutOfBounds>(
            () => Kdf.MasterKey("pw", "a@b.example", new KdfConfig.Pbkdf2(600_000), ""));
    }

    [Fact]
    public void A_salt_over_1024_utf8_bytes_is_refused()
    {
        var config = new KdfConfig.Pbkdf2(600_000);
        Assert.Equal(32, Kdf.MasterKey("pw", "a@b.example", config, new string('é', 512)).Length);

        TestData.AssertFails<CryptoError.KdfOutOfBounds>(
            () => Kdf.MasterKey("pw", "a@b.example", config, new string('é', 512) + "a"));
    }

    [Fact]
    public void Emails_are_trimmed_and_lower_cased()
    {
        Assert.Equal("usagi@example.com", Kdf.NormalizedEmail("\r\n Usagi@Example.COM\t "));
        // Swift lower-cases U+0130 to two characters.
        Assert.Equal("i\u0307@x", Kdf.NormalizedEmail("\u0130@x"));
    }

    // Rule in the plan: a password is used as the exact UTF-8 bytes typed, never normalized.
    [Fact]
    public void The_password_is_not_normalized()
    {
        var config = new KdfConfig.Pbkdf2(600_000);
        var composed = Kdf.MasterKey("mật khẩu".Normalize(NormalizationForm.FormC), "a@b.example", config);
        var decomposed = Kdf.MasterKey("mật khẩu".Normalize(NormalizationForm.FormD), "a@b.example", config);

        Assert.NotEqual(composed, decomposed);
    }
}

/// <summary>RFC 6238 Appendix B vectors (SHA-1, 8 digits). Upstream TOTPTests.</summary>
public class TotpTests
{
    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(2000000000L, "69279037")]
    public void Rfc_vectors(long time, string expected)
    {
        var totp = Totp.Parse("otpauth://totp/x?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&digits=8");

        Assert.NotNull(totp);
        Assert.Equal(expected, totp.Code(DateTimeOffset.FromUnixTimeSeconds(time)));
    }

    [Fact]
    public void A_raw_secret_gets_the_defaults()
    {
        var totp = Totp.Parse("jbsw y3dp ehpk 3pxp");

        Assert.NotNull(totp);
        Assert.Equal(6, totp.Digits);
        Assert.Equal(30, totp.Period);
        Assert.Null(Totp.Parse("not base32 !"));
    }

    [Fact]
    public void Otpauth_parameters_are_read()
    {
        var totp = Totp.Parse(" OTPAUTH://totp/My%20Site:a@b?Secret=jbswy3dpehpk3pxp&ALGORITHM=sha256&period=60&digits=7#x ");

        Assert.NotNull(totp);
        Assert.Equal(TotpAlgorithm.Sha256, totp.Algorithm);
        Assert.Equal(60, totp.Period);
        Assert.Equal(7, totp.Digits);
        Assert.Equal("Hello!"u8.ToArray().Concat(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }), totp.Secret.ToArray());
        Assert.Equal(1, totp.SecondsRemaining(DateTimeOffset.FromUnixTimeSeconds(119)));
        Assert.Equal(60, totp.SecondsRemaining(DateTimeOffset.FromUnixTimeSeconds(120)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("otpauth://totp/x")]
    [InlineData("otpauth://totp/x?secret=")]
    [InlineData("otpauth://totp/x?secret=JBSWY3DP&digits=11")]
    [InlineData("otpauth://totp/x?secret=JBSWY3DP&period=0")]
    [InlineData("otpauth://totp/x?secret=1")]
    public void Unusable_fields_are_refused(string field)
    {
        Assert.Null(Totp.Parse(field));
    }
}

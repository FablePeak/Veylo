using System.Text;

namespace Veylo.Crypto.Tests;

/// <summary>The short way to decrypt a text gives the results and the errors of the long one, <see cref="EncString"/>.</summary>
public sealed class TextDecryptorTests
{
    const string Iv = "AAECAwQFBgcICQoLDA0ODw==";
    const string Block = "jKfvVupjU0mVa5/2hY3AJg==";
    const string Mac = "GLOSjVfpNbfRdI1N1eJ92VmXUEj9BFR7r79rZ8d6dJA=";

    static SymmetricKeyPair Key(int start = 0) => SymmetricKeyPair.FromCombined(TestData.Ascending(start, 64));

    /// <summary>What came out: the text, or the kind of error.</summary>
    static string Outcome(Func<string> decrypt)
    {
        try
        {
            return "text: " + decrypt();
        }
        catch (CryptoException failure)
        {
            return "error: " + failure.Error.GetType().Name;
        }
    }

    static string AssertSame(string encrypted, SymmetricKeyPair key)
    {
        using var decryptor = new TextDecryptor(key);
        var expected = Outcome(() => EncString.Parse(encrypted).DecryptString(key));
        Assert.Equal(expected, Outcome(() => decryptor.Decrypt(encrypted)));
        // The shared AES object is as good the second time, also after an error.
        Assert.Equal(expected, Outcome(() => decryptor.Decrypt(encrypted)));
        return expected;
    }

    [Fact]
    public void Texts_of_every_length_come_out_the_same()
    {
        using var key = Key();
        using var decryptor = new TextDecryptor(key);
        var lengths = new HashSet<bool>();

        // Past the longest text that is decrypted on the stack.
        for (var length = 0; length <= 420; length++)
        {
            var text = new string('x', length);
            var encrypted = EncString.Encrypt(Encoding.UTF8.GetBytes(text), key).ToString();
            lengths.Add(encrypted.Length > TextDecryptor.ShortText);
            Assert.Equal(text, decryptor.Decrypt(encrypted));
        }

        Assert.Equal(2, lengths.Count);
        Assert.Equal("text: ちいかわ 🔑", AssertSame(EncString.Encrypt("ちいかわ 🔑"u8, key).ToString(), key));
    }

    [Theory]
    [InlineData("")]
    [InlineData("2")]
    [InlineData("2.")]
    [InlineData("2.||")]
    [InlineData("x.AAAA")]
    [InlineData("1.AAAA")]
    [InlineData("7.AAAA")]
    [InlineData("2.AAAA|BBBB")]
    [InlineData($"2.{Iv}|{Block}|{Mac}")]
    [InlineData($"+2.{Iv}|{Block}|{Mac}")]
    [InlineData($"2.{Iv}||{Mac}")]
    [InlineData($"2.{Iv}|{Block}|")]
    [InlineData($"2.|{Block}|{Mac}")]
    [InlineData($"2.{Iv}|{Block}|{Mac}|")]
    [InlineData($"2.{Iv}|{Block}|{Mac}|x")]
    [InlineData($"2.{Iv}| {Block}|{Mac}")]
    [InlineData($"2.{Iv}\n|{Block}|{Mac}")]
    [InlineData($"2.AAECAw==|{Block}|{Mac}")]
    [InlineData($"2.{Block}{Block}|{Block}|{Mac}")]
    [InlineData($"2.{Mac}|{Block}|{Mac}")]
    [InlineData($"2.{Iv}|{Block}|{Mac}{Mac}")]
    [InlineData($"2.{Iv}|{Block}|{Block}")]
    [InlineData($"2.{Iv}|not base64!|{Mac}")]
    public void Malformed_texts_fail_the_same(string encrypted)
    {
        using var key = Key();

        AssertSame(encrypted, key);
    }

    [Fact]
    public void Any_flipped_bit_is_refused()
    {
        using var key = Key();
        using var decryptor = new TextDecryptor(key);
        var good = EncString.Encrypt("a secret longer than one block of sixteen bytes"u8, key);
        byte[] all = [.. good.Iv, .. good.Ciphertext, .. good.Mac];

        for (var bit = 0; bit < all.Length * 8; bit++)
        {
            all[bit / 8] ^= (byte)(1 << (bit % 8));
            var bad = new EncString(all[..16], all[16..^32], all[^32..]).ToString();
            TestData.AssertFails<CryptoError.MacMismatch>(() => decryptor.Decrypt(bad));
            all[bit / 8] ^= (byte)(1 << (bit % 8));
        }
    }

    [Fact]
    public void Wrong_keys_bad_padding_and_bytes_that_are_no_text_fail_the_same()
    {
        using var key = Key();
        using var other = Key(1);
        var iv = TestData.Ascending(0, 16);
        // Signed with the right key, but not whole blocks of ciphertext.
        byte[] broken = [1, 2, 3];

        Assert.Equal("error: MacMismatch", AssertSame(EncString.Encrypt("hi"u8, key).ToString(), other));
        Assert.Equal("error: CipherFailure", AssertSame(new EncString(iv, broken, EncString.Hmac(key, iv, broken)).ToString(), key));
        Assert.Equal("error: MalformedEncString", AssertSame(EncString.Encrypt([0xff, 0xfe, 0x41], key).ToString(), key));
    }

    [Fact]
    public void A_disposed_key_is_unusable()
    {
        var key = Key();
        using var decryptor = new TextDecryptor(key);
        var encrypted = EncString.Encrypt("hi"u8, key).ToString();
        Assert.Equal("hi", decryptor.Decrypt(encrypted));
        key.Dispose();

        Assert.Throws<ObjectDisposedException>(() => decryptor.Decrypt(encrypted));
    }
}

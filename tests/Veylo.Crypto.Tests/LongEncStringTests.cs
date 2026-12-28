using System.Security.Cryptography;
using System.Text;

namespace Veylo.Crypto.Tests;

/// <summary>A file encrypted in pieces is the same encrypted string as one encrypted at once.</summary>
public class LongEncStringTests
{
    private static SymmetricKeyPair Key(int start = 0) =>
        SymmetricKeyPair.FromCombined([.. Enumerable.Range(start, 64).Select(index => (byte)index)]);

    private static byte[] Encrypted(byte[] plain, SymmetricKeyPair key, int step = int.MaxValue)
    {
        using var text = new MemoryStream();
        var ends = 0;
        LongEncString.Encrypt(
            key,
            stream =>
            {
                for (var at = 0; at < plain.Length; at += Math.Min(step, plain.Length - at))
                {
                    stream.Write(plain, at, Math.Min(step, plain.Length - at));
                }
            },
            (part, isLast) =>
            {
                Assert.Equal(0, ends);
                text.Write(part);
                if (isLast) ends++;
            });
        Assert.Equal(1, ends);
        return text.ToArray();
    }

    // Around one piece of 48 KB, and around the AES blocks at its end.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(49_135)]
    [InlineData(49_136)]
    [InlineData(49_151)]
    [InlineData(49_152)]
    [InlineData(49_153)]
    [InlineData(150_001)]
    public void Both_ways_read_what_the_other_wrote(int length)
    {
        using var key = Key();
        var plain = RandomNumberGenerator.GetBytes(length);

        var text = Encrypted(plain, key, step: 7_001);

        Assert.Equal(plain, EncString.Parse(Encoding.ASCII.GetString(text)).Decrypt(key));
        Assert.Equal(plain, LongEncString.Decrypt(text, key).ToArray());
        Assert.Equal(plain, LongEncString.Decrypt(Encoding.ASCII.GetBytes(EncString.Encrypt(plain, key).ToString()), key).ToArray());
    }

    [Fact]
    public void A_changed_character_anywhere_is_refused()
    {
        using var key = Key();
        var text = Encrypted(new byte[100_000], key);
        foreach (var at in (int[])[2, 30, 40_000, 66_000, text.Length - 60, text.Length - 5])
        {
            var changed = (byte[])text.Clone();
            changed[at] = changed[at] == (byte)'A' ? (byte)'B' : (byte)'A';
            Assert.Throws<CryptoException>(() => LongEncString.Decrypt(changed, key));
        }

        using var other = Key(start: 100);
        Assert.IsType<CryptoError.MacMismatch>(Assert.Throws<CryptoException>(() => LongEncString.Decrypt(text, other)).Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2.")]
    [InlineData("2.a|b")]
    [InlineData("2.AAAAAAAAAAAAAAAAAAAAAA==||AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("2.AAAAAAAAAAAAAAAAAAAAAA==|AAAA AAA|AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("2.AAAAAAAAAAAAAAAAAAAAAA==|AAAA|AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=|AAAA")]
    public void Text_that_is_not_an_encrypted_string_is_refused(string text)
    {
        using var key = Key();
        Assert.Throws<CryptoException>(() => LongEncString.Decrypt(Encoding.ASCII.GetBytes(text), key));
    }
}

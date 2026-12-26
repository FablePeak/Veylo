using System.Text;

namespace Veylo.Crypto.Tests;

/// <summary>The published vectors of the two ciphers that .NET on Windows 10 does not provide.</summary>
public class CipherPrimitiveTests
{
    /// <summary>C2SP XAES-256-GCM v1.0.1, the two test vectors.</summary>
    [Theory]
    [InlineData(0x01, "", "ce546ef63c9cc60765923609b33a9a1974e96e52daf2fcf7075e2271")]
    [InlineData(0x03, "c2sp.org/XAES-256-GCM", "986ec1832593df5443a179437fd083bf3fdb41abd740a21f71eb769d")]
    public void Xaes_256_gcm(int keyByte, string aad, string expected)
    {
        var key = Enumerable.Repeat((byte)keyByte, 32).ToArray();
        var nonce = "ABCDEFGHIJKLMNOPQRSTUVWX"u8.ToArray();

        var sealedData = VaultV2.SealXaes(key, nonce, "XAES-256-GCM"u8, Encoding.UTF8.GetBytes(aad));

        Assert.Equal(expected, Convert.ToHexStringLower(sealedData));
        Assert.Equal("XAES-256-GCM"u8.ToArray(), VaultV2.OpenXaes(key, nonce, sealedData, Encoding.UTF8.GetBytes(aad)));
    }

    /// <summary>draft-irtf-cfrg-xchacha-03, section 2.2.1.</summary>
    [Fact]
    public void Hchacha20()
    {
        var key = TestData.Ascending(0, 32);
        var nonce = Convert.FromHexString("000000090000004a0000000031415927");

        Assert.Equal(
            "82413b4227b27bfed30e42508a877d73a0f9e4d58a74a853c12ec41326d3ecdc",
            Convert.ToHexStringLower(ChaCha20.HChaCha20(key, nonce)));
    }

    /// <summary>draft-irtf-cfrg-xchacha-03, appendix A.3.1.</summary>
    [Fact]
    public void Xchacha20_poly1305()
    {
        var key = TestData.Ascending(0x80, 32);
        var nonce = TestData.Ascending(0x40, 24);
        var aad = Convert.FromHexString("50515253c0c1c2c3c4c5c6c7");
        var sealedData = Convert.FromHexString(
            "bd6d179d3e83d43b9576579493c0e939572a1700252bfaccbed2902c21396cbb731c7f1b0b4aa6440bf3a82f4eda7e39" +
            "ae64c6708c54c216cb96b72e1213b4522f8c9ba40db5d945b11b69b982c1bb9e3f3fac2bc369488f76b2383565d3fff9" +
            "21f9664c97637da9768812f615c68b13b52e" +
            "c0875924c1c7987947deafd8780acf49");

        var plain = ChaCha20.DecryptXChaCha20Poly1305(key, nonce, sealedData, aad);

        Assert.Equal(
            "Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.",
            Encoding.ASCII.GetString(plain));
        sealedData[0] ^= 1;
        TestData.AssertFails<CryptoError.MacMismatch>(
            () => ChaCha20.DecryptXChaCha20Poly1305(key, nonce, sealedData, aad));
    }
}

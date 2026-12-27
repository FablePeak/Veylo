using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Veylo.Crypto;

/// <summary>
/// A Bitwarden encrypted string: <c>&lt;type&gt;.&lt;b64 iv&gt;|&lt;b64 ciphertext&gt;|&lt;b64 mac&gt;</c>.
/// Type 2 (AES-256-CBC and HMAC-SHA256) and the V2 type 7 (COSE Encrypt0) are supported. Legacy types without a
/// MAC are rejected on purpose.
/// </summary>
public sealed class EncString
{
    public const int AesCbc256HmacSha256 = 2;
    public const int CoseEncrypt0 = 7;

    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly byte[] _iv;
    private readonly byte[] _ciphertext;
    private readonly byte[] _mac;

    internal EncString(byte[] iv, byte[] ciphertext, byte[] mac)
    {
        Type = AesCbc256HmacSha256;
        _iv = iv;
        _ciphertext = ciphertext;
        _mac = mac;
    }

    private EncString(byte[] cose)
    {
        Type = CoseEncrypt0;
        _iv = [];
        _ciphertext = cose;
        _mac = [];
    }

    public int Type { get; }

    public ReadOnlySpan<byte> Iv => _iv;

    /// <summary>The ciphertext; for type 7 the whole COSE message.</summary>
    public ReadOnlySpan<byte> Ciphertext => _ciphertext;

    public ReadOnlySpan<byte> Mac => _mac;

    public static EncString Parse(string text)
    {
        var dot = text.IndexOf('.');
        if (dot < 0 || !int.TryParse(text.AsSpan(0, dot), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var type))
        {
            throw Malformed();
        }

        if (type == CoseEncrypt0)
        {
            var cose = Base64Text.Decode(text.AsSpan(Math.Min(2, text.Length)));
            return cose is [0x83, ..] ? new EncString(cose) : throw Malformed();
        }

        if (type != AesCbc256HmacSha256)
        {
            throw new CryptoException(new CryptoError.UnsupportedEncType(type));
        }

        var body = text.AsSpan(dot + 1);
        Span<Range> parts = stackalloc Range[4];
        if (body.Split(parts, '|') != 3
            || Base64Text.Decode(body[parts[0]]) is not { Length: 16 } iv
            || Base64Text.Decode(body[parts[1]]) is not { } ciphertext
            || Base64Text.Decode(body[parts[2]]) is not { Length: 32 } mac)
        {
            throw Malformed();
        }

        return new EncString(iv, ciphertext, mac);
    }

    /// <summary>The form the server stores.</summary>
    public override string ToString() => Type == CoseEncrypt0
        ? "7." + Convert.ToBase64String(_ciphertext)
        : $"{Type.ToString(CultureInfo.InvariantCulture)}.{Convert.ToBase64String(_iv)}|{Convert.ToBase64String(_ciphertext)}|{Convert.ToBase64String(_mac)}";

    public byte[] Decrypt(SymmetricKeyPair key)
    {
        if (Type == CoseEncrypt0)
        {
            return key.OpenCose(_ciphertext).Plaintext;
        }

        if (key.IsV2)
        {
            throw Malformed();
        }

        VerifyMac(key, _iv, _ciphertext, _mac);
        return Cbc(key, _iv, _ciphertext, encrypt: false);
    }

    public string DecryptString(SymmetricKeyPair key)
    {
        var plain = Decrypt(key);
        try
        {
            return s_strictUtf8.GetString(plain);
        }
        catch (DecoderFallbackException)
        {
            // The exception would quote the bytes, so it is not kept.
            throw Malformed();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>Encrypts a text.</summary>
    public static EncString Encrypt(ReadOnlySpan<byte> plaintext, SymmetricKeyPair key)
    {
        if (key.IsV2)
        {
            return new EncString(key.SealCose(plaintext, VaultV2.Format.Text));
        }

        var iv = RandomNumberGenerator.GetBytes(16);
        var ciphertext = Cbc(key, iv, plaintext, encrypt: true);
        return new EncString(iv, ciphertext, Hmac(key, iv, ciphertext));
    }

    /// <summary>Encrypts bytes that are not a text.</summary>
    public static EncString EncryptBytes(ReadOnlySpan<byte> data, SymmetricKeyPair key) =>
        key.IsV2 ? new EncString(key.SealCose(data, VaultV2.Format.Binary)) : Encrypt(data, key);

    /// <summary>Wraps a 64-byte key.</summary>
    public static EncString Wrap(ReadOnlySpan<byte> data, SymmetricKeyPair key) =>
        key.IsV2 ? new EncString(key.SealCose(data, VaultV2.Format.LegacyKey)) : Encrypt(data, key);

    /// <summary>Wraps a COSE key.</summary>
    public static EncString WrapCoseKey(ReadOnlySpan<byte> data, SymmetricKeyPair key) =>
        key.IsV2 ? new EncString(key.SealCose(data, VaultV2.Format.CoseKey)) : Encrypt(data, key);

    /// <summary>Compares the MAC in constant time, before the ciphertext is touched.</summary>
    internal static void VerifyMac(SymmetricKeyPair key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> ciphertext, ReadOnlySpan<byte> mac)
    {
        if (!CryptographicOperations.FixedTimeEquals(Hmac(key, iv, ciphertext), mac))
        {
            throw new CryptoException(new CryptoError.MacMismatch());
        }
    }

    internal static byte[] Cbc(SymmetricKeyPair key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> input, bool encrypt)
    {
        try
        {
            using var aes = Aes.Create();
            aes.SetKey(key.EncryptionKey);
            return encrypt
                ? aes.EncryptCbc(input, iv, PaddingMode.PKCS7)
                : aes.DecryptCbc(input, iv, PaddingMode.PKCS7);
        }
        catch (CryptographicException)
        {
            throw new CryptoException(new CryptoError.CipherFailure());
        }
    }

    internal static byte[] Hmac(SymmetricKeyPair key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> ciphertext)
    {
        // The common case is a short login field. Avoid allocating a stateful hash per field.
        if (iv.Length == 16 && ciphertext.Length <= 256)
        {
            Span<byte> message = stackalloc byte[16 + ciphertext.Length];
            iv.CopyTo(message);
            ciphertext.CopyTo(message[16..]);
            return HMACSHA256.HashData(key.MacKey, message);
        }
        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key.MacKey);
        hmac.AppendData(iv);
        hmac.AppendData(ciphertext);
        return hmac.GetHashAndReset();
    }

    private static CryptoException Malformed() => new(new CryptoError.MalformedEncString());
}

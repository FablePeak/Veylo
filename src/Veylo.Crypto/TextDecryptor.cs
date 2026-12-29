using System.Security.Cryptography;

namespace Veylo.Crypto;

/// <summary>
/// Decrypts the texts of one item. Setting up AES takes far longer than decrypting a short text, so all of them share
/// one, and short ones need no arrays between. The result and the errors are those of <see cref="EncString"/>.
/// Not for several threads at once. Dispose it with the item: it holds the key.
/// </summary>
public sealed class TextDecryptor(SymmetricKeyPair key) : IDisposable
{
    // In characters of the encrypted form. That is a text of about 300 bytes.
    internal const int ShortText = 512;

    private const int IvSize = 16;

    private Aes? _aes;

    /// <exception cref="CryptoException">The text is malformed, or was encrypted with another key.</exception>
    public string Decrypt(string text)
    {
        if (key.IsV2 || text.Length > ShortText || !text.StartsWith("2.", StringComparison.Ordinal))
        {
            return EncString.Parse(text).DecryptString(key);
        }

        var body = text.AsSpan(2);
        Span<Range> parts = stackalloc Range[4];
        // The MAC covers the IV and then the ciphertext, so they are decoded side by side.
        Span<byte> message = stackalloc byte[ShortText];
        Span<byte> mac = stackalloc byte[HMACSHA256.HashSizeInBytes];
        if (body.Split(parts, '|') != 3
            || !Base64Text.TryDecode(body[parts[0]], message[..IvSize], out var ivLength) || ivLength != IvSize
            || !Base64Text.TryDecode(body[parts[1]], message[IvSize..], out var length)
            || !Base64Text.TryDecode(body[parts[2]], mac, out var macLength) || macLength != mac.Length)
        {
            throw EncString.Malformed();
        }

        // Compared in constant time, before the ciphertext is touched.
        message = message[..(IvSize + length)];
        Span<byte> expected = stackalloc byte[HMACSHA256.HashSizeInBytes];
        HMACSHA256.HashData(key.MacKey, message, expected);
        if (!CryptographicOperations.FixedTimeEquals(expected, mac)) throw new CryptoException(new CryptoError.MacMismatch());

        Span<byte> plain = stackalloc byte[ShortText];
        try
        {
            var written = Cipher().DecryptCbc(message[IvSize..], message[..IvSize], plain, PaddingMode.PKCS7);
            return EncString.StrictUtf8.GetString(plain[..written]);
        }
        catch (CryptographicException)
        {
            throw new CryptoException(new CryptoError.CipherFailure());
        }
        catch (System.Text.DecoderFallbackException)
        {
            // The exception would quote the bytes, so it is not kept.
            throw EncString.Malformed();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public void Dispose()
    {
        _aes?.Dispose();
        _aes = null;
    }

    private Aes Cipher()
    {
        if (_aes is { } ready) return ready;
        var aes = Aes.Create();
        aes.SetKey(key.EncryptionKey);
        return _aes = aes;
    }
}

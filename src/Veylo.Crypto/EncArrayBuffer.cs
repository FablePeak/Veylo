using System.Security.Cryptography;

namespace Veylo.Crypto;

/// <summary>
/// Binary form of an encrypted value, used for the contents of attachment and Send files:
/// <c>[type: 1 byte][iv: 16][mac: 32][ciphertext]</c>, or <c>[7]</c> and a COSE message for a V2 key.
/// </summary>
public static class EncArrayBuffer
{
    private const int Header = 49;
    private const int Block = 16;

    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, SymmetricKeyPair key)
    {
        if (key.IsV2)
        {
            return VaultV2.Seal(plaintext, key.KeyId, key.EncryptionKey, VaultV2.Format.Binary, file: true);
        }

        try
        {
            using var aes = Aes.Create();
            aes.SetKey(key.EncryptionKey);
            var output = new byte[checked(Header + aes.GetCiphertextLengthCbc(plaintext.Length))];
            output[0] = EncString.AesCbc256HmacSha256;
            var iv = output.AsSpan(1, Block);
            var ciphertext = output.AsSpan(Header);
            RandomNumberGenerator.Fill(iv);
            aes.EncryptCbc(plaintext, iv, ciphertext, PaddingMode.PKCS7);
            EncString.Hmac(key, iv, ciphertext).CopyTo(output, 1 + Block);
            return output;
        }
        catch (CryptographicException)
        {
            throw new CryptoException(new CryptoError.CipherFailure());
        }
    }

    public static byte[] Decrypt(ReadOnlySpan<byte> buffer, SymmetricKeyPair key)
    {
        if (buffer is [EncString.CoseEncrypt0, ..])
        {
            return key.OpenCose(buffer[1..]).Plaintext;
        }

        if (key.IsV2 || buffer.Length <= Header || buffer[0] != EncString.AesCbc256HmacSha256)
        {
            throw new CryptoException(new CryptoError.MalformedEncString());
        }

        var iv = buffer[1..17];
        var mac = buffer[17..Header];
        var ciphertext = buffer[Header..];
        EncString.VerifyMac(key, iv, ciphertext, mac);
        // Only after authentication, let the platform validate and remove padding on the final
        // block. Its returned length lets us allocate the exact result once, even for a large file.
        if (ciphertext.Length % Block != 0) throw new CryptoException(new CryptoError.CipherFailure());
        Span<byte> tail = stackalloc byte[Block];
        try
        {
            using var aes = Aes.Create();
            aes.SetKey(key.EncryptionKey);
            var prefix = ciphertext[..^Block];
            var lastIv = prefix.IsEmpty ? iv : prefix[^Block..];
            var count = aes.DecryptCbc(ciphertext[^Block..], lastIv, tail, PaddingMode.PKCS7);
            var output = new byte[prefix.Length + count];
            if (!prefix.IsEmpty) aes.DecryptCbc(prefix, iv, output, PaddingMode.None);
            tail[..count].CopyTo(output.AsSpan(prefix.Length));
            return output;
        }
        catch (CryptographicException)
        {
            throw new CryptoException(new CryptoError.CipherFailure());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(tail);
        }
    }
}

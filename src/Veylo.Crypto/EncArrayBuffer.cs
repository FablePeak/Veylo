namespace Veylo.Crypto;

/// <summary>
/// Binary form of an encrypted value, used for the contents of attachment and Send files:
/// <c>[type: 1 byte][iv: 16][mac: 32][ciphertext]</c>, or <c>[7]</c> and a COSE message for a V2 key.
/// </summary>
public static class EncArrayBuffer
{
    private const int Header = 49;

    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, SymmetricKeyPair key)
    {
        if (key.IsV2)
        {
            return [EncString.CoseEncrypt0, .. key.SealCose(plaintext, VaultV2.Format.Binary)];
        }

        var encrypted = EncString.Encrypt(plaintext, key);
        return [EncString.AesCbc256HmacSha256, .. encrypted.Iv, .. encrypted.Mac, .. encrypted.Ciphertext];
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
        return EncString.Cbc(key, iv, ciphertext, encrypt: false);
    }
}

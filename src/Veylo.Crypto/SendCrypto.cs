using System.Security.Cryptography;
using System.Text;

namespace Veylo.Crypto;

/// <summary>
/// Bitwarden Send keys. Each Send has 16 random bytes of key material: it is stored encrypted with the user
/// key, travels in the share link's fragment (never to the server), and derives the key that encrypts the
/// Send's name, text and file.
/// </summary>
public static class SendCrypto
{
    public static byte[] NewKeyMaterial() => RandomNumberGenerator.GetBytes(16);

    /// <summary>HKDF-SHA256(ikm: key material, salt: "bitwarden-send", info: "send") → 64-byte enc and mac key.</summary>
    public static SymmetricKeyPair Key(byte[] keyMaterial)
    {
        var derived = HKDF.DeriveKey(HashAlgorithmName.SHA256, keyMaterial, 64, "bitwarden-send"u8.ToArray(), "send"u8.ToArray());
        try
        {
            return SymmetricKeyPair.FromCombined(derived);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(derived);
        }
    }

    /// <summary>
    /// What the server stores and checks for a password-protected Send:
    /// base64(PBKDF2-SHA256(password, salt: key material, 100,000 rounds, 32 bytes)).
    /// </summary>
    public static string PasswordHash(string password, ReadOnlySpan<byte> keyMaterial)
    {
        var passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            return Convert.ToBase64String(
                Rfc2898DeriveBytes.Pbkdf2(passwordBytes, keyMaterial, 100_000, HashAlgorithmName.SHA256, 32));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }
}

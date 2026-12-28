using System.Security.Cryptography;
using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// Seals what this computer keeps of an account with a key made from the account's user key. Unlike the seal of
/// Windows, it does not open for other programs of the same Windows user while the vault is locked.
/// </summary>
internal static class LocalSeal
{
    private const int NonceSize = 12;

    private const int TagSize = 16;

    /// <param name="purpose">What is sealed and for which account: one thing cannot be put in place of another.</param>
    public static byte[] Seal(ReadOnlySpan<byte> data, SymmetricKeyPair userKey, string purpose)
    {
        var result = new byte[NonceSize + TagSize + data.Length];
        var nonce = result.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        var key = Key(userKey);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, data, result.AsSpan(NonceSize + TagSize), result.AsSpan(NonceSize, TagSize), Encoding.UTF8.GetBytes(purpose));
            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>Null when it was sealed with another key or for another purpose, or was changed.</summary>
    public static byte[]? Open(ReadOnlySpan<byte> data, SymmetricKeyPair userKey, string purpose)
    {
        if (data.Length < NonceSize + TagSize) return null;
        var result = new byte[data.Length - NonceSize - TagSize];
        var key = Key(userKey);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(data[..NonceSize], data[(NonceSize + TagSize)..], data.Slice(NonceSize, TagSize), result, Encoding.UTF8.GetBytes(purpose));
            return result;
        }
        catch (CryptographicException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static byte[] Key(SymmetricKeyPair userKey)
    {
        var raw = userKey.Combined();
        try
        {
            var key = new byte[32];
            HKDF.DeriveKey(HashAlgorithmName.SHA256, raw, key, [], "Veylo.LocalSeal.v1"u8);
            return key;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }
}

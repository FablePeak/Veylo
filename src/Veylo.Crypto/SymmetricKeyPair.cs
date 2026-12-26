using System.Security.Cryptography;

namespace Veylo.Crypto;

/// <summary>
/// A legacy AES-CBC and HMAC key pair, or a V2 XAES key with its COSE id. Dispose it to clear the key when the
/// vault locks.
/// </summary>
public sealed partial class SymmetricKeyPair : IEquatable<SymmetricKeyPair>, IDisposable
{
    private readonly byte[] _encryptionKey;
    private readonly byte[] _macKey;
    private bool _disposed;

    public SymmetricKeyPair(ReadOnlySpan<byte> encryptionKey, ReadOnlySpan<byte> macKey)
    {
        if (encryptionKey.Length != 32)
        {
            throw new CryptoException(new CryptoError.InvalidKeyLength(encryptionKey.Length));
        }

        if (macKey.Length != 32)
        {
            throw new CryptoException(new CryptoError.InvalidKeyLength(macKey.Length));
        }

        _encryptionKey = encryptionKey.ToArray();
        _macKey = macKey.ToArray();
    }

    public ReadOnlySpan<byte> EncryptionKey => Live(_encryptionKey);

    public ReadOnlySpan<byte> MacKey => Live(_macKey);

    /// <summary>A 64-byte key: 32 bytes to encrypt with, 32 to authenticate with.</summary>
    public static SymmetricKeyPair FromCombined(ReadOnlySpan<byte> combined) =>
        combined.Length == 64
            ? new SymmetricKeyPair(combined[..32], combined[32..])
            : FromCoseKey(combined);

    /// <summary>Stretches a 32-byte master key with HKDF-Expand ("enc" and "mac"), as Bitwarden clients do.</summary>
    public static SymmetricKeyPair Stretched(ReadOnlySpan<byte> masterKey)
    {
        if (masterKey.Length != 32)
        {
            throw new CryptoException(new CryptoError.InvalidKeyLength(masterKey.Length));
        }

        Span<byte> encryptionKey = stackalloc byte[32];
        Span<byte> macKey = stackalloc byte[32];
        try
        {
            HKDF.Expand(HashAlgorithmName.SHA256, masterKey, encryptionKey, "enc"u8);
            HKDF.Expand(HashAlgorithmName.SHA256, masterKey, macKey, "mac"u8);
            return new SymmetricKeyPair(encryptionKey, macKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encryptionKey);
            CryptographicOperations.ZeroMemory(macKey);
        }
    }

    /// <summary>The key in the form it is wrapped and stored in. The caller clears the copy.</summary>
    public byte[] Combined() => IsV2 ? VaultV2.EncodeKey(KeyId, EncryptionKey) : [.. EncryptionKey, .. MacKey];

    public bool Equals(SymmetricKeyPair? other) =>
        other is not null
        && KeyId.SequenceEqual(other.KeyId)
        && CryptographicOperations.FixedTimeEquals(EncryptionKey, other.EncryptionKey)
        && CryptographicOperations.FixedTimeEquals(MacKey, other.MacKey);

    public override bool Equals(object? obj) => Equals(obj as SymmetricKeyPair);

    // A hash of key bytes would leak a part of the key into hash tables.
    public override int GetHashCode() => _encryptionKey.Length;

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_encryptionKey);
        CryptographicOperations.ZeroMemory(_macKey);
        _disposed = true;
    }

    private byte[] Live(byte[] key)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return key;
    }
}

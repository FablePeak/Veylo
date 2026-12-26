namespace Veylo.Crypto;

/// <summary>The V2 form of the key: 32 bytes for XAES-256-GCM and a 16-byte COSE key id, without a MAC key.</summary>
public sealed partial class SymmetricKeyPair
{
    private readonly byte[]? _keyId;

    private SymmetricKeyPair(byte[] keyId, byte[] secret)
    {
        _keyId = keyId;
        _encryptionKey = secret;
        _macKey = [];
    }

    public bool IsV2 => _keyId is not null;

    /// <summary>The COSE key id of a V2 key; empty for a legacy key pair.</summary>
    internal ReadOnlySpan<byte> KeyId => _keyId;

    private static SymmetricKeyPair FromCoseKey(ReadOnlySpan<byte> encoded)
    {
        var (keyId, secret) = VaultV2.ParseKey(encoded);
        return new SymmetricKeyPair(keyId, secret);
    }

    /// <summary>Opens a COSE message sealed under this key. The caller clears the plaintext.</summary>
    internal (byte[] Plaintext, VaultV2.Format Format) OpenCose(ReadOnlySpan<byte> message) => _keyId is null
        ? throw new CryptoException(new CryptoError.MalformedEncString())
        : VaultV2.Open(message, _keyId, EncryptionKey);

    internal byte[] SealCose(ReadOnlySpan<byte> data, VaultV2.Format format) => _keyId is null
        ? throw new CryptoException(new CryptoError.MalformedEncString())
        : VaultV2.Seal(data, _keyId, EncryptionKey, format);
}

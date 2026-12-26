using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Veylo.Crypto;

/// <summary>
/// Bitwarden's V2 account proof. The verification key is anchored in the authenticated signing key, never trusted
/// solely because it came from sync. Every value is encrypted or public.
/// </summary>
public sealed partial record AccountKeys(
    AccountKeys.SignatureKeyPair? Signature,
    AccountKeys.EncryptionKeyPair? Encryption,
    AccountKeys.SecurityStateProof? SecurityState)
{
    private const int SecurityVersion = 2;
    private const int PublicKeyLength = 1312; // ML-DSA-44

    // Bitwarden's signing namespaces.
    private const byte SignedPublicKeyNamespace = 1;
    private const byte SecurityStateNamespace = 2;

    public string? WrappedPrivateKey => Encryption?.WrappedPrivateKey;

    /// <summary>
    /// Checks the whole proof, and throws a <see cref="CryptoException"/> at the first condition that does not hold.
    /// There is no way to ignore a failure.
    /// </summary>
    /// <param name="privateKey">The wrapped private key of the profile, when it has one: it has to be the same.</param>
    public void Validate(SymmetricKeyPair userKey, string? privateKey)
    {
        if (Encryption is not { SignedPublicKey: { } signedPublicKey, PublicKey: { } publicKey } pair
            || Signature is null
            || SecurityState is not { SecurityVersion: SecurityVersion } state
            || Base64Text.Decode(publicKey) is not { } spki
            || (privateKey is not null && !string.Equals(privateKey, pair.WrappedPrivateKey, StringComparison.Ordinal)))
        {
            throw Malformed();
        }

        var (keyId, verificationKey) = OpenSigningKey(userKey);
        byte[] expected =
        [
            0xA5, 1, 7, 2, .. VaultV2.ByteString(keyId), 3, 0x38, 47, 4, 0x81, 2, 0x20,
            .. VaultV2.ByteString(verificationKey),
        ];
        if (Base64Text.Decode(Signature.VerifyingKey) is not { } verifyingKey || !verifyingKey.AsSpan().SequenceEqual(expected))
        {
            throw Mismatch();
        }

        Verify(state.SecurityState, SecurityStateNamespace, [0xA1, 0x67, .. "version"u8, SecurityVersion], keyId, verificationKey);
        Verify(
            signedPublicKey,
            SignedPublicKeyNamespace,
            [
                0xA3, 0x69, .. "algorithm"u8, 0, 0x6D, .. "contentFormat"u8, 0, 0x69, .. "publicKey"u8,
                .. VaultV2.ByteString(spki),
            ],
            keyId,
            verificationKey);
        CheckPrivateKey(userKey, pair.WrappedPrivateKey, spki);
    }

    /// <summary>The key id and the public key of the signing key: a COSE_Key that only the user key opens.</summary>
    private (byte[] KeyId, byte[] PublicKey) OpenSigningKey(SymmetricKeyPair userKey)
    {
        var (raw, format) = userKey.OpenCose(EncString.Parse(Signature!.WrappedSigningKey).Ciphertext);
        try
        {
            if (format != VaultV2.Format.CoseKey)
            {
                throw Malformed();
            }

            // COSE_Key AKP, ML-DSA-44, sign, the public key and the 32-byte private seed.
            var reader = new CoseReader(raw);
            reader.Consume([0xA6, 1, 7, 2]);
            var keyId = reader.ByteString().ToArray();
            reader.Consume([3, 0x38, 47, 4, 0x81, 1, 0x20]);
            var publicKey = reader.ByteString().ToArray();
            reader.Consume([0x21]);
            return reader.ByteString().Length == 32
                && reader.AtEnd
                && keyId.Length == VaultV2.KeyIdLength
                && publicKey.Length == PublicKeyLength
                    ? (keyId, publicKey)
                    : throw Malformed();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    /// <summary>Checks a COSE_Sign1 message: the exact header, the exact payload, and the ML-DSA-44 signature.</summary>
    private static void Verify(
        string encoded, byte signingNamespace, byte[] payload, byte[] keyId, byte[] verificationKey)
    {
        if (Base64Text.Decode(encoded) is not { } message)
        {
            throw Malformed();
        }

        var reader = new CoseReader(message);
        reader.Consume([0x84]);
        var header = reader.ByteString();

        // ML-DSA-44, CBOR, the key id, and Bitwarden's signing namespace.
        byte[] expected =
        [
            0xA4, 1, 0x38, 47, 3, 0x18, 60, 4, .. VaultV2.ByteString(keyId), 0x3A, 0, 1, 0x38, 0x7F, signingNamespace,
        ];
        if (!header.SequenceEqual(expected))
        {
            throw Malformed();
        }

        reader.Consume([0xA0]);
        if (!reader.ByteString().SequenceEqual(payload))
        {
            throw Mismatch();
        }

        var signature = reader.ByteString().ToArray();
        byte[] signed =
        [
            0x84, 0x6A, .. "Signature1"u8, .. VaultV2.ByteString(header), 0x40, .. VaultV2.ByteString(payload),
        ];
        var verifier = new MLDsaSigner(MLDsaParameters.ml_dsa_44, deterministic: false);
        verifier.Init(forSigning: false, MLDsaPublicKeyParameters.FromEncoding(MLDsaParameters.ml_dsa_44, verificationKey));
        verifier.BlockUpdate(signed, 0, signed.Length);
        if (!reader.AtEnd || !verifier.VerifySignature(signature))
        {
            throw Mismatch();
        }
    }

    /// <summary>The wrapped RSA private key has to be the one of the signed public key.</summary>
    private static void CheckPrivateKey(SymmetricKeyPair userKey, string wrappedPrivateKey, byte[] spki)
    {
        var (der, format) = userKey.OpenCose(EncString.Parse(wrappedPrivateKey).Ciphertext);
        try
        {
            using var privateKey = new RsaPrivateKey(der);
            using var trusted = RSA.Create();
            try
            {
                trusted.ImportSubjectPublicKeyInfo(spki, out _);
            }
            catch (CryptographicException)
            {
                throw Malformed();
            }

            if (format != VaultV2.Format.PrivateKey
                || !privateKey.PublicKeySpki().AsSpan().SequenceEqual(trusted.ExportSubjectPublicKeyInfo()))
            {
                throw Mismatch();
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(der);
        }
    }

    private static CryptoException Malformed() => new(new CryptoError.MalformedEncString());

    private static CryptoException Mismatch() => new(new CryptoError.MacMismatch());

    public sealed record SignatureKeyPair(string WrappedSigningKey, string VerifyingKey);

    public sealed record EncryptionKeyPair(string WrappedPrivateKey, string? PublicKey, string? SignedPublicKey);

    public sealed record SecurityStateProof(string SecurityState, int SecurityVersion);
}

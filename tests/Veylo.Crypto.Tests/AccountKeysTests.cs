using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Veylo.Crypto.Tests;

/// <summary>
/// One test for each condition of <see cref="AccountKeys.Validate"/>, on a proof made here so that every part of it
/// can be wrong on its own.
/// </summary>
public sealed class AccountKeysTests : IDisposable
{
    private readonly Proof _proof = new();

    public void Dispose() => _proof.Dispose();

    [Fact]
    public void The_made_proof_is_accepted()
    {
        _proof.Account().Validate(_proof.UserKey, null);
    }

    [Fact]
    public void A_missing_part_is_refused()
    {
        var account = _proof.Account();

        Refused(account with { Signature = null });
        Refused(account with { Encryption = null });
        Refused(account with { SecurityState = null });
        Refused(account with { Encryption = account.Encryption! with { PublicKey = null } });
        Refused(account with { Encryption = account.Encryption! with { SignedPublicKey = null } });
        Refused(account with { Encryption = account.Encryption! with { PublicKey = "not base64" } });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void Another_security_version_is_refused(int version)
    {
        var account = _proof.Account();

        Refused(account with { SecurityState = account.SecurityState! with { SecurityVersion = version } });
    }

    [Fact]
    public void Another_user_key_does_not_open_the_signing_key()
    {
        using var other = SymmetricKeyPair.FromCombined(VaultV2.EncodeKey(
            _proof.UserKey.KeyId, RandomNumberGenerator.GetBytes(32)));
        using var legacy = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));

        TestData.AssertFails<CryptoError.MacMismatch>(() => _proof.Account().Validate(other, null));
        TestData.AssertFails<CryptoError.MalformedEncString>(() => _proof.Account().Validate(legacy, null));
    }

    [Fact]
    public void A_signing_key_of_another_content_type_is_refused()
    {
        _proof.SigningKeyFormat = VaultV2.Format.Binary;

        Refused(_proof.Account());
    }

    [Theory]
    [InlineData(31)]
    [InlineData(33)]
    public void A_signing_key_with_a_seed_of_another_length_is_refused(int length)
    {
        _proof.SeedLengthInKey = length;

        Refused(_proof.Account());
    }

    [Fact]
    public void Another_verifying_key_is_refused()
    {
        var account = _proof.Account();
        using var other = new Proof();

        Mismatched(account with
        {
            Signature = account.Signature! with { VerifyingKey = other.Account().Signature!.VerifyingKey },
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void A_security_state_signed_for_another_namespace_is_refused(int signingNamespace)
    {
        _proof.StateNamespace = (byte)signingNamespace;

        Refused(_proof.Account());
    }

    [Fact]
    public void A_security_state_that_says_something_else_is_refused()
    {
        _proof.StatePayload = [0xA1, 0x67, .. "version"u8, 3];

        Mismatched(_proof.Account());
    }

    [Fact]
    public void A_signature_of_another_signing_key_is_refused()
    {
        _proof.SignerSeed = RandomNumberGenerator.GetBytes(32);

        Mismatched(_proof.Account());
    }

    [Fact]
    public void A_public_key_that_was_not_signed_is_refused()
    {
        var account = _proof.Account();
        using var other = RSA.Create(2048);

        Mismatched(account with
        {
            Encryption = account.Encryption! with
            {
                PublicKey = Convert.ToBase64String(other.ExportSubjectPublicKeyInfo()),
            },
        });
    }

    [Fact]
    public void A_private_key_that_does_not_match_the_signed_public_key_is_refused()
    {
        using var other = RSA.Create(2048);
        _proof.PrivateKey = other.ExportPkcs8PrivateKey();

        Mismatched(_proof.Account());
    }

    [Fact]
    public void A_private_key_of_another_content_type_is_refused()
    {
        _proof.PrivateKeyFormat = VaultV2.Format.Binary;

        Mismatched(_proof.Account());
    }

    [Fact]
    public void A_private_key_that_is_none_is_refused()
    {
        _proof.PrivateKey = [1, 2, 3];

        Refused(_proof.Account());
    }

    [Fact]
    public void Bytes_after_a_signature_are_refused()
    {
        var account = _proof.Account();
        byte[] longer = [.. Convert.FromBase64String(account.SecurityState!.SecurityState), 0];

        Mismatched(account with
        {
            SecurityState = account.SecurityState with { SecurityState = Convert.ToBase64String(longer) },
        });
    }

    private void Refused(AccountKeys account) =>
        TestData.AssertFails<CryptoError.MalformedEncString>(() => account.Validate(_proof.UserKey, null));

    private void Mismatched(AccountKeys account) =>
        TestData.AssertFails<CryptoError.MacMismatch>(() => account.Validate(_proof.UserKey, null));

    private sealed class Proof : IDisposable
    {
        private readonly byte[] _signingKeyId = RandomNumberGenerator.GetBytes(16);
        private readonly byte[] _seed = RandomNumberGenerator.GetBytes(32);
        private readonly RSA _rsa = RSA.Create(2048);

        public Proof()
        {
            UserKey = SymmetricKeyPair.FromCombined(VaultV2.EncodeKey(
                RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(32)));
            PrivateKey = _rsa.ExportPkcs8PrivateKey();
        }

        public SymmetricKeyPair UserKey { get; }

        public VaultV2.Format SigningKeyFormat { get; set; } = VaultV2.Format.CoseKey;

        public int SeedLengthInKey { get; set; } = 32;

        public byte StateNamespace { get; set; } = 2;

        public byte[] StatePayload { get; set; } = [0xA1, 0x67, .. "version"u8, 2];

        public byte[]? SignerSeed { get; set; }

        public byte[] PrivateKey { get; set; }

        public VaultV2.Format PrivateKeyFormat { get; set; } = VaultV2.Format.PrivateKey;

        public AccountKeys Account()
        {
            var publicKey = MLDsaPrivateKeyParameters.FromSeed(MLDsaParameters.ml_dsa_44, _seed).GetPublicKeyEncoded();
            var seed = new byte[SeedLengthInKey];
            _seed.AsSpan(0, Math.Min(seed.Length, 32)).CopyTo(seed);
            byte[] signingKey =
            [
                0xA6, 1, 7, 2, .. VaultV2.ByteString(_signingKeyId), 3, 0x38, 47, 4, 0x81, 1, 0x20,
                .. VaultV2.ByteString(publicKey), 0x21, .. VaultV2.ByteString(seed),
            ];
            byte[] verifyingKey =
            [
                0xA5, 1, 7, 2, .. VaultV2.ByteString(_signingKeyId), 3, 0x38, 47, 4, 0x81, 2, 0x20,
                .. VaultV2.ByteString(publicKey),
            ];
            var spki = _rsa.ExportSubjectPublicKeyInfo();
            byte[] keyPayload =
            [
                0xA3, 0x69, .. "algorithm"u8, 0, 0x6D, .. "contentFormat"u8, 0, 0x69, .. "publicKey"u8,
                .. VaultV2.ByteString(spki),
            ];

            return new AccountKeys(
                new AccountKeys.SignatureKeyPair(Wrap(signingKey, SigningKeyFormat), Convert.ToBase64String(verifyingKey)),
                new AccountKeys.EncryptionKeyPair(
                    Wrap(PrivateKey, PrivateKeyFormat),
                    Convert.ToBase64String(spki),
                    Sign(1, keyPayload)),
                new AccountKeys.SecurityStateProof(Sign(StateNamespace, StatePayload), 2));
        }

        public void Dispose()
        {
            UserKey.Dispose();
            _rsa.Dispose();
        }

        private string Wrap(byte[] data, VaultV2.Format format) =>
            "7." + Convert.ToBase64String(UserKey.SealCose(data, format));

        private string Sign(byte signingNamespace, byte[] payload)
        {
            byte[] header =
            [
                0xA4, 1, 0x38, 47, 3, 0x18, 60, 4, .. VaultV2.ByteString(_signingKeyId), 0x3A, 0, 1, 0x38, 0x7F,
                signingNamespace,
            ];
            byte[] signed =
            [
                0x84, 0x6A, .. "Signature1"u8, .. VaultV2.ByteString(header), 0x40, .. VaultV2.ByteString(payload),
            ];
            var signer = new MLDsaSigner(MLDsaParameters.ml_dsa_44, deterministic: false);
            signer.Init(forSigning: true, MLDsaPrivateKeyParameters.FromSeed(MLDsaParameters.ml_dsa_44, SignerSeed ?? _seed));
            signer.BlockUpdate(signed, 0, signed.Length);
            byte[] message =
            [
                0x84, .. VaultV2.ByteString(header), 0xA0, .. VaultV2.ByteString(payload),
                .. VaultV2.ByteString(signer.GenerateSignature()),
            ];
            return Convert.ToBase64String(message);
        }
    }
}

using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Security;

namespace Veylo.Crypto.Tests;

/// <summary>Upstream PasskeyTests.swift.</summary>
public class PasskeyTests
{
    private static readonly byte[] s_clientDataHash =
        SHA256.HashData("""{"type":"webauthn.create","challenge":"abc","origin":"https://example.com"}"""u8);

    [Fact]
    public void Cbor_encoding()
    {
        Assert.Equal([0x26], CborValue.Int(-7).Encode());
        Assert.Equal([0x18, 0x18], CborValue.Int(24).Encode());
        Assert.Equal([0x19, 0x01, 0xF4], CborValue.Int(500).Encode());
        Assert.Equal([0x63, 0x66, 0x6D, 0x74], CborValue.Text("fmt").Encode());
        Assert.Equal([0xA0], CborValue.Map().Encode());
        Assert.Equal([0x58, 0x20], CborValue.Bytes(new byte[32]).Encode()[..2]);
    }

    [Fact]
    public void Credential_id_formats()
    {
        var raw = Passkey.RawCredentialId("a2f5f2d4-5e2b-4c1e-8f3a-0123456789ab");

        Assert.NotNull(raw);
        Assert.Equal(16, raw.Length);
        Assert.Equal(0xA2, raw[0]);
        Assert.Equal(0xAB, raw[^1]);
        Assert.Equal([1, 2, 3], Passkey.RawCredentialId("b64.AQID"));
        Assert.Null(Passkey.RawCredentialId("nope"));
        Assert.Equal([0xFB, 0xFF], Base64Text.DecodeUrl(Base64Text.EncodeUrl([0xFB, 0xFF])));
    }

    [Fact]
    public void Register_then_assert()
    {
        var handle = "user-123"u8.ToArray();
        var registration = Passkey.Register("example.com", "usagi", handle, s_clientDataHash, rpName: "Example");

        Assert.Equal(registration.CredentialId, registration.Credential.RawId);
        Assert.Equal(handle, registration.Credential.RawUserHandle);

        // attestationObject: {"fmt": "none", "attStmt": {}, "authData": h'…'}
        var attestation = registration.AttestationObject;
        Assert.Equal(0xA3, attestation[0]);
        var marker = CborValue.Text("authData").Encode();
        var at = attestation.AsSpan().IndexOf(marker);
        Assert.True(at >= 0);
        var authData = attestation.AsSpan(at + marker.Length);
        Assert.Equal(0x58, authData[0]); // bytes, 1-byte length (148)
        Assert.Equal(148, authData[1]);
        authData = authData[2..];
        Assert.Equal(SHA256.HashData("example.com"u8), authData[..32].ToArray());
        Assert.Equal(0x5D, authData[32]); // UP UV BE BS AT
        var idLength = authData[53] << 8 | authData[54];
        Assert.Equal(16, idLength);
        var cose = authData[(55 + idLength)..];
        var point = new ECPoint { X = cose[10..42].ToArray(), Y = cose[45..77].ToArray() };
        using var publicKey = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = point });

        var assertion = Passkey.CreateAssertion(registration.Credential, s_clientDataHash);

        Assert.Equal(registration.CredentialId, assertion.CredentialId);
        Assert.Equal(handle, assertion.UserHandle);
        Assert.Equal(0, assertion.Counter);
        Assert.Equal(37, assertion.AuthenticatorData.Length);
        Assert.Equal(0x1D, assertion.AuthenticatorData[32]);
        byte[] signed = [.. assertion.AuthenticatorData, .. s_clientDataHash];
        Assert.True(publicKey.VerifyData(
            signed,
            assertion.Signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
    }

    [Fact]
    public void Counter_advances_only_when_counting()
    {
        var credential = Passkey.Register("example.com", null, [1], s_clientDataHash).Credential;
        credential = credential with { Counter = 7 };

        var assertion = Passkey.CreateAssertion(credential, s_clientDataHash);

        Assert.Equal(8, assertion.Counter);
        Assert.Equal([0, 0, 0, 8], assertion.AuthenticatorData[^4..]);
    }

    // keyValue must be PKCS#8 so other Bitwarden clients can import it. Upstream asks openssl; here
    // BouncyCastle is the independent reader.
    [Fact]
    public void The_key_is_pkcs8()
    {
        var credential = Passkey.Register("example.com", null, [1], s_clientDataHash).Credential;
        var der = Base64Text.DecodeUrl(credential.KeyValue);
        Assert.NotNull(der);

        var key = PrivateKeyFactory.CreateKey(der);

        Assert.True(key.IsPrivate);
    }

    [Fact]
    public void Other_algorithms_are_rejected()
    {
        var error = Assert.Throws<PasskeyException>(
            () => Passkey.Register("x", null, [1], s_clientDataHash, algorithms: [-257]));

        Assert.Equal(PasskeyFailure.UnsupportedAlgorithm, error.Failure);
    }

    [Fact]
    public void A_broken_key_or_id_is_refused()
    {
        var credential = Passkey.Register("example.com", null, [1], s_clientDataHash).Credential;

        var badKey = Assert.Throws<PasskeyException>(
            () => Passkey.CreateAssertion(credential with { KeyValue = "AAAA" }, s_clientDataHash));
        var badId = Assert.Throws<PasskeyException>(
            () => Passkey.CreateAssertion(credential with { CredentialId = "nope" }, s_clientDataHash));

        Assert.Equal(PasskeyFailure.BadKey, badKey.Failure);
        Assert.Equal(PasskeyFailure.BadCredentialId, badId.Failure);
    }

    [Fact]
    public void A_credential_does_not_print_its_key()
    {
        var credential = Passkey.Register("example.com", null, [1], s_clientDataHash).Credential;

        Assert.DoesNotContain(credential.KeyValue, credential.ToString(), StringComparison.Ordinal);
    }
}

/// <summary>Upstream EncArrayBufferTests (in PasskeyTests.swift).</summary>
public class EncArrayBufferTests
{
    [Fact]
    public void Binary_files_match_the_existing_string_codec_at_every_padding_length()
    {
        using var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        for (var length = 0; length <= 48; length++)
        {
            var file = TestData.Ascending(0, length);
            var old = EncString.Encrypt(file, key);
            byte[] encoded = [2, .. old.Iv, .. old.Mac, .. old.Ciphertext];
            Assert.Equal(file, EncArrayBuffer.Decrypt(encoded, key));

            var current = EncArrayBuffer.Encrypt(file, key);
            var value = new EncString(current[1..17], current[49..], current[17..49]);
            Assert.Equal(file, value.Decrypt(key));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Each_file_operation_allocates_only_one_large_array(bool v2)
    {
        using var key = SymmetricKeyPair.FromCombined(v2
            ? VaultV2.EncodeKey(new byte[16], TestData.Ascending(0, 32))
            : TestData.Ascending(0, 64));
        var file = new byte[4 * 1024 * 1024 + 7];
        file[^1] = 42;
        var start = GC.GetAllocatedBytesForCurrentThread();
        var encrypted = EncArrayBuffer.Encrypt(file, key);
        var middle = GC.GetAllocatedBytesForCurrentThread();
        var decrypted = EncArrayBuffer.Decrypt(encrypted, key);
        var end = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(file.AsSpan().SequenceEqual(decrypted));
        Assert.InRange(middle - start, encrypted.Length, encrypted.Length + 256 * 1024L);
        Assert.InRange(end - middle, file.Length, file.Length + 256 * 1024L);
    }

    [Fact]
    public void Round_trip_and_tamper()
    {
        using var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        byte[] file = [.. Enumerable.Range(0, 10_000).Select(i => (byte)(i % 251))];
        var sealedBytes = EncArrayBuffer.Encrypt(file, key);

        Assert.Equal(2, sealedBytes[0]);
        Assert.True(sealedBytes.Length > file.Length + 49);
        Assert.Equal(file, EncArrayBuffer.Decrypt(sealedBytes, key));
        // Works on a slice too.
        byte[] shifted = [9, .. sealedBytes];
        Assert.Equal(file, EncArrayBuffer.Decrypt(shifted.AsSpan(1), key));
        sealedBytes[^1] ^= 1;
        TestData.AssertFails<CryptoError.MacMismatch>(() => EncArrayBuffer.Decrypt(sealedBytes, key));
        TestData.AssertFails<CryptoError.MalformedEncString>(() => EncArrayBuffer.Decrypt([2, 0, 0], key));
    }
}

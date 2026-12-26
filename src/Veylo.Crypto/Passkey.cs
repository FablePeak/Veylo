using System.Security.Cryptography;
using System.Text;

namespace Veylo.Crypto;

/// <summary>
/// A WebAuthn ES256 credential in the shape Bitwarden stores it (<c>login.fido2Credentials</c>), decrypted.
/// Every client that syncs the vault can use it, so the format must match the official clients exactly:
/// <c>keyValue</c> is base64url PKCS#8, <c>credentialId</c> a GUID (or <c>b64.</c>-prefixed base64url for
/// imported ids), <c>userHandle</c> base64url, <c>counter</c> a decimal string.
/// </summary>
public sealed record PasskeyCredential
{
    public required string CredentialId { get; init; }

    public required string KeyValue { get; init; }

    public required string RpId { get; init; }

    public string? RpName { get; init; }

    public string? UserHandle { get; init; }

    public string? UserName { get; init; }

    public string? UserDisplayName { get; init; }

    public int Counter { get; init; }

    public bool Discoverable { get; init; } = true;

    public required DateTimeOffset CreationDate { get; init; }

    /// <summary>The raw credential id the relying party sees.</summary>
    public byte[]? RawId => Passkey.RawCredentialId(CredentialId);

    public byte[]? RawUserHandle => UserHandle is null ? null : Base64Text.DecodeUrl(UserHandle);

    // The record holds a private key.
    public override string ToString() => nameof(PasskeyCredential);
}

public enum PasskeyFailure
{
    UnsupportedAlgorithm,
    BadKey,
    BadCredentialId,
}

public sealed class PasskeyException(PasskeyFailure failure) : Exception($"Passkey failed: {failure}")
{
    public PasskeyFailure Failure { get; } = failure;
}

public sealed record PasskeyRegistration(PasskeyCredential Credential, byte[] CredentialId, byte[] AttestationObject);

/// <param name="Counter">The counter value signed; persist it back if it changed.</param>
public sealed record PasskeyAssertion(byte[] CredentialId, byte[] AuthenticatorData, byte[] Signature, byte[] UserHandle, int Counter);

public static class Passkey
{
    /// <summary>COSE algorithm ES256, the only one we create.</summary>
    public const int Es256 = -7;

    // UP | UV | BE | BS (backup eligible and backed up: the passkey syncs through the vault).
    private const byte AssertionFlags = 0x01 | 0x04 | 0x08 | 0x10;
    private const byte RegistrationFlags = AssertionFlags | 0x40; // + AT

    /// <summary>Creates a new discoverable ES256 passkey and its "none" attestation.</summary>
    public static PasskeyRegistration Register(
        string rpId,
        string? userName,
        byte[] userHandle,
        byte[] clientDataHash,
        string? rpName = null,
        string? userDisplayName = null,
        IReadOnlyList<int>? algorithms = null,
        TimeProvider? timeProvider = null)
    {
        if (algorithms is { Count: > 0 } && !algorithms.Contains(Es256))
        {
            throw new PasskeyException(PasskeyFailure.UnsupportedAlgorithm);
        }

        // A "none" attestation signs nothing; the system echoes the hash back.
        _ = clientDataHash;

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var guid = NewGuid();
        var credentialId = guid.ToByteArray(bigEndian: true);
        var credential = new PasskeyCredential
        {
            CredentialId = guid.ToString("D"),
            KeyValue = Base64Text.EncodeUrl(key.ExportPkcs8PrivateKey()),
            RpId = rpId,
            RpName = rpName,
            UserHandle = Base64Text.EncodeUrl(userHandle),
            UserName = userName,
            UserDisplayName = userDisplayName,
            CreationDate = (timeProvider ?? TimeProvider.System).GetUtcNow(),
        };

        var point = key.ExportParameters(includePrivateParameters: false).Q;
        var cose = CborValue.Map(
            (CborValue.Int(1), CborValue.Int(2)),       // kty: EC2
            (CborValue.Int(3), CborValue.Int(Es256)),   // alg: ES256
            (CborValue.Int(-1), CborValue.Int(1)),      // crv: P-256
            (CborValue.Int(-2), CborValue.Bytes(point.X)),
            (CborValue.Int(-3), CborValue.Bytes(point.Y))).Encode();
        byte[] attested =
        [
            .. new byte[16], // all-zero AAGUID: "none" attestation, no authenticator model is claimed
            (byte)(credentialId.Length >> 8), (byte)credentialId.Length,
            .. credentialId,
            .. cose,
        ];
        byte[] authData = [.. AuthenticatorData(rpId, RegistrationFlags, 0), .. attested];
        var attestation = CborValue.Map(
            (CborValue.Text("fmt"), CborValue.Text("none")),
            (CborValue.Text("attStmt"), CborValue.Map()),
            (CborValue.Text("authData"), CborValue.Bytes(authData))).Encode();
        return new PasskeyRegistration(credential, credentialId, attestation);
    }

    /// <summary>Signs an assertion with a stored passkey.</summary>
    public static PasskeyAssertion CreateAssertion(PasskeyCredential credential, byte[] clientDataHash)
    {
        using var key = ImportKey(credential.KeyValue);
        var id = credential.RawId ?? throw new PasskeyException(PasskeyFailure.BadCredentialId);

        // Synced passkeys usually keep 0 (no counter); only advance one that is already counting.
        var counter = credential.Counter > 0 ? unchecked(credential.Counter + 1) : 0;
        var authData = AuthenticatorData(credential.RpId, AssertionFlags, unchecked((uint)counter));
        byte[] signed = [.. authData, .. clientDataHash];
        var signature = key.SignData(signed, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        return new PasskeyAssertion(id, authData, signature, credential.RawUserHandle ?? [], counter);
    }

    /// <summary>Bitwarden's credential id string as the bytes the relying party knows.</summary>
    public static byte[]? RawCredentialId(string id)
    {
        if (id.StartsWith("b64.", StringComparison.Ordinal))
        {
            return Base64Text.DecodeUrl(id[4..]);
        }

        return id.Length == 36 && Guid.TryParseExact(id, "D", out var guid) ? guid.ToByteArray(bigEndian: true) : null;
    }

    private static ECDsa ImportKey(string keyValue)
    {
        var der = Base64Text.DecodeUrl(keyValue) ?? throw new PasskeyException(PasskeyFailure.BadKey);
        var key = ECDsa.Create();
        try
        {
            key.ImportPkcs8PrivateKey(der, out _);
            if (key.ExportParameters(includePrivateParameters: false).Curve.Oid.Value
                != ECCurve.NamedCurves.nistP256.Oid.Value)
            {
                throw new PasskeyException(PasskeyFailure.BadKey);
            }

            return key;
        }
        catch (CryptographicException)
        {
            key.Dispose();
            throw new PasskeyException(PasskeyFailure.BadKey);
        }
        catch (PasskeyException)
        {
            key.Dispose();
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(der);
        }
    }

    private static byte[] AuthenticatorData(string rpId, byte flags, uint counter) =>
    [
        .. SHA256.HashData(Encoding.UTF8.GetBytes(rpId)),
        flags,
        (byte)(counter >> 24), (byte)(counter >> 16), (byte)(counter >> 8), (byte)counter,
    ];

    /// <summary>A version 4 GUID from the cryptographic generator.</summary>
    private static Guid NewGuid()
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }
}

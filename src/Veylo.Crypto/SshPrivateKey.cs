using System.Numerics;
using System.Security.Cryptography;
using Org.BouncyCastle.Asn1.X9;

namespace Veylo.Crypto;

public closed record SshKeyError
{
    public sealed record NotOpenSsh : SshKeyError;

    public sealed record Encrypted : SshKeyError;

    public sealed record Unsupported(string Type) : SshKeyError;

    public sealed record Malformed : SshKeyError;
}

public sealed class SshKeyException(SshKeyError error) : Exception($"SSH key refused: {error.GetType().Name}")
{
    public SshKeyError Error { get; } = error;
}

/// <summary>
/// An unencrypted OpenSSH private key (<c>-----BEGIN OPENSSH PRIVATE KEY-----</c>, as Bitwarden stores them),
/// read for its public half: Ed25519, ECDSA P-256/384/521 and RSA. Veylo does not sign with it, so the
/// private half is only checked, not kept.
/// </summary>
public sealed class SshPrivateKey
{
    private readonly byte[] _publicBlob;

    private SshPrivateKey(byte[] publicBlob, string type, string comment)
    {
        _publicBlob = publicBlob;
        Type = type;
        Comment = comment;
    }

    /// <summary>The wire-format public key (what <c>ssh-add -L</c> prints, base64-decoded).</summary>
    public ReadOnlySpan<byte> PublicBlob => _publicBlob;

    public string Type { get; }

    public string Comment { get; }

    /// <summary><c>ssh-ed25519 AAAA… comment</c></summary>
    public string AuthorizedKey =>
        string.Join(' ', new[] { Type, Convert.ToBase64String(_publicBlob), Comment }.Where(part => part.Length > 0));

    public string Fingerprint => FingerprintOf(_publicBlob);

    public static SshPrivateKey Parse(string pem)
    {
        var body = string.Concat(pem
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Where(line => !line.StartsWith("-----", StringComparison.Ordinal)));
        var magic = "openssh-key-v1\0"u8;
        if (!pem.Contains("BEGIN OPENSSH PRIVATE KEY", StringComparison.Ordinal)
            || Base64Text.Decode(body) is not { } raw
            || !raw.AsSpan().StartsWith(magic))
        {
            throw Refused(new SshKeyError.NotOpenSsh());
        }

        try
        {
            var reader = new SshReader(raw.AsSpan(magic.Length));
            var cipher = reader.Text();
            var kdf = reader.Text();
            reader.String(); // kdf options
            if (cipher != "none" || kdf != "none")
            {
                throw Refused(new SshKeyError.Encrypted());
            }

            if (reader.UInt32() != 1)
            {
                throw Refused(new SshKeyError.Unsupported("multiple keys"));
            }

            var publicBlob = reader.String().ToArray();
            var secret = new SshReader(reader.String());
            if (secret.UInt32() != secret.UInt32()) // check ints
            {
                throw Refused(new SshKeyError.Malformed());
            }

            var type = secret.Text();
            CheckPrivateHalf(type, ref secret);

            var comment = "";
            if (!secret.IsAtEnd)
            {
                try
                {
                    comment = secret.Text();
                }
                catch (SshKeyException)
                {
                    // A comment is optional.
                }
            }

            return new SshPrivateKey(publicBlob, type, comment);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    internal static string FingerprintOf(ReadOnlySpan<byte> publicBlob) =>
        "SHA256:" + Convert.ToBase64String(SHA256.HashData(publicBlob)).TrimEnd('=');

    private static void CheckPrivateHalf(string type, ref SshReader secret)
    {
        switch (type)
        {
            case "ssh-ed25519":
                secret.String();
                if (secret.String().Length < 32)
                {
                    throw Refused(new SshKeyError.Malformed());
                }

                break;

            case "ecdsa-sha2-nistp256" or "ecdsa-sha2-nistp384" or "ecdsa-sha2-nistp521":
                secret.String();
                secret.String();
                var scalar = new BigInteger(secret.MPInt(), isUnsigned: true, isBigEndian: true);
                var curve = ECNamedCurveTable.GetByName("P-" + type[^3..]);
                var order = new BigInteger(curve.N.ToByteArrayUnsigned(), isUnsigned: true, isBigEndian: true);
                if (scalar <= BigInteger.Zero || scalar >= order)
                {
                    throw Refused(new SshKeyError.Malformed());
                }

                break;

            case "ssh-rsa":
                var n = secret.MPInt();
                var e = secret.MPInt();
                var d = secret.MPInt();
                var inverseQ = secret.MPInt();
                var p = secret.MPInt();
                var q = secret.MPInt();
                CheckRsa(n, e, d, p, q, inverseQ);
                break;

            default:
                throw Refused(new SshKeyError.Unsupported(type));
        }
    }

    /// <summary>The operating system must accept the numbers as one key. OpenSSH files do not store dP and dQ.</summary>
    private static void CheckRsa(
        ReadOnlySpan<byte> n, ReadOnlySpan<byte> e, ReadOnlySpan<byte> d,
        ReadOnlySpan<byte> p, ReadOnlySpan<byte> q, ReadOnlySpan<byte> inverseQ)
    {
        var half = (n.Length + 1) / 2;
        var privateExponent = new BigInteger(d, isUnsigned: true, isBigEndian: true);
        var primeP = new BigInteger(p, isUnsigned: true, isBigEndian: true);
        var primeQ = new BigInteger(q, isUnsigned: true, isBigEndian: true);
        if (n.IsEmpty || e.IsEmpty || primeP <= BigInteger.One || primeQ <= BigInteger.One
            || d.Length > n.Length || p.Length > half || q.Length > half || inverseQ.Length > half)
        {
            throw Refused(new SshKeyError.Malformed());
        }

        var parameters = new RSAParameters
        {
            Modulus = n.ToArray(),
            Exponent = e.ToArray(),
            D = Padded(d, n.Length),
            P = Padded(p, half),
            Q = Padded(q, half),
            DP = Padded((privateExponent % (primeP - 1)).ToByteArray(isUnsigned: true, isBigEndian: true), half),
            DQ = Padded((privateExponent % (primeQ - 1)).ToByteArray(isUnsigned: true, isBigEndian: true), half),
            InverseQ = Padded(inverseQ, half),
        };
        try
        {
            using var rsa = RSA.Create(parameters);
        }
        catch (CryptographicException)
        {
            throw Refused(new SshKeyError.Malformed());
        }
        finally
        {
            foreach (var secretPart in new[] { parameters.D, parameters.P, parameters.Q, parameters.DP, parameters.DQ, parameters.InverseQ })
            {
                CryptographicOperations.ZeroMemory(secretPart);
            }
        }
    }

    private static byte[] Padded(ReadOnlySpan<byte> value, int length)
    {
        var padded = new byte[length];
        value.CopyTo(padded.AsSpan(length - value.Length));
        return padded;
    }

    private static SshKeyException Refused(SshKeyError error) => new(error);
}

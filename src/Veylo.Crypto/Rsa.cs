using System.Globalization;
using System.Security.Cryptography;

namespace Veylo.Crypto;

/// <summary>The account's RSA private key, used to unwrap organization keys (EncString types 3 to 6).</summary>
public sealed class RsaPrivateKey : IDisposable
{
    private readonly RSA _rsa;

    private RsaPrivateKey(RSA rsa) => _rsa = rsa;

    /// <param name="pkcs8">DER-encoded PKCS#8 PrivateKeyInfo, as stored (encrypted) in the profile.</param>
    public RsaPrivateKey(ReadOnlySpan<byte> pkcs8)
    {
        var rsa = RSA.Create();
        try
        {
            rsa.ImportPkcs8PrivateKey(pkcs8, out _);
        }
        catch (CryptographicException)
        {
            rsa.Dispose();
            throw new CryptoException(new CryptoError.MalformedEncString());
        }

        _rsa = rsa;
    }

    /// <summary>A new 2048-bit key (a device asking to sign in keeps it until the answer arrives).</summary>
    public static RsaPrivateKey Generate() => new(RSA.Create(2048));

    /// <summary>Decrypts <c>4.&lt;b64&gt;</c> (RSA-OAEP-SHA1) or <c>3.&lt;b64&gt;</c> (RSA-OAEP-SHA256) values.</summary>
    public byte[] Decrypt(string encString)
    {
        var dot = encString.IndexOf('.');
        if (dot < 0
            || !int.TryParse(encString.AsSpan(0, dot), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var type))
        {
            throw new CryptoException(new CryptoError.MalformedEncString());
        }

        var payload = encString[(dot + 1)..].Split('|', StringSplitOptions.RemoveEmptyEntries);
        if (Base64Text.Decode(payload.Length > 0 ? payload[0] : "") is not { } cipher)
        {
            throw new CryptoException(new CryptoError.MalformedEncString());
        }

        var padding = type switch
        {
            4 or 6 => RSAEncryptionPadding.OaepSHA1,
            3 or 5 => RSAEncryptionPadding.OaepSHA256,
            _ => throw new CryptoException(new CryptoError.UnsupportedEncType(type)),
        };

        try
        {
            return _rsa.Decrypt(cipher, padding);
        }
        catch (CryptographicException)
        {
            throw new CryptoException(new CryptoError.MacMismatch());
        }
    }

    /// <summary>The matching public key as SubjectPublicKeyInfo DER, the form Bitwarden stores and hashes.</summary>
    public byte[] PublicKeySpki() => _rsa.ExportSubjectPublicKeyInfo();

    public void Dispose() => _rsa.Dispose();
}

/// <summary>Someone else's RSA public key (a device asking to sign in, an emergency contact): wraps a key for them.</summary>
public sealed class RsaPublicKey : IDisposable
{
    private readonly RSA _rsa;
    private readonly byte[] _spki;

    /// <param name="spki">SubjectPublicKeyInfo DER (what the server returns, base64-decoded).</param>
    public RsaPublicKey(ReadOnlySpan<byte> spki)
    {
        var rsa = RSA.Create();
        try
        {
            rsa.ImportSubjectPublicKeyInfo(spki, out _);
        }
        catch (CryptographicException)
        {
            rsa.Dispose();
            throw new CryptoException(new CryptoError.MalformedEncString());
        }

        _rsa = rsa;
        _spki = spki.ToArray();
    }

    public ReadOnlySpan<byte> Spki => _spki;

    /// <summary>RSA-OAEP-SHA1, as a value of type 4 (<c>4.&lt;base64&gt;</c>).</summary>
    public string Encrypt(ReadOnlySpan<byte> data)
    {
        try
        {
            return "4." + Convert.ToBase64String(_rsa.Encrypt(data.ToArray(), RSAEncryptionPadding.OaepSHA1));
        }
        catch (CryptographicException)
        {
            throw new CryptoException(new CryptoError.CipherFailure());
        }
    }

    public void Dispose() => _rsa.Dispose();
}

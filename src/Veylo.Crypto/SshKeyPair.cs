using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Parameters;

namespace Veylo.Crypto;

/// <summary>New Ed25519 SSH keys in OpenSSH formats (unencrypted private key, public key line, SHA-256 fingerprint).</summary>
public sealed record SshKeyPair(string PrivateKey, string PublicKey, string Fingerprint)
{
    // The record holds a private key.
    public override string ToString() => nameof(SshKeyPair);

    public static SshKeyPair GenerateEd25519(string comment = "")
    {
        var seed = NewEd25519Seed();
        try
        {
            return Ed25519(seed, comment);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seed);
        }
    }

    /// <summary>A fresh 32-byte Ed25519 seed, to hold while a comment is still being typed.</summary>
    public static byte[] NewEd25519Seed() => RandomNumberGenerator.GetBytes(32);

    /// <summary>The same key with a different comment (the comment is stored in both halves).</summary>
    public static SshKeyPair Ed25519(byte[] seed, string comment = "")
    {
        if (seed.Length != 32)
        {
            throw new CryptoException(new CryptoError.InvalidKeyLength(seed.Length));
        }

        var publicKey = new Ed25519PrivateKeyParameters(seed).GeneratePublicKey().GetEncoded();
        var publicBlob = new SshWriter();
        publicBlob.String("ssh-ed25519");
        publicBlob.String(publicKey);

        // openssh-key-v1: magic, cipher "none", kdf "none", kdfoptions "", 1 key, public blob, private section.
        var check = (uint)RandomNumberGenerator.GetInt32(int.MaxValue);
        var secret = new SshWriter();
        secret.UInt32(check);
        secret.UInt32(check);
        secret.String("ssh-ed25519");
        secret.String(publicKey);
        secret.String([.. seed, .. publicKey]);
        secret.String(comment);
        for (byte pad = 1; secret.Length % 8 != 0; pad++)
        {
            secret.Byte(pad);
        }

        var blob = new SshWriter();
        blob.Raw("openssh-key-v1\0"u8);
        blob.String("none");
        blob.String("none");
        blob.String("");
        blob.UInt32(1);
        blob.String(publicBlob.ToArray());
        blob.String(secret.ToArray());
        var body = Convert.ToBase64String(blob.ToArray(), Base64FormattingOptions.InsertLineBreaks).ReplaceLineEndings("\n");
        var pem = $"-----BEGIN OPENSSH PRIVATE KEY-----\n{body}\n-----END OPENSSH PRIVATE KEY-----\n";

        var publicLine = "ssh-ed25519 " + Convert.ToBase64String(publicBlob.ToArray())
            + (comment.Length == 0 ? "" : $" {comment}");
        return new SshKeyPair(pem, publicLine, SshPrivateKey.FingerprintOf(publicBlob.ToArray()));
    }
}

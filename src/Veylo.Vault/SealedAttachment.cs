using System.Security.Cryptography;
using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>A file encrypted for upload: under a key of its own, which is wrapped by the item's key.</summary>
public sealed record SealedAttachment(
    /// <summary>The file name, encrypted under the item key.</summary>
    string FileName,
    /// <summary>The attachment's key, encrypted under the item key.</summary>
    string Key,
    /// <summary>The contents, encrypted under the attachment's key.</summary>
    byte[] Encrypted)
{
    public static SealedAttachment Seal(string name, ReadOnlySpan<byte> contents, SymmetricKeyPair itemKey)
    {
        var raw = RandomNumberGenerator.GetBytes(64);
        try
        {
            using var attachmentKey = SymmetricKeyPair.FromCombined(raw);
            return new SealedAttachment(
                EncString.Encrypt(Encoding.UTF8.GetBytes(name), itemKey).ToString(),
                EncString.Wrap(raw, itemKey).ToString(),
                EncArrayBuffer.Encrypt(contents, attachmentKey));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    private bool PrintMembers(StringBuilder builder) => false;
}

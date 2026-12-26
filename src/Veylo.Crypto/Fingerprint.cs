using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Veylo.Crypto;

/// <summary>
/// Bitwarden's account fingerprint phrase: five EFF words from HKDF-Expand(SHA-256(public key), user id).
/// Compared out loud with someone before trusting their key.
/// </summary>
public static class Fingerprint
{
    public static IReadOnlyList<string> Phrase(ReadOnlySpan<byte> publicKeySpki, string material)
    {
        Span<byte> pseudoRandomKey = stackalloc byte[32];
        SHA256.HashData(publicKeySpki, pseudoRandomKey);
        Span<byte> expanded = stackalloc byte[32];
        HKDF.Expand(HashAlgorithmName.SHA256, pseudoRandomKey, expanded, Encoding.UTF8.GetBytes(material));
        return Words(expanded);
    }

    /// <summary>The hash as one big-endian number, taken apart in base 7,776, least significant digit first.</summary>
    internal static IReadOnlyList<string> Words(ReadOnlySpan<byte> hash, int count = 5)
    {
        var list = PassphraseGenerator.WordList;
        var number = new BigInteger(hash, isUnsigned: true, isBigEndian: true);
        var words = new string[count];
        for (var i = 0; i < count; i++)
        {
            (number, var remainder) = BigInteger.DivRem(number, list.Count);
            words[i] = list[(int)remainder];
        }

        return words;
    }
}

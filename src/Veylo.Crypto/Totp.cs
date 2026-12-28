using System.Buffers.Binary;
using System.Collections.Frozen;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Veylo.Crypto;

public enum TotpAlgorithm
{
    Sha1,
    Sha256,
    Sha512,
}

/// <summary>RFC 6238 one-time codes from a Bitwarden <c>totp</c> field (raw base32 or an <c>otpauth://</c> URI).</summary>
public sealed class Totp
{
    private static readonly FrozenDictionary<string, TotpAlgorithm> s_algorithms = new Dictionary<string, TotpAlgorithm>
    {
        ["SHA1"] = TotpAlgorithm.Sha1,
        ["SHA256"] = TotpAlgorithm.Sha256,
        ["SHA512"] = TotpAlgorithm.Sha512,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    private readonly byte[] _secret;

    private Totp(byte[] secret, int digits, int period, TotpAlgorithm algorithm)
    {
        _secret = secret;
        Digits = digits;
        Period = period;
        Algorithm = algorithm;
    }

    public ReadOnlySpan<byte> Secret => _secret;

    public int Digits { get; }

    public int Period { get; }

    public TotpAlgorithm Algorithm { get; }

    /// <summary>Returns <c>null</c> when the field holds nothing a code can be made from.</summary>
    public static Totp? Parse(string field)
    {
        var secretText = field.Trim();
        int digits = 6, period = 30;
        var algorithm = TotpAlgorithm.Sha1;

        if (secretText.StartsWith("otpauth:", StringComparison.OrdinalIgnoreCase))
        {
            var items = QueryItems(secretText);
            if (!items.TryGetValue("secret", out var secretItem))
            {
                return null;
            }

            secretText = secretItem;
            digits = Number(items, "digits") ?? 6;
            period = Number(items, "period") ?? 30;
            algorithm = s_algorithms.GetValueOrDefault(items.GetValueOrDefault("algorithm", "SHA1"), TotpAlgorithm.Sha1);
        }

        return Base32Decode(secretText) is { Length: > 0 } secret && digits is >= 1 and <= 10 && period > 0
            ? new Totp(secret, digits, period, algorithm)
            : null;
    }

    public string Code(DateTimeOffset at)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(counter, (ulong)(at.ToUnixTimeMilliseconds() / (Period * 1000L)));

        var mac = Algorithm switch
        {
            // RFC 6238 and every authenticator app use HMAC-SHA1 unless the URI says otherwise.
            TotpAlgorithm.Sha1 => HMACSHA1.HashData(_secret, counter),
            TotpAlgorithm.Sha256 => HMACSHA256.HashData(_secret, counter),
            TotpAlgorithm.Sha512 => HMACSHA512.HashData(_secret, counter),
            _ => throw new InvalidOperationException("Unknown TOTP algorithm"),
        };

        var offset = mac[^1] & 0x0f;
        var binary = BinaryPrimitives.ReadUInt32BigEndian(mac.AsSpan(offset)) & 0x7fff_ffffu;
        var modulus = 1u;
        for (var i = 0; i < Digits; i++)
        {
            modulus = unchecked(modulus * 10);
        }

        return (binary % modulus).ToString(CultureInfo.InvariantCulture).PadLeft(Digits, '0');
    }

    public int SecondsRemaining(DateTimeOffset at) => Period - (int)(at.ToUnixTimeSeconds() % Period);

    private static Dictionary<string, string> QueryItems(string uri)
    {
        var items = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var start = uri.IndexOf('?');
        if (start < 0)
        {
            return items;
        }

        var query = uri[(start + 1)..];
        var fragment = query.IndexOf('#');
        if (fragment >= 0)
        {
            query = query[..fragment];
        }

        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=');
            var name = Uri.UnescapeDataString(equals < 0 ? pair : pair[..equals]);
            var value = equals < 0 ? "" : Uri.UnescapeDataString(pair[(equals + 1)..]);
            items.TryAdd(name, value); // the first of a repeated name wins
        }

        return items;
    }

    private static int? Number(Dictionary<string, string> items, string name) =>
        int.TryParse(items.GetValueOrDefault(name), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    /// <summary>A secret as an <c>otpauth://</c> link writes it: base32 without padding.</summary>
    public static string Base32(ReadOnlySpan<byte> secret)
    {
        var text = new StringBuilder((secret.Length * 8 + 4) / 5);
        var bits = 0;
        var value = 0;
        foreach (var b in secret)
        {
            value = ((value << 8) | b) & 0xfff; // at most 4 bits wait for the next byte
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                text.Append(Alphabet[(value >> bits) & 31]);
            }
        }

        if (bits > 0)
        {
            text.Append(Alphabet[(value << (5 - bits)) & 31]);
        }

        return text.ToString();
    }

    private static byte[]? Base32Decode(string text)
    {
        var bits = 0;
        var value = 0;
        var output = new List<byte>(text.Length * 5 / 8);
        foreach (var c in text)
        {
            if (c is '=' or ' ' or '-')
            {
                continue;
            }

            var index = Alphabet.IndexOf(char.ToUpperInvariant(c));
            if (index < 0)
            {
                return null;
            }

            value = unchecked((value << 5) | index);
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)((value >> (bits - 8)) & 0xff));
                bits -= 8;
            }
        }

        return [.. output];
    }
}

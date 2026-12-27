namespace Veylo.Crypto;

/// <summary>
/// Base64 as upstream reads it: padding required and no white space, which <see cref="Convert.FromBase64String"/>
/// would skip.
/// </summary>
public static class Base64Text
{
    public static byte[]? Decode(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty) return [];
        if (text.Length % 4 != 0 || text.ContainsAny(' ', '\t') || text.ContainsAny('\r', '\n'))
        {
            return null;
        }

        var padding = text[^1] != '=' ? 0 : text[^2] == '=' ? 2 : 1;
        var buffer = new byte[text.Length / 4 * 3 - padding];
        return Convert.TryFromBase64Chars(text, buffer, out var written) && written == buffer.Length ? buffer : null;
    }

    /// <summary>Base64url, with or without padding.</summary>
    public static byte[]? DecodeUrl(string text)
    {
        var standard = text.Replace('-', '+').Replace('_', '/');
        return Decode(standard + new string('=', (4 - standard.Length % 4) % 4));
    }

    public static string EncodeUrl(ReadOnlySpan<byte> data) =>
        Convert.ToBase64String(data).Replace('+', '-').Replace('/', '_').TrimEnd('=');
}

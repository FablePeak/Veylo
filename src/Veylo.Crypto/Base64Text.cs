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
        if (!IsWellFormed(text)) return null;
        var buffer = new byte[DecodedLength(text)];
        return TryDecode(text, buffer, out _) ? buffer : null;
    }

    /// <summary>The same into a buffer of the caller. False also when the buffer is too short.</summary>
    public static bool TryDecode(ReadOnlySpan<char> text, Span<byte> destination, out int written)
    {
        written = 0;
        if (text.IsEmpty) return true;
        return IsWellFormed(text) && DecodedLength(text) is var length && length <= destination.Length
            && Convert.TryFromBase64Chars(text, destination[..length], out written) && written == length;
    }

    static bool IsWellFormed(ReadOnlySpan<char> text) => text.Length % 4 == 0 && !text.ContainsAny(" \t\r\n");

    static int DecodedLength(ReadOnlySpan<char> text) =>
        text.Length / 4 * 3 - (text[^1] != '=' ? 0 : text[^2] == '=' ? 2 : 1);

    /// <summary>Base64url, with or without padding.</summary>
    public static byte[]? DecodeUrl(string text)
    {
        var standard = text.Replace('-', '+').Replace('_', '/');
        return Decode(standard + new string('=', (4 - standard.Length % 4) % 4));
    }

    public static string EncodeUrl(ReadOnlySpan<byte> data) =>
        Convert.ToBase64String(data).Replace('+', '-').Replace('/', '_').TrimEnd('=');
}

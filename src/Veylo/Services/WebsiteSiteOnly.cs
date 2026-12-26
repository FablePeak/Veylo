namespace Veylo.Services;

/// <summary>
/// A website trimmed to the site itself: "https://example.com/login?next=…" becomes "https://example.com". The scheme,
/// host and port stay as written; sign-in details, path, query and fragment go. Only web addresses are changed: app
/// links such as <c>androidapp://</c> are left alone.
/// </summary>
/// <remarks>The text is cut rather than parsed with <see cref="Uri"/>, which rewrites what it reads.</remarks>
public static class WebsiteSiteOnly
{
    /// <returns>The site-only form, or null when there is nothing to remove or this is not a web address.</returns>
    public static string? Trimmed(string text)
    {
        var raw = text.Trim();
        if (raw.Length == 0) return null;

        var scheme = raw.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0 && !raw.AsSpan(0, scheme).Equals("http", StringComparison.OrdinalIgnoreCase)
            && !raw.AsSpan(0, scheme).Equals("https", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var start = scheme < 0 ? 0 : scheme + 3;
        var end = raw.AsSpan(start).IndexOfAny('/', '?', '#');
        end = end < 0 ? raw.Length : start + end;
        var authority = raw[start..end];
        var userInfo = authority.LastIndexOf('@');
        var host = authority[(userInfo + 1)..];
        if (host.Length == 0 || host[0] == ':' || host.Any(char.IsWhiteSpace) || host.Contains('\\')) return null;

        var rest = raw[end..];
        return userInfo < 0 && rest is "" or "/" ? null : raw[..start] + host;
    }

    /// <summary><paramref name="text"/> trimmed to the site, or unchanged when there is nothing to trim.</summary>
    public static string Apply(string text) => Trimmed(text) ?? text;
}

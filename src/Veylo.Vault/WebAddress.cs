using System.Globalization;

namespace Veylo.Vault;

/// <summary>Saved websites as addresses.</summary>
public static class WebAddress
{
    /// <summary>A saved web page as an address, adding https:// to a bare host. Null for anything else.</summary>
    public static Uri? Page(string website) =>
        Uri.TryCreate(WithScheme(website), UriKind.Absolute, out var page) && page.Scheme is "http" or "https" ? page : null;

    /// <summary>
    /// A website as a link. An <c>ssh://</c> one ends up in a terminal and may come from a shared login, so it is
    /// rebuilt from a plain user, host and port; anything ssh or a shell could read as more than that
    /// (<c>-oProxyCommand=…</c>, <c>;</c>) gives null.
    /// </summary>
    public static Uri? Link(string address)
    {
        var text = WithScheme(address.Trim());
        if (!text.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase))
        {
            // Nothing but a web page: another kind of address would start whatever program claims it, and an SSH
            // link that does not begin like one would pass without the check below.
            return Uri.TryCreate(text, UriKind.Absolute, out var link) && link.Scheme is "http" or "https" ? link : null;
        }

        var authority = text[6..];
        if (authority.IndexOfAny(['/', '?', '#']) is var end and >= 0)
        {
            authority = authority[..end];
        }

        string? user = null;
        if (authority.LastIndexOf('@') is var at and >= 0)
        {
            user = Uri.UnescapeDataString(authority[..at]);
            authority = authority[(at + 1)..];
            if (!IsPlain(user, ".-_"))
            {
                return null;
            }
        }

        string host;
        var port = "";
        if (authority.StartsWith('['))
        {
            var close = authority.IndexOf(']', StringComparison.Ordinal);
            if (close < 0)
            {
                return null;
            }

            host = authority[1..close];
            port = authority[(close + 1)..];
        }
        else
        {
            var colon = authority.IndexOf(':', StringComparison.Ordinal);
            host = colon < 0 ? authority : authority[..colon];
            port = colon < 0 ? "" : authority[colon..];
        }

        host = Uri.UnescapeDataString(host);
        if (!IsPlain(host, ".-_:"))
        {
            return null;
        }

        if (port.Length > 0
            && !(port[0] == ':' && int.TryParse(port.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                && number is > 0 and <= 65535))
        {
            return null;
        }

        var rebuilt = "ssh://" + (user is null ? "" : user + "@") + (host.Contains(':') ? $"[{host}]" : host) + port;
        return Uri.TryCreate(rebuilt, UriKind.Absolute, out var ssh) ? ssh : null;
    }

    /// <summary>
    /// The address without what does not name the site: sign-in details, path, query and fragment of a web page. The
    /// scheme (or none), host and port stay as written. Null when there is nothing to remove, or it is not a web page.
    /// </summary>
    public static string? SiteOnly(string address)
    {
        var text = address.Trim();
        if (Page(text) is null)
        {
            return null;
        }

        var start = text.IndexOf("://", StringComparison.Ordinal) is var scheme and >= 0 ? scheme + 3 : 0;
        var end = text.IndexOfAny(['/', '?', '#'], start) is var stop and >= 0 ? stop : text.Length;
        var authority = text[start..end];
        var host = authority[(authority.LastIndexOf('@') + 1)..];
        var extra = text[end..] is not ("" or "/") || host.Length != authority.Length;
        return extra ? text[..start] + host : null;
    }

    /// <summary>Whether the address states its port.</summary>
    internal static bool HasPort(string website)
    {
        var scheme = website.IndexOf("://", StringComparison.Ordinal);
        var authority = website.AsSpan(scheme < 0 ? 0 : scheme + 3);
        if (authority.IndexOfAny(['/', '?', '#']) is var end and >= 0)
        {
            authority = authority[..end];
        }

        authority = authority[(authority.LastIndexOf('@') + 1)..];
        return authority.LastIndexOf(':') > authority.LastIndexOf(']');
    }

    internal static string WithScheme(string website) =>
        website.Contains("://", StringComparison.Ordinal) ? website : "https://" + website;

    private static bool IsPlain(string text, string others) =>
        text.Length > 0 && text[0] != '-' && text.All(c => char.IsAsciiLetterOrDigit(c) || others.Contains(c));
}

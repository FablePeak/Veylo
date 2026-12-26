namespace Veylo.Services;

/// <summary>The name and website of a new login, from the page open in a browser.</summary>
public sealed record BrowserLoginPrefill(string Name, string Uri)
{
    public static BrowserLoginPrefill? From(bool isBrowser, string? host, Uri? page)
    {
        if (!isBrowser || string.IsNullOrEmpty(host)) return null;
        var name = host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
        return new BrowserLoginPrefill(name, page?.AbsoluteUri ?? "https://" + host);
    }
}

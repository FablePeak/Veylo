namespace Veylo.Services;

/// <summary>Reads which page a browser window has open. Only asked when the user turned that on.</summary>
public interface IOpenPageReader
{
    /// <returns>Null for a window that is not a supported browser, or that shows no web page.</returns>
    Uri? Read(nint window);
}

public static class OpenPage
{
    /// <summary>
    /// The page behind what an address bar shows. Browsers leave "https://" out there. Only web pages count: an
    /// internal page, a file or a half-typed search gives null.
    /// </summary>
    public static Uri? FromAddressBar(string? shown)
    {
        var text = shown?.Trim() ?? "";
        if (text.Length == 0 || text.Contains(' ')) return null;
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var page)) return null;
        if (page.Scheme != Uri.UriSchemeHttps && page.Scheme != Uri.UriSchemeHttp) return null;
        return page.Host.Contains('.') || page.Host == "localhost" || page.HostNameType == UriHostNameType.IPv6 ? page : null;
    }
}

using System.Net;
using System.Net.Sockets;

namespace Veylo.Vault;

/// <summary>Server addresses as a person types them, and which of them may use plain HTTP.</summary>
public static class ServerAddress
{
    private static readonly string[] LocalSuffixes = [".local", ".lan", ".home.arpa", ".internal"];

    /// <summary>
    /// An http or https URL from what was typed, or null. Without a scheme it means https.
    /// </summary>
    public static Uri? Parse(string text)
    {
        var trimmed = text.Trim().TrimEnd('/');
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            // A half-typed scheme ("https:/") is not a host called "https".
            if (trimmed.StartsWith("http:", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("https:", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            trimmed = "https://" + trimmed;
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var url) && IsWeb(url) && url.Host.Length > 0 ? url : null;
    }

    internal static bool IsWeb(Uri url) => url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps;

    /// <summary>
    /// True when the URL is plain <c>http</c> to a host outside the local network. Such a server is refused.
    /// Local means: localhost, a name without a dot, <c>.local</c>, <c>.lan</c>, <c>.home.arpa</c>, <c>.internal</c>,
    /// and private, loopback and link-local addresses.
    /// </summary>
    public static bool IsPublicPlainHttp(Uri url)
    {
        if (url.Scheme != Uri.UriSchemeHttp)
        {
            return false;
        }

        var host = url.IdnHost.ToLowerInvariant();
        if (url.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 && IPAddress.TryParse(host, out var address))
        {
            return !IsLocal(address);
        }

        host = host.TrimEnd('.');
        return !(host == "localhost" || !host.Contains('.') || LocalSuffixes.Any(suffix => host.EndsWith(suffix, StringComparison.Ordinal)));
    }

    private static bool IsLocal(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal;
        }

        var bytes = address.GetAddressBytes();
        return (bytes[0], bytes[1]) switch
        {
            (10, _) or (127, _) or (192, 168) or (169, 254) => true,
            (172, >= 16 and <= 31) => true,
            _ => false,
        };
    }
}

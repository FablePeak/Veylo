using System.Text;

namespace Veylo.Vault;

/// <summary>An extra HTTP header sent with every request, such as a Cloudflare Access service token.</summary>
public sealed record CustomHeader(string Name, string Value)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Name)).Append(" = ").Append(Name);
        return true;
    }
}

/// <summary>
/// How to reach servers: trusted CAs, extra headers and the device id. Keeping them on this computer is part of the
/// storage phase; here they are only values.
/// </summary>
public static class Connection
{
    private const string TokenSymbols = "!#$%&'*+-.^_`|~";

    /// <summary>A new identifier for this computer. It is created once and kept.</summary>
    public static string NewDeviceIdentifier() => Guid.NewGuid().ToString("D");

    /// <summary>The headers to send: names trimmed, blank ones dropped, the last one of a name wins.</summary>
    public static IReadOnlyDictionary<string, string> Headers(IEnumerable<CustomHeader> headers)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in headers)
        {
            var name = header.Name.Trim();
            if (name.Length > 0)
            {
                result[name] = header.Value;
            }
        }

        return result;
    }

    /// <summary>A name that is an HTTP token, and a value without line breaks or NUL.</summary>
    public static bool IsValidHeader(string name, string value) =>
        name.Length > 0
        && name.All(character => char.IsAsciiLetterOrDigit(character) || TokenSymbols.Contains(character))
        && value.AsSpan().IndexOfAny('\r', '\n', '\0') < 0;

    /// <summary>A client for <paramref name="environment"/> with the user's extra headers and trusted CAs applied.</summary>
    public static VaultClient MakeClient(
        ServerEnvironment environment,
        string deviceIdentifier,
        IEnumerable<CustomHeader>? headers = null,
        IEnumerable<byte[]>? trustedCertificates = null)
    {
        return new VaultClient(environment, deviceIdentifier, Headers(headers ?? []),
            trust: new ServerTrust(trustedCertificates ?? []));
    }
}

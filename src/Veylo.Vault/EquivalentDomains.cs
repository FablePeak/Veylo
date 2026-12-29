using System.Text.RegularExpressions;

namespace Veylo.Vault;

/// <summary>
/// Sites that share sign-ins: the server's equivalent domains (the user's, and Bitwarden's built-in list unless a group
/// is turned off). A sign-in saved for google.com also fills on youtube.com.
/// </summary>
public sealed class EquivalentDomains
{
    /// <summary>How long one saved regular expression may run against one address.</summary>
    private static readonly TimeSpan s_patternLimit = TimeSpan.FromMilliseconds(100);

    public EquivalentDomains(IEnumerable<IReadOnlyList<string>> groups) => Groups =
    [
        .. groups.Select(group => (IReadOnlySet<string>)group.Select(host => host.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal))
            .Where(group => group.Count > 1),
    ];

    public static EquivalentDomains None { get; } = new([]);

    /// <summary>Each group's domains, lowercased.</summary>
    public IReadOnlyList<IReadOnlySet<string>> Groups { get; }

    public static EquivalentDomains From(DomainRules? rules) => rules is null
        ? None
        : new(rules.Custom.Concat(rules.BuiltIn.Where(group => !group.Excluded).Select(group => group.Domains)));

    /// <summary>Whether <paramref name="host"/> is <paramref name="domain"/> or a subdomain of it.</summary>
    public static bool Within(string host, string domain) =>
        host == domain || (host.EndsWith(domain, StringComparison.Ordinal) && host[^(domain.Length + 1)] == '.');

    /// <summary>
    /// Whether <paramref name="host"/> belongs to the owner of <paramref name="domain"/>. Being a subdomain is not enough:
    /// anyone can register a name under duckdns.org or github.io.
    /// </summary>
    private static bool Covers(string domain, string host) =>
        host == domain
        || (Within(host, domain)
            && (domain == "localhost" || (PublicSuffix.BaseDomain(domain) is { } owner && PublicSuffix.BaseDomain(host) == owner)));

    /// <summary>Every domain that shares sign-ins with <paramref name="host"/>, including the one it falls under.</summary>
    public IReadOnlySet<string> Related(string host)
    {
        var lower = host.ToLowerInvariant();
        return Groups.Where(group => group.Any(domain => Covers(domain, lower)))
            .SelectMany(group => group)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Whether a sign-in saved for <paramref name="itemHost"/> belongs on <paramref name="site"/>: the same site or a
    /// subdomain of the same owner either way, or two domains of one group.
    /// </summary>
    public bool Matches(string itemHost, string site)
    {
        var a = itemHost.ToLowerInvariant();
        var b = site.ToLowerInvariant();
        return Covers(b, a) || Covers(a, b)
            || Groups.Any(group => group.Any(domain => Covers(domain, a)) && group.Any(domain => Covers(domain, b)));
    }

    public bool Matches(VaultItem item, string site, Uri? page = null) => Matcher(site, page)(item);

    /// <summary>
    /// Which items belong on <paramref name="site"/>, by each website's match detection. The default takes the same
    /// base domain and the sites that share sign-ins (one step only). <paramref name="page"/> is the full address when
    /// the caller knows it; without it, Starts with and Exact compare the host, and a regular expression matches
    /// nothing.
    /// </summary>
    public Func<VaultItem, bool> Matcher(string site, Uri? page = null)
    {
        var b = site.ToLowerInvariant();
        var related = Related(b);
        var baseDomain = PublicSuffix.BaseDomain(b);

        bool DomainMatches(string a) =>
            Covers(b, a) || Covers(a, b) || related.Any(domain => Covers(domain, a))
            || (baseDomain is not null && Within(a, baseDomain) && PublicSuffix.BaseDomain(a) == baseDomain);

        return item =>
        {
            if (item.UriMatches.Count == 0)
            {
                return item.Hosts.Any(DomainMatches);
            }

            return item.Websites.Any(website =>
            {
                var match = item.UriMatches.GetValueOrDefault(website, UriMatch.Domain);
                if (match == UriMatch.Never)
                {
                    return false;
                }

                if (match == UriMatch.RegularExpression)
                {
                    return page is not null && MatchesPattern(website, page.AbsoluteUri);
                }

                if (WebAddress.Page(website) is not { } saved)
                {
                    return false;
                }

                var host = saved.Host.ToLowerInvariant();
                if (match == UriMatch.Domain)
                {
                    return DomainMatches(host);
                }

                if (host != b)
                {
                    return false;
                }

                if (page is null)
                {
                    return true;
                }

                return match switch
                {
                    UriMatch.Host => saved.Port == page.Port || (!website.Contains("://", StringComparison.Ordinal) && !WebAddress.HasPort(website)),
                    // As written: the address type would add a "/" after the host.
                    UriMatch.StartsWith => page.AbsoluteUri.StartsWith(WebAddress.WithScheme(website), StringComparison.Ordinal),
                    // The address type writes https://example.com as https://example.com/, as browsers report it.
                    _ => saved.AbsoluteUri == page.AbsoluteUri,
                };
            });
        };
    }

    /// <summary>A broken expression, or one that runs too long, matches nothing.</summary>
    private static bool MatchesPattern(string pattern, string address)
    {
        try
        {
            return Regex.IsMatch(address, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, s_patternLimit);
        }
        catch (Exception error) when (error is ArgumentException or RegexMatchTimeoutException)
        {
            return false;
        }
    }
}

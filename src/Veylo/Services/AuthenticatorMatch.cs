using Veylo.Search;
using Veylo.Vault;

namespace Veylo.Services;

/// <summary>Which logins an account of an authenticator app may belong to.</summary>
public static class AuthenticatorMatch
{
    /// <summary>The most logins that are offered for one account.</summary>
    public const int Most = 20;

    /// <summary>
    /// The logins with the account's site or its user name, the likeliest first. <c>Sure</c> is the one login that has
    /// both, when there is only one.
    /// </summary>
    public static (IReadOnlyList<VaultItem> Candidates, VaultItem? Sure) Find(AuthenticatorAccount account, IEnumerable<VaultItem> logins)
    {
        var site = Key(account.Issuer);
        var name = account.Name.Trim();
        List<(VaultItem Item, int Score)> found = [];
        foreach (var login in logins)
        {
            var score = (site.Length > 0 ? SiteScore(site, login) : 0)
                + (name.Length > 0 && string.Equals(login.Username?.Trim(), name, StringComparison.OrdinalIgnoreCase) ? 2 : 0);
            if (score > 0) found.Add((login, score));
        }

        var both = found.Where(candidate => candidate.Score == 5).ToList();
        return (
            [.. found.OrderByDescending(candidate => candidate.Score)
                .ThenBy(candidate => candidate.Item.Name, StringComparer.OrdinalIgnoreCase)
                .Take(Most).Select(candidate => candidate.Item)],
            both is [var only] ? only.Item : null);
    }

    // 3 for the same site, 1 for a name that only starts like it: "Example" and "Example (work)".
    static int SiteScore(string site, VaultItem login)
    {
        var name = Key(login.Name);
        if (name == site) return 3;
        foreach (var website in login.Websites)
        {
            if (VaultImport.Host(website) is not { } host) continue;
            var domain = PublicSuffix.BaseDomain(host) ?? host;
            if (Key(domain) == site || Key(domain.Split('.')[0]) == site) return 3;
        }

        return site.Length > 2 && name.StartsWith(site, StringComparison.Ordinal) ? 1 : 0;
    }

    /// <summary>Letters and digits only, without case and accents.</summary>
    static string Key(string text) => string.Concat(TextFold.Fold(text).Where(char.IsLetterOrDigit));
}

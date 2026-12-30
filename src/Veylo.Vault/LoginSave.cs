using System.Globalization;
using System.Text;

namespace Veylo.Vault;

/// <summary>What a login submitted in the browser means for the vault.</summary>
public closed record LoginSaveDecision
{
    /// <summary>Already in the vault as typed.</summary>
    public sealed record Unchanged : LoginSaveDecision;

    /// <summary>
    /// Not worth asking: no username on a site that already has logins, so it is most likely a "confirm your password"
    /// step, and there is no telling which login it belongs to.
    /// </summary>
    public sealed record Ignore : LoginSaveDecision;

    public sealed record Add : LoginSaveDecision;

    /// <summary>One login can be updated on a plain yes. With several, the user says which.</summary>
    public sealed record Update(IReadOnlyList<LoginUpdateTarget> Targets) : LoginSaveDecision
    {
        public bool Equals(Update? other) => other is not null && Targets.SequenceEqual(other.Targets);

        public override int GetHashCode() => Targets.Count == 0 ? 0 : Targets[0].GetHashCode();
    }

    internal static LoginSaveDecision For(IReadOnlyList<VaultItem> logins) =>
        logins.Count == 0 ? new Add() : new Update([.. logins.Select(LoginUpdateTarget.Of)]);
}

/// <summary>
/// A login that a submitted one may replace, as it was then. Ids alone are not enough: two servers, or a shared
/// organization in two accounts, can have the same one. It has no password, and it prints only its id.
/// </summary>
public sealed record LoginUpdateTarget(
    string AccountId, string ItemId, string Name, DateTimeOffset? Revised, string? Username)
{
    public static LoginUpdateTarget Of(VaultItem item) =>
        new(item.AccountId, item.Id, item.Name, item.Revised, item.Username);

    /// <summary>False once the login was changed, deleted or archived: it may no longer be the one that was meant.</summary>
    public bool Matches(VaultItem item) => LoginSaveRules.IsLive(item) && this == Of(item);

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(ItemId)).Append(" = ").Append(ItemId);
        return true;
    }
}

/// <summary>The rules behind what the browser offers: which logins belong to a site, and Save or Update.</summary>
public static class LoginSaveRules
{
    /// <summary>Logins for <paramref name="host"/>, by each website's match detection.</summary>
    /// <param name="equivalents">Sites that share sign-ins, so a google.com login also belongs on youtube.com.</param>
    public static IReadOnlyList<VaultItem> Logins(
        string host, Uri? page, IEnumerable<VaultItem> items, EquivalentDomains? equivalents = null)
    {
        if (host.Length == 0) return [];
        var matches = (equivalents ?? EquivalentDomains.None).Matcher(host, page);
        return
        [
            .. items.Where(item => IsLive(item) && (item.Password is not null || item.SignInWith() is not null)
                && matches(item)),
        ];
    }

    /// <summary>
    /// What the browser's search finds: every login by name, username or website, whatever site it is for. Names that
    /// start with the text come first.
    /// </summary>
    public static IReadOnlyList<VaultItem> Search(
        string text, bool withCode, IEnumerable<VaultItem> items, int limit = 20)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];

        var compare = CultureInfo.CurrentCulture.CompareInfo;
        const CompareOptions Loosely = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        return
        [
            .. items.Where(item => IsLive(item) && (withCode ? item.Totp is not null : item.Password is not null))
                .Where(item => words.All(word =>
                    item.Websites.Prepend(item.Username ?? "").Prepend(item.Name)
                        .Any(value => compare.IndexOf(value, word, Loosely) >= 0)))
                .OrderByDescending(item => compare.IsPrefix(item.Name, words[0], Loosely))
                .ThenBy(item => item.Name, VaultOrder.Names)
                .Take(limit),
        ];
    }

    /// <summary>
    /// What a submitted login means for the vault. <paramref name="currentPassword"/> is the old password on a
    /// change-password form (current, new, confirm). Those forms rarely show a username, so the old password is what
    /// names the login.
    /// </summary>
    public static LoginSaveDecision Decide(
        string host, string username, string password, string? currentPassword, IEnumerable<VaultItem> items)
    {
        // A "Sign in with" login has no password to compare or replace: a typed password is a separate login.
        var logins = Logins(host, page: null, items).Where(item => item.Password is not null).ToList();
        // Another subdomain's login was offered here too, so submitting it as saved is nothing new. It is never the one
        // to update: two subdomains can have separate accounts under one username.
        if (username.Length > 0 && logins.Exists(item => item.Password == password && SameName(item, username)))
        {
            return new LoginSaveDecision.Unchanged();
        }

        var site = logins.Where(item => item.Hosts.Any(saved => EquivalentDomains.None.Matches(saved, host))).ToList();
        bool SameUser(VaultItem item) => username.Length == 0 || SameName(item, username);
        var changing = currentPassword is { Length: > 0 } old && old != password;
        if (changing)
        {
            var owners = site.FindAll(item => item.Password == currentPassword && SameUser(item));
            if (owners.Count > 0) return LoginSaveDecision.For(owners);
        }

        if (username.Length == 0)
        {
            if (site.Exists(item => item.Password == password)) return new LoginSaveDecision.Unchanged();
            // A password change on a site with one login is that login's, even when the old password saved here was
            // already out of date.
            if (changing && site.Count == 1) return LoginSaveDecision.For(site);
            return site.Count == 0 ? new LoginSaveDecision.Add() : new LoginSaveDecision.Ignore();
        }

        return LoginSaveDecision.For(site.FindAll(SameUser));
    }

    /// <summary>
    /// What a "Sign in with" on the site means for the vault: already remembered (the same provider, and the same
    /// account when the page showed one), or new. The only change to a saved login: an email for one saved without it,
    /// so that the same account is not saved twice.
    /// </summary>
    public static LoginSaveDecision Decide(
        string host, string username, SignInProvider provider, IEnumerable<VaultItem> items)
    {
        var known = Logins(host, page: null, items).Where(item => item.SignInWith() == provider).ToList();
        if (known.Exists(item => username.Length == 0 || SameName(item, username)))
        {
            return new LoginSaveDecision.Unchanged();
        }

        return LoginSaveDecision.For(known.FindAll(item => string.IsNullOrEmpty(item.Username)));
    }

    internal static bool IsLive(VaultItem item) => item is { IsDeleted: false, IsArchived: false, Kind: ItemKind.Login };

    private static bool SameName(VaultItem item, string username) =>
        (item.Username ?? "").Equals(username, StringComparison.OrdinalIgnoreCase);
}

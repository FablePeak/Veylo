using System.Globalization;
using System.Text;

namespace Veylo.Vault;

/// <summary>What Watchtower says about an item, in the order of the page.</summary>
public enum WatchtowerIssue
{
    Breached,
    Reused,
    Weak,
    Insecure,
    TwoFactor,
    CardExpiring,
    Duplicate,
    OldPassword,
}

/// <summary>
/// Logins of one account that share a password, known by their lowest item id. The password itself stays out of it.
/// </summary>
public sealed record ReuseGroup(string Id, IReadOnlyList<VaultItem> Items);

/// <summary>Password health checks made on this computer. Breach counts come from <see cref="PwnedPasswords"/>.</summary>
public static class Watchtower
{
    /// <summary>A password unchanged for this many years is worth a word.</summary>
    public const int OldPasswordYears = 3;

    /// <summary>So is a card that expires within this many days.</summary>
    public const int ExpiringDays = 60;

    /// <summary>Advice, not a problem: it does not count against the score.</summary>
    public static bool IsAdvisory(this WatchtowerIssue issue) => issue >= WatchtowerIssue.TwoFactor;

    /// <summary>Under 10 characters, or under 14 with fewer than 3 kinds of character.</summary>
    public static bool IsWeak(string password)
    {
        // Stop at the threshold. StringInfo.LengthInTextElements builds an index for
        // the whole string, even for passwords far longer than fourteen characters.
        if (password.Length < 10) return true;
        var remaining = password.AsSpan();
        var length = 0;
        while (!remaining.IsEmpty)
        {
            if (++length == 14) return false;
            remaining = remaining[StringInfo.GetNextTextElementLength(remaining)..];
        }
        if (length < 10) return true;

        bool lower = false, upper = false, number = false, other = false;
        foreach (var rune in password.EnumerateRunes())
        {
            lower |= Rune.IsLower(rune);
            upper |= Rune.IsUpper(rune);
            number |= Rune.IsNumber(rune);
            other |= !Rune.IsLetter(rune) && !Rune.IsNumber(rune);
        }

        return (lower ? 1 : 0) + (upper ? 1 : 0) + (number ? 1 : 0) + (other ? 1 : 0) < 3;
    }

    /// <summary>A plain <c>http</c> website on a public host; an address of the local network is fine.</summary>
    public static bool IsInsecure(string website) =>
        website.AsSpan().TrimStart().StartsWith("http:", StringComparison.OrdinalIgnoreCase)
        && Uri.TryCreate(website.Trim(), UriKind.Absolute, out var url) && ServerAddress.IsPublicPlainHttp(url);

    internal static bool HasInsecureWebsite(VaultItem item)
    {
        var sites = item.Websites;
        for (var i = 0; i < sites.Count; i++)
        {
            if (IsInsecure(sites[i])) return true;
        }
        return false;
    }

    /// <summary>
    /// When the current password was set: the server's record, else when the one before it was replaced, else when
    /// the item was made.
    /// </summary>
    public static DateTimeOffset? PasswordSince(VaultItem item) =>
        item.Password is null
            ? null
            : item.PasswordRevised ?? item.PasswordHistory.Max(past => past.Date) ?? item.Created;

    /// <summary>The first moment a card no longer works: the start of the month after its expiry month.</summary>
    public static DateTimeOffset? CardExpiry(VaultItem item)
    {
        if (item.Kind != ItemKind.Card
            || Number(item, "expMonth") is not (>= 1 and <= 12 and var month)
            || Number(item, "expYear") is not (>= 0 and <= 9000 and var year))
        {
            return null;
        }

        if (year < 100) year += 2000;
        var first = new DateTime(year, month, 1).AddMonths(1);
        return new DateTimeOffset(first, TimeZoneInfo.Local.GetUtcOffset(first));
    }

    private static int? Number(VaultItem item, string name) =>
        item.Properties.TryGetValue(name, out var text)
        && int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    /// <summary>The setup guide for a host, or for the domain it falls under.</summary>
    public static Uri? Guide(string host, IReadOnlyDictionary<string, Uri> sites)
    {
        for (var domain = host.ToLowerInvariant(); domain.Contains('.'); domain = domain[(domain.IndexOf('.') + 1)..])
        {
            if (sites.TryGetValue(domain, out var guide)) return guide;
        }

        return null;
    }

    /// <summary>
    /// The worst thing to say about a login's password, or null. A breach is only known once a check has run.
    /// </summary>
    /// <param name="breaches">How often each password was seen in breaches.</param>
    public static WatchtowerIssue? PasswordIssue(VaultItem item, IReadOnlyDictionary<string, int>? breaches)
    {
        if (item.Kind != ItemKind.Login || item.IsDeleted || item.Password is not { Length: > 0 } password) return null;
        if (Exposure(password, breaches) > 0) return WatchtowerIssue.Breached;
        if (item.ReuseCount > 0) return WatchtowerIssue.Reused;
        if (IsWeak(password)) return WatchtowerIssue.Weak;
        return HasInsecureWebsite(item) ? WatchtowerIssue.Insecure : null;
    }

    public static int Exposure(string? password, IReadOnlyDictionary<string, int>? breaches) =>
        password is null || breaches is null ? 0 : breaches.GetValueOrDefault(password);
}

/// <summary>The findings over a set of items.</summary>
public sealed class WatchtowerReport
{
    private static readonly IReadOnlyList<VaultItem> s_none = [];

    private readonly Dictionary<WatchtowerIssue, IReadOnlyList<VaultItem>> _issues = [];

    private WatchtowerReport()
    {
    }

    /// <summary>The logins with a password that are not in the trash: what the score is about.</summary>
    public IReadOnlyList<VaultItem> Logins { get; private set; } = [];

    /// <summary>The logins that share a password, biggest group first.</summary>
    public IReadOnlyList<ReuseGroup> ReuseGroups { get; private set; } = [];

    /// <summary>How many logins have at least one problem.</summary>
    public int ProblemCount { get; private set; }

    /// <summary>The share of logins without a problem, 0 to 1.</summary>
    public double Score => Logins.Count == 0 ? 1 : 1 - ((double)ProblemCount / Logins.Count);

    public IReadOnlyList<VaultItem> Items(WatchtowerIssue issue) => _issues.GetValueOrDefault(issue, s_none);

    /// <param name="breaches">How often each password was seen in breaches; null before a check.</param>
    /// <param name="twoFactor">Sites that offer two-step login, by domain, with their setup guide.</param>
    /// <param name="names">How names are ordered.</param>
    public static WatchtowerReport Of(
        IEnumerable<VaultItem> items,
        DateTimeOffset now,
        IReadOnlyDictionary<string, int>? breaches = null,
        IReadOnlyDictionary<string, Uri>? twoFactor = null,
        StringComparer? names = null)
    {
        names ??= StringComparer.CurrentCultureIgnoreCase;
        VaultItem[] all = [.. items.Where(item => !item.IsDeleted)];
        VaultItem[] logins = [.. all.Where(item => item.Kind == ItemKind.Login && item.Password is { Length: > 0 })];
        var report = new WatchtowerReport { Logins = logins };

        report.Add(WatchtowerIssue.Breached, [.. logins.Where(item => Watchtower.Exposure(item.Password, breaches) > 0)]);
        report.Add(WatchtowerIssue.Weak, [.. logins.Where(item => Watchtower.IsWeak(item.Password!))]);
        report.Add(WatchtowerIssue.Insecure, [.. logins.Where(Watchtower.HasInsecureWebsite)]);
        report.Add(WatchtowerIssue.TwoFactor,
        [
            .. logins.Where(item => item.Totp is null && !item.HasPasskey && item.Host is { } host
                && twoFactor is not null && Watchtower.Guide(host, twoFactor) is not null),
        ]);

        var horizon = now.AddDays(Watchtower.ExpiringDays);
        report.Add(WatchtowerIssue.CardExpiring,
        [
            .. all.Where(item => !item.IsArchived && Watchtower.CardExpiry(item) is { } expiry && expiry <= horizon)
                .OrderBy(Watchtower.CardExpiry),
        ]);

        var oldest = now.AddYears(-Watchtower.OldPasswordYears);
        report.Add(WatchtowerIssue.OldPassword,
        [
            .. logins.Where(item => Watchtower.PasswordSince(item) is { } since && since < oldest)
                .OrderBy(Watchtower.PasswordSince),
        ]);

        report.Add(WatchtowerIssue.Duplicate,
        [
            .. Repeated(logins, static item => item.IsArchived ? null : DuplicateKey(item))
                .Select(group => group.OrderByDescending(item => item.Revised).ToArray())
                .OrderBy(group => group[0].Name, names)
                .SelectMany(group => group),
        ]);

        report.ReuseGroups =
        [
            .. Repeated<(string, string)>(logins, static item => (item.AccountId, item.Password!))
                .Where(group => !OnlyCopies(group))
                .Select(group => new ReuseGroup(
                    group.Min(item => item.Id)!, [.. group.OrderBy(item => item.Name, names)]))
                .OrderByDescending(group => group.Items.Count)
                .ThenBy(group => group.Items[0].Name, names),
        ];
        report.Add(WatchtowerIssue.Reused, [.. report.ReuseGroups.SelectMany(group => group.Items)]);

        report.ProblemCount = report._issues
            .Where(issue => !issue.Key.IsAdvisory())
            .SelectMany(issue => issue.Value)
            .Select(item => (item.AccountId, item.Id))
            .Distinct()
            .Count();
        return report;
    }

    private void Add(WatchtowerIssue issue, IReadOnlyList<VaultItem> items)
    {
        if (items.Count > 0) _issues[issue] = items;
    }

    // Most keys occur once. Keep only an index for those, and allocate a group on the
    // second occurrence. Walking the first indices preserves the order of tied groups.
    private static IEnumerable<List<VaultItem>> Repeated<TKey>(VaultItem[] items, Func<VaultItem, TKey?> keyOf)
        where TKey : struct
    {
        Dictionary<TKey, int>? first = null;
        List<VaultItem>?[]? groups = null;
        for (var i = 0; i < items.Length; i++)
        {
            if (keyOf(items[i]) is not { } key) continue;
            first ??= [with(capacity: items.Length)];
            if (first.TryAdd(key, i)) continue;

            var index = first[key];
            groups ??= new List<VaultItem>?[items.Length];
            (groups[index] ??= [items[index]]).Add(items[i]);
        }

        if (groups is null) yield break;
        foreach (var group in groups)
        {
            if (group is not null) yield return group;
        }
    }

    /// <summary>One login saved more than once is not reuse to fix: keep one and trash the rest.</summary>
    private static bool OnlyCopies(List<VaultItem> group)
    {
        if (DuplicateKey(group[0]) is not { } first) return false;
        for (var i = 1; i < group.Count; i++)
        {
            if (DuplicateKey(group[i]) != first) return false;
        }
        return true;
    }

    /// <summary>The same login of one vault: its site (without <c>www.</c>) and username. Null without both.</summary>
    private static (string Owner, string Site, string User)? DuplicateKey(VaultItem item)
    {
        if (item.Host is not { Length: > 0 } host || item.Username is not { Length: > 0 } user) return null;
        var site = host.ToLowerInvariant();
        if (site.StartsWith("www.", StringComparison.Ordinal)) site = site[4..];
        return (item.OrganizationId ?? item.AccountId, site, user.ToLowerInvariant());
    }
}

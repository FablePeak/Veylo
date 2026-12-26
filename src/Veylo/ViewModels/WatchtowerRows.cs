using Veylo.State;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>One row of the Watchtower page. All rows have the same height, so that the list draws only what is seen.</summary>
public closed record WatchtowerRow
{
    private WatchtowerRow(string key) => Key = key;

    /// <summary>Stays the same while the row is about the same thing.</summary>
    public string Key { get; }

    public sealed record Heading(WatchtowerIssue Issue, int Count, string Advice)
        : WatchtowerRow("heading-" + Issue);

    public sealed record Finding(WatchtowerIssue Issue, VaultItem Item, string Detail, Uri? Guide)
        : WatchtowerRow($"{Issue}-{Item.AccountId}-{Item.Id}");

    public sealed record FollowUpHeading() : WatchtowerRow("follow-ups");

    public sealed record FollowUp(VaultItem Item) : WatchtowerRow($"follow-up-{Item.AccountId}-{Item.Id}");

    /// <param name="Chosen">How many of the group are picked to be moved to the trash.</param>
    public sealed record GroupHeading(ReuseGroup Group, bool KeeperChosen, bool Selecting, int Chosen)
        : WatchtowerRow($"group-{Group.Items[0].AccountId}-{Group.Id}");

    public sealed record GroupItem(ReuseGroup Group, VaultItem Item, bool Keeper, bool KeeperChosen, bool Selecting, bool Selected)
        : WatchtowerRow($"reused-{Item.AccountId}-{Item.Id}");

    public sealed record ShowAllGroups(int Count) : WatchtowerRow("all-groups");

    /// <summary>Reused groups shown before "Show all"; a large vault can have dozens.</summary>
    public const int FirstGroups = 8;

    /// <summary>The rows of the page, in the order of the issues.</summary>
    /// <param name="only">The one issue to show, or null for all.</param>
    /// <param name="selecting">The id of the reused group whose logins are being picked.</param>
    public static List<WatchtowerRow> Of(
        WatchtowerReport report,
        AppModel app,
        IReadOnlyList<VaultItem> items,
        WatchtowerIssue? only,
        bool allGroups,
        string? selecting,
        IReadOnlySet<(string AccountId, string Id)> selected)
    {
        var text = app.Text;
        var rows = new List<WatchtowerRow>();
        foreach (var issue in Enum.GetValues<WatchtowerIssue>())
        {
            if (only is { } one && issue != one) continue;
            if (issue == WatchtowerIssue.Reused)
            {
                Reused();
                continue;
            }

            var found = report.Items(issue);
            if (found.Count == 0) continue;
            rows.Add(new Heading(issue, found.Count, text.IssueAdvice(issue)));
            rows.AddRange(found.Select(item => new Finding(
                issue, item, Describe(issue, item, app),
                issue == WatchtowerIssue.TwoFactor ? Watchtower.Guide(item.Host!, app.TwoFactorSites) : null)));
        }

        return rows;

        void Reused()
        {
            // Logins given a new password from here that have left their group: their site still has the old one.
            var reused = report.Items(WatchtowerIssue.Reused).Select(item => (item.AccountId, item.Id)).ToHashSet();
            var live = items.Where(item => !item.IsDeleted).ToDictionary(item => (item.AccountId, item.Id));
            var pending = app.ReuseFollowUps
                .Where(id => !reused.Contains(id) && live.ContainsKey(id))
                .Select(id => live[id])
                .ToList();
            if (report.ReuseGroups.Count == 0 && pending.Count == 0) return;

            rows.Add(new Heading(
                WatchtowerIssue.Reused,
                reused.Count,
                reused.Count == 0 ? text.NoReusedLeft : text.IssueAdvice(WatchtowerIssue.Reused)));
            if (pending.Count > 0)
            {
                rows.Add(new FollowUpHeading());
                rows.AddRange(pending.Select(item => new FollowUp(item)));
            }

            foreach (var group in report.ReuseGroups.Take(allGroups ? int.MaxValue : FirstGroups))
            {
                var keeper = group.Items.FirstOrDefault(item => app.ReuseKeepers.Contains((item.AccountId, item.Id)));
                var picking = selecting == group.Id;
                rows.Add(new GroupHeading(
                    group, keeper is not null, picking,
                    picking ? group.Items.Count(item => selected.Contains((item.AccountId, item.Id))) : 0));
                rows.AddRange(group.Items.Select(item => new GroupItem(
                    group, item, ReferenceEquals(item, keeper), keeper is not null, picking,
                    picking && selected.Contains((item.AccountId, item.Id)))));
            }

            if (!allGroups && report.ReuseGroups.Count > FirstGroups) rows.Add(new ShowAllGroups(report.ReuseGroups.Count));
        }
    }

    /// <summary>What is said under a login's name. Never its password.</summary>
    static string Describe(WatchtowerIssue issue, VaultItem item, AppModel app)
    {
        var text = app.Text;
        return issue switch
        {
            WatchtowerIssue.Breached => Join(item.Username, text.SeenTimes(Watchtower.Exposure(item.Password, app.Breaches))),
            WatchtowerIssue.Insecure => item.Websites.FirstOrDefault(Watchtower.IsInsecure) ?? "",
            WatchtowerIssue.CardExpiring => Join(item.Username, Expiry(item, app)),
            WatchtowerIssue.Duplicate => Join(
                item.Username, item.Host, item.Revised is { } revised ? text.EditedOn(Day(revised, text)) : null),
            WatchtowerIssue.OldPassword => Join(
                item.Host, Watchtower.PasswordSince(item) is { } since ? text.PasswordSet(Day(since, text)) : null),
            _ => Join(item.Username, item.Host),
        };
    }

    static string Expiry(VaultItem item, AppModel app)
    {
        if (Watchtower.CardExpiry(item) is not { } expiry) return "";
        // The card works through the month before the moment it stops.
        var month = expiry.AddDays(-1).ToString("MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        return expiry <= app.Services.Time.GetUtcNow() ? app.Text.CardExpired(month) : app.Text.CardExpires(month);
    }

    static string Day(DateTimeOffset date, AppText text) => date.ToLocalTime().ToString("d", text.Culture);

    public static string Join(params ReadOnlySpan<string?> parts)
    {
        var shown = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            if (!string.IsNullOrEmpty(part)) shown.Add(part);
        }

        return string.Join(" · ", shown);
    }
}

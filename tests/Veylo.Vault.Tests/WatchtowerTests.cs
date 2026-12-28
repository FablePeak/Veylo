namespace Veylo.Vault.Tests;

/// <summary>Every threshold of Watchtower, on both sides of its limit.</summary>
public sealed class WatchtowerTests
{
    private const string Strong = "Vx7!qL2#pZ9@rT4$";

    private static readonly DateTimeOffset s_now = TestCrypto.Now;

    private static VaultItem Login(
        string id, string? password = Strong, string? site = null, string? user = null, string account = "a") => new()
    {
        Id = id,
        AccountId = account,
        Name = id,
        Password = password,
        Username = user,
        Host = site is null ? null : new Uri(site).Host,
        Uri = site,
        Uris = site is null ? [] : [site],
        Created = s_now,
    };

    private static VaultItem Card(string id, int month, int year) => new()
    {
        Id = id,
        Name = id,
        Kind = ItemKind.Card,
        Properties = new Dictionary<string, string> { ["expMonth"] = $"{month}", ["expYear"] = $"{year}" },
    };

    private static string[] Ids(WatchtowerReport report, WatchtowerIssue issue) =>
        [.. report.Items(issue).Select(item => item.Id)];

    [Theory]
    [InlineData("Ab1!Ab1!A", true)] // 9, all four kinds
    [InlineData("Ab1!Ab1!Ab", false)] // 10, four kinds
    [InlineData("abcdefghi1", true)] // 10, two kinds
    [InlineData("Abcdefghi1", false)] // 10, three kinds
    [InlineData("abcdefghij123", true)] // 13, two kinds
    [InlineData("abcdefghij1234", false)] // 14, two kinds
    [InlineData("aaaaaaaaaaaaaa", false)] // 14, one kind
    [InlineData("aaaaaaaaaaaaa\u0301", true)] // 13 with a combining accent
    [InlineData("aaaaaaaaaaaa\r\n", true)] // CRLF counts as one text element
    [InlineData("aaaaaaaaaaaaa🦉", false)]
    [InlineData("", true)]
    public void A_password_is_weak_under_10_characters_or_under_14_with_fewer_than_3_kinds(string password, bool weak) =>
        Assert.Equal(weak, Watchtower.IsWeak(password));

    [Theory]
    [InlineData("http://example.com/login", true)]
    [InlineData("HTTP://Example.COM", true)]
    [InlineData("  Http://example.com/login  ", true)]
    [InlineData("https://example.com", false)]
    [InlineData("example.com", false)]
    [InlineData("ssh://example.com", false)]
    [InlineData("http://localhost:8080", false)]
    [InlineData("http://nas", false)]
    [InlineData("http://printer.local", false)]
    [InlineData("http://router.lan", false)]
    [InlineData("http://box.home.arpa", false)]
    [InlineData("http://ci.internal", false)]
    [InlineData("http://internal.example.com", true)]
    [InlineData("http://10.1.2.3", false)]
    [InlineData("http://127.0.0.1", false)]
    [InlineData("http://192.168.1.1", false)]
    [InlineData("http://192.169.1.1", true)]
    [InlineData("http://169.254.0.9", false)]
    [InlineData("http://172.15.0.1", true)]
    [InlineData("http://172.16.0.1", false)]
    [InlineData("http://172.31.255.1", false)]
    [InlineData("http://172.32.0.1", true)]
    [InlineData("http://8.8.8.8", true)]
    [InlineData("http://[::1]", false)]
    [InlineData("http://[2001:4860:4860::8888]", true)]
    public void Only_plain_http_on_a_public_host_is_insecure(string website, bool insecure) =>
        Assert.Equal(insecure, Watchtower.IsInsecure(website));

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public void A_password_is_old_after_3_years(int days, bool old)
    {
        var item = Login("x") with { PasswordRevised = s_now.AddYears(-3).AddDays(days) };

        Assert.Equal(old, WatchtowerReport.Of([item], s_now).Items(WatchtowerIssue.OldPassword).Count == 1);
    }

    [Fact]
    public void The_age_comes_from_the_password_record_then_its_history_then_the_item()
    {
        var created = s_now.AddYears(-9);
        var item = Login("x") with { Created = created };

        Assert.Equal(created, Watchtower.PasswordSince(item));
        item = item with { PasswordHistory = [new PastPassword("old", s_now.AddYears(-2)), new PastPassword("older", created)] };
        Assert.Equal(s_now.AddYears(-2), Watchtower.PasswordSince(item));
        item = item with { PasswordRevised = s_now };
        Assert.Equal(s_now, Watchtower.PasswordSince(item));
    }

    [Fact]
    public void A_card_is_named_60_days_before_it_stops_working_and_after()
    {
        // The card of 8/2026 works until the end of August.
        var card = Card("c", 8, 2026);
        var stops = Watchtower.CardExpiry(card)!.Value;
        Assert.Equal(new DateTime(2026, 9, 1), stops.DateTime);

        Assert.Single(WatchtowerReport.Of([card], stops.AddDays(-60)).Items(WatchtowerIssue.CardExpiring));
        Assert.Empty(WatchtowerReport.Of([card], stops.AddDays(-60).AddSeconds(-1)).Items(WatchtowerIssue.CardExpiring));
        Assert.Single(WatchtowerReport.Of([card], stops.AddYears(1)).Items(WatchtowerIssue.CardExpiring));
    }

    [Fact]
    public void A_two_digit_year_is_of_this_century_and_nonsense_is_no_date()
    {
        Assert.Equal(2027, Watchtower.CardExpiry(Card("c", 1, 27))!.Value.Year);
        Assert.Null(Watchtower.CardExpiry(Card("c", 13, 2027)));
        Assert.Null(Watchtower.CardExpiry(Card("c", 0, 2027)));
        Assert.Null(Watchtower.CardExpiry(Login("x")));
    }

    [Fact]
    public void Reuse_is_counted_within_one_account()
    {
        var report = WatchtowerReport.Of(
        [
            Login("one", site: "https://one.example"),
            Login("two", site: "https://two.example"),
            Login("elsewhere", site: "https://three.example", account: "b"),
        ], s_now);

        var group = Assert.Single(report.ReuseGroups);
        Assert.Equal(["one", "two"], group.Items.Select(item => item.Id));
        Assert.Equal("one", group.Id);
    }

    [Fact]
    public void Repeated_groups_keep_the_first_occurrence_order_when_names_tie()
    {
        var a = Login("a", site: "https://example.com", user: "alex") with { Name = "Mail" };
        var b = a with { Id = "b", Host = "other.example", Password = "Another!Strong#One9" };
        var rows = new[] { a, b, b with { Id = "c" }, a with { Id = "d" }, a with { Id = "e" } };

        var report = WatchtowerReport.Of(rows, s_now);
        Assert.Equal(["a", "d", "e", "b", "c"], Ids(report, WatchtowerIssue.Duplicate));
        Assert.Empty(report.ReuseGroups);
    }

    [Fact]
    public void Copies_of_one_login_are_duplicates_and_not_reuse()
    {
        var report = WatchtowerReport.Of(
        [
            Login("first", site: "https://www.example.com", user: "Alex"),
            Login("second", site: "https://example.com/login", user: "alex"),
        ], s_now);

        Assert.Empty(report.ReuseGroups);
        Assert.Equal(["first", "second"], Ids(report, WatchtowerIssue.Duplicate).Order());
        Assert.Equal(0, report.ProblemCount);
    }

    [Fact]
    public void Copies_beside_another_site_are_reuse_and_archived_ones_are_no_duplicates()
    {
        var copy = Login("copy", site: "https://example.com", user: "alex");
        var report = WatchtowerReport.Of(
        [
            Login("first", site: "https://example.com", user: "alex"),
            copy with { Archived = s_now },
            Login("other", site: "https://other.example", user: "alex"),
        ], s_now);

        Assert.Equal(3, Assert.Single(report.ReuseGroups).Items.Count);
        Assert.Empty(report.Items(WatchtowerIssue.Duplicate));
    }

    [Fact]
    public void The_score_counts_each_login_with_a_problem_once_and_no_advice()
    {
        var report = WatchtowerReport.Of(
        [
            Login("weak-and-insecure", "abc", "http://example.com"),
            Login("fine", site: "https://fine.example"),
            Login("old", "Another!Strong#One9") with { PasswordRevised = s_now.AddYears(-5) },
            Login("fine-too", "Third!Strong#One99"),
            Login("trashed", "abc") with { IsDeleted = true },
            Login("no-password", password: null),
        ], s_now);

        Assert.Equal(4, report.Logins.Count);
        Assert.Equal(1, report.ProblemCount);
        Assert.Equal(0.75, report.Score);
        Assert.Equal(1, WatchtowerReport.Of([], s_now).Score);
    }

    [Fact]
    public void Two_step_login_is_offered_where_the_site_has_it_and_the_login_has_none()
    {
        var sites = new Dictionary<string, Uri> { ["example.com"] = new("https://example.com/2fa") };
        var with = Login("with", "One!Strong#Secret1", "https://login.example.com");
        var report = WatchtowerReport.Of(
        [
            with,
            Login("has-code", "Two!Strong#Secret2", "https://example.com") with { Totp = Veylo.Crypto.Totp.Parse("JBSWY3DPEHPK3PXP") },
            Login("has-passkey", "Three!Strong#Secret3", "https://example.com") with { HasPasskey = true },
            Login("other", "Four!Strong#Secret4", "https://example.org"),
        ], s_now, twoFactor: sites);

        Assert.Equal(["with"], Ids(report, WatchtowerIssue.TwoFactor));
        Assert.Equal(sites["example.com"], Watchtower.Guide(with.Host!, sites));
        Assert.Null(Watchtower.Guide("com", sites));
        Assert.Null(Watchtower.Guide("notexample.com", sites));
    }

    [Fact]
    public void A_breach_count_flags_every_login_with_that_password_and_counts_as_a_problem()
    {
        var breaches = new Dictionary<string, int> { [Strong] = 3, ["Another!Strong#One9"] = 0 };
        var exposed = Login("exposed");

        var report = WatchtowerReport.Of([exposed, Login("clean", "Another!Strong#One9")], s_now, breaches);

        Assert.Equal(["exposed"], Ids(report, WatchtowerIssue.Breached));
        Assert.Equal(1, report.ProblemCount);
        Assert.Equal(WatchtowerIssue.Breached, Watchtower.PasswordIssue(exposed, breaches));
        Assert.Null(Watchtower.PasswordIssue(exposed, null));
    }

    [Fact]
    public void The_worst_finding_of_a_password_comes_first()
    {
        var item = Login("x", "abc", "http://example.com") with { ReuseCount = 1 };

        Assert.Equal(WatchtowerIssue.Reused, Watchtower.PasswordIssue(item, null));
        Assert.Equal(WatchtowerIssue.Weak, Watchtower.PasswordIssue(item with { ReuseCount = 0 }, null));
        Assert.Equal(WatchtowerIssue.Insecure, Watchtower.PasswordIssue(item with { ReuseCount = 0, Password = Strong }, null));
        Assert.Null(Watchtower.PasswordIssue(item with { IsDeleted = true }, null));
    }
}

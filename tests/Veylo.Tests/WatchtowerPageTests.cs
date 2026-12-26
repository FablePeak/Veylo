using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AwAUI.UI;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.ViewModels;

namespace Veylo.Tests;

/// <summary>The Watchtower page over a sample vault: what it lists, what it asks the network, and the cleanup.</summary>
public sealed class WatchtowerPageTests : IDisposable
{
    const string Shared = "Shared!Passw0rd#22";

    readonly FakeVaultSource _source = new();
    readonly FakeClipboard _clipboard = new();
    readonly TemporaryFolder _folder = new();
    readonly FakeServer _web;
    Func<Received, Reply> _answer;
    TwoFactorDirectory? _sites;
    PageHost? _page;

    public WatchtowerPageTests()
    {
        _answer = Public;
        _web = new(request => _answer(request));
        _source.Add(Login("Forum", "forum", "abc", "https://forum.example.org"));
        _source.Add(Login("Mail", "mail", Shared, "https://mail.example.com"));
        _source.Add(Login("Shop", "shop", Shared, "http://shop.example.net"));
    }

    public void Dispose()
    {
        _page?.Dispose();
        // The page downloads the list in the background; it must not write into the folder while that is removed.
        _sites?.LoadAsync().GetAwaiter().GetResult();
        _folder.Dispose();
    }

    VaultItem Login(string name, string id, string password, string site) => new()
    {
        Id = id,
        AccountId = _source.Account.Id,
        Name = name,
        Username = "alex",
        Password = password,
        Host = new Uri(site).Host,
        Uri = site,
        Uris = [site],
    };

    static string Sha1(string password) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));

    static Reply Public(Received request) =>
        request.Url.Host == "api.2fa.directory"
            ? new Reply(200, """[["Mail",{"domain":"example.com","documentation":"https://example.com/2fa"}]]""")
            : new Reply(200, request.Url.AbsolutePath.EndsWith(Sha1("abc")[..5], StringComparison.Ordinal)
                ? Sha1("abc")[5..] + ":42\r\n"
                : "0000000000000000000000000000000000A:0");

    PageHost Page(bool web = true)
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [_source],
            Time = new FixedTimeProvider(),
            Clipboard = _clipboard,
            SystemCulture = CultureInfo.GetCultureInfo("en-US"),
            Web = web ? _web : null,
            TwoFactor = _sites = web
                ? new TwoFactorDirectory(Path.Combine(_folder.Path, "2fa.json"), _web, new FixedTimeProvider())
                : null,
        });
        app.Start();
        return _page = new PageHost(app);
    }

    static Element SidebarEntry(PageHost page, string start) =>
        page.All().First(e => e.Role == Role.TreeItem && e.TextContent.Trim().StartsWith(start, StringComparison.Ordinal));

    PageHost Watchtower()
    {
        var page = Page();
        page.Click(SidebarEntry(page, "Watchtower"));
        page.WaitFor(() => page.App.TwoFactorSites.Count == 1);
        return page;
    }

    static Element Button(PageHost page, string label) =>
        page.All().First(e => e.GetAttribute("aria-label") as string == label);

    static bool HasButton(PageHost page, string label) =>
        page.All().Any(e => e.GetAttribute("aria-label") as string == label);

    [Fact]
    public void Opening_the_page_asks_only_for_the_2FA_list()
    {
        var page = Page();
        Assert.Empty(_web.Requests);

        page.Click(SidebarEntry(page, "Watchtower"));
        page.WaitFor(() => page.App.TwoFactorSites.Count == 1);

        Assert.Equal(TwoFactorDirectory.Source, Assert.Single(_web.Requests).Url);
        Assert.Contains("Two-step login available (1)", page.Text);
    }

    [Fact]
    public void The_page_lists_the_issues_and_the_score_without_showing_a_password()
    {
        var page = Watchtower();

        Assert.Contains("3 of 3 logins need attention.", page.Text);
        Assert.Equal("0", page.ById("watch-score").TextContent);
        Assert.Contains("Reused passwords (2)", page.Text);
        Assert.Contains("Weak passwords (1)", page.Text);
        Assert.Contains("Unsecured websites (1)", page.Text);
        Assert.DoesNotContain(Shared, page.Text);
        Assert.Equal("Watchtower (3)", SidebarEntry(page, "Watchtower").TextContent.Trim());
    }

    [Fact]
    public void The_breach_check_runs_on_a_click_and_sends_only_hash_prefixes()
    {
        var page = Watchtower();
        _web.Requests.Clear();

        page.Click("check-breaches");
        page.WaitFor(() => page.App.Breaches is not null);

        Assert.Equal(2, _web.Requests.Count);
        Assert.All(_web.Requests, request =>
        {
            Assert.Equal("api.pwnedpasswords.com", request.Url.Host);
            Assert.Matches("^/range/[0-9A-F]{5}$", request.Url.AbsolutePath);
            Assert.Empty(request.Url.Query);
            Assert.Empty(request.Body);
            Assert.Equal("true", request.Header("Add-Padding"));
        });
        Assert.Contains("Exposed in data breaches (1)", page.Text);
        Assert.Contains("Seen 42 times", page.Text);
        Assert.Contains("Checked ", page.ById("breaches-checked").TextContent);
    }

    [Fact]
    public void A_check_that_fails_says_so_and_can_be_run_again()
    {
        var page = Watchtower();
        _answer = _ => new Reply(503);

        page.Click("check-breaches");
        page.WaitFor(() => page.Has("breach-failed"));

        Assert.Null(page.App.Breaches);
        Assert.False(page.IsDisabled("check-breaches"));
        _answer = Public;
        page.Click("check-breaches");
        page.WaitFor(() => page.App.Breaches is not null);
        Assert.False(page.Has("breach-failed"));
    }

    [Fact]
    public void With_sample_data_the_check_is_off_and_nothing_goes_out()
    {
        var page = Page(web: false);

        page.Click(SidebarEntry(page, "Watchtower"));

        Assert.True(page.IsDisabled("check-breaches"));
        Assert.Contains("not available with sample data", page.Text);
        Assert.Empty(_web.Requests);
    }

    [Fact]
    public void Exposed_passwords_count_in_the_weak_search()
    {
        _source.Entries.Clear();
        _source.Add(Login("Strong one", "strong", "Vx7!qL2#pZ9@rT4$", "https://one.example"));
        var page = Page();
        page.Click(SidebarEntry(page, "All items"));
        page.Type("vault-search", "is:weak ");
        Assert.Empty(page.RowNames());

        _answer = request => new Reply(200, Sha1("Vx7!qL2#pZ9@rT4$")[5..] + ":7");
        _ = page.App.CheckBreachesAsync();
        page.WaitFor(() => page.RowNames().Length == 1);

        Assert.Equal(["Strong one"], page.RowNames());
    }

    [Fact]
    public void Reused_passwords_are_cleaned_up_one_by_one()
    {
        var page = Watchtower();
        Assert.False(HasButton(page, "New password: Shop"));

        page.Click(Button(page, "Keep this one: Mail"));

        Assert.Contains("Keeping", page.Text);
        Assert.False(HasButton(page, "Keep this one: Shop"));
        page.Click(Button(page, "New password: Shop"));
        Assert.True(page.Has("generator-panel"));
        page.Click("gen-use");
        page.Click("editor-save");

        var (id, edit) = Assert.Single(_source.Updated);
        Assert.Equal("shop", id);
        Assert.NotEqual(Shared, edit.Password);
        Assert.Contains("Finish on each site", page.Text);
        page.Click(Button(page, "Done: Shop"));
        Assert.DoesNotContain("Finish on each site", page.Text);
    }

    [Fact]
    public void Picked_logins_of_a_group_go_to_the_trash_after_asking_and_never_the_kept_one()
    {
        var page = Watchtower();
        page.Click(Button(page, "Keep this one: Mail"));
        page.Click(Button(page, "Select: Mail"));
        Assert.True(page.IsDisabled("trash-selected"));
        Assert.True(Button(page, "Mail").IsDisabled);

        page.Click(Button(page, "Shop"));
        page.Click("trash-selected");
        Assert.Contains("Move 1 item to Trash?", page.Text);
        Assert.DoesNotContain("trash shop", _source.Calls);
        page.Click("dialog-ok");

        Assert.Contains("trash shop", _source.Calls);
    }

    [Fact]
    public void An_archived_login_is_marked_and_a_user_name_can_be_copied()
    {
        _source.Entries[2] = _source.Entries[2] with { Archived = TestCrypto.Now };
        var page = Watchtower();

        Assert.Contains("alex · shop.example.net · Archived", page.Text);
        page.Click(Button(page, "Copy user name: Mail"));

        page.WaitFor(() => page.Text.Contains("Copied: User name"));
        Assert.Equal("alex", _clipboard.Text);
    }

    [Fact]
    public void A_protected_login_asks_for_the_master_password_before_its_editor()
    {
        _source.Entries.Clear();
        _source.Add(Login("Bank", "bank", "abc", "https://bank.example") with { Reprompt = true });
        var page = Watchtower();

        page.Click(Button(page, "Edit: Bank"));

        Assert.False(page.Has("editor-name"));
        Assert.True(page.Has("dialog-password"));
    }

    [Fact]
    public void Changing_on_the_site_opens_the_well_known_address_and_sends_nothing_itself()
    {
        var page = Watchtower();
        _web.Requests.Clear();

        page.Click(Button(page, "Change on site: Forum"));

        Assert.Equal("https://forum.example.org/.well-known/change-password",
            Assert.Single(page.Platform.HeadlessLauncher.LaunchUriCalls).AbsoluteUri);
        Assert.Empty(_web.Requests);
    }

    [Fact]
    public void An_item_leads_to_its_issue_and_the_page_back_to_the_item()
    {
        var page = Page();
        page.Click(SidebarEntry(page, "All items"));
        page.Select("Forum");
        Assert.Equal("Weak password", page.ById("password-finding").TextContent);

        page.Click("show-in-watchtower");

        Assert.Contains("Weak passwords (1)", page.Text);
        Assert.DoesNotContain("Unsecured websites", page.Text);
        Assert.Equal("true", SidebarEntry(page, "Watchtower").GetAttribute("aria-selected"));
        page.Click(Button(page, "Show item: Forum"));
        Assert.Equal(["Forum"], page.RowNames().Where(name => name == "Forum"));
        Assert.True(page.Has("detail"));
    }

    [Fact]
    public void The_palette_opens_the_page()
    {
        var page = Page();
        var palette = new PaletteViewModel(page.App) { Query = "watchtower" };

        palette.Entries.OfType<PaletteEntry.Command>().First(e => e.Value.Id == "watchtower").Value.Run();
        page.Settle();

        Assert.True(page.Has("watchtower"));
        // The download writes its file on another thread; the folder can go once it is done.
        page.WaitFor(() => page.App.TwoFactorSites.Count == 1);
    }
}

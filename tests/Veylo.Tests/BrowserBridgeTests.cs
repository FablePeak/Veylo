using System.Text;
using Veylo.Bridge;
using Veylo.Browser;
using Veylo.Crypto;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

/// <summary>The rules of the browser connection, one test each.</summary>
public sealed class BrowserBridgeTests : IAsyncDisposable
{
    const string Chrome = @"C:\Browsers\chrome.exe";
    const string Firefox = @"C:\Browsers\firefox.exe";
    const string Secret = "JBSWY3DPEHPK3PXP";

    readonly ManualTime _clock = new();
    readonly FakeVaultSource _source = new();
    readonly FakeClipboard _clipboard = new();
    readonly AppModel _app;
    readonly List<BrowserApproval> _asked = [];
    bool _allow = true;
    int _shown;

    public BrowserBridgeTests()
    {
        _source.Add(Login("a", "Example", "made-up-one", "https://example.com") with { Totp = Totp.Parse(Secret) });
        _app = Model(_source);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    AppModel Model(params FakeVaultSource[] sources)
    {
        var app = new AppModel(new AppServices
        {
            Time = _clock,
            DemoSources = sources,
            Clipboard = _clipboard,
            ProgramName = path => path == Chrome ? "Google Chrome" : null,
        });
        app.Start();
        app.SetBrowserEnabled(true);
        app.SetClipboardSeconds(0);
        app.ShowRequested += () => _shown++;
        app.ApprovalChanged += () =>
        {
            if (app.Approval is not { } approval || _asked.Contains(approval)) return;
            _asked.Add(approval);
            if (_allow) approval.Allow();
            else approval.Deny();
        };
        return app;
    }

    static VaultItem Login(string id, string name, string password, string site, string user = "me@example.com") => new()
    {
        Id = id,
        AccountId = "one",
        Name = name,
        Username = user,
        Password = password,
        Uris = [site],
    };

    Task<BridgeReply> Ask(BridgeRequest request) => _app.Browser.HandleAsync(request);

    static BridgeRequest Request(
        string command, string? query = null, string url = "https://example.com/login", string browser = Chrome) =>
        new() { Command = command, Query = query, Url = url, Browser = browser };

    static BridgeRequest Fill(string id, string url = "https://example.com/login", string browser = Chrome) =>
        Request(BrowserCommands.Fill, id, url, browser);

    static BridgeRequest Submit(string password, string user = "me@example.com", string url = "https://example.com/login") =>
        Request(BrowserCommands.Save, url: url) with { Username = user, Password = password };

    void Wait(int seconds) => _clock.Advance(TimeSpan.FromSeconds(seconds));

    [Fact]
    public void The_connection_is_off_by_default_and_says_so() => UiThread.Run(async () =>
    {
        await using var app = new AppModel(new AppServices { Time = _clock, DemoSources = [_source] });
        app.Start();
        Assert.False(app.BrowserEnabled);

        var reply = await app.Browser.HandleAsync(Request(BrowserCommands.Match));
        Assert.False(reply.Ok);
        Assert.Equal(BridgeCodes.ConnectionDisabled, reply.Code);
        Assert.Null(reply.Rows);
    });

    [Fact]
    public void Match_gives_names_and_usernames_only() => UiThread.Run(async () =>
    {
        var bytes = await _app.Browser.AnswerAsync(
            """{"command":"match","url":"https://example.com/","browser":"x"}"""u8.ToArray());
        var text = Encoding.UTF8.GetString(bytes);

        Assert.Contains("\"name\":\"Example\"", text);
        Assert.Contains("\"detail\":\"me@example.com\"", text);
        Assert.Contains("\"canSearch\":true", text);
        Assert.Contains("\"autoShow\":true", text);
        Assert.Contains("\"totpPeriod\":30", text);
        Assert.DoesNotContain("made-up-one", text);
        Assert.DoesNotContain("\"code\"", text);
        Assert.Empty(_asked);
    });

    [Fact]
    public void Match_puts_the_exact_address_first_and_then_the_login_used_last() => UiThread.Run(async () =>
    {
        _source.Add(Login("sub", "Aaa subdomain", "p", "https://login.example.com"));
        _source.Add(Login("b", "Zulu", "p", "https://example.com"));

        async Task<string> Order() => string.Join(",", (await Ask(Request(BrowserCommands.Match))).Rows!.Select(row => row.Id));
        Assert.Equal("a,b,sub", await Order());

        await Ask(Fill("b"));
        Assert.Equal("b,a,sub", await Order());
    });

    [Theory]
    [InlineData("file:///C:/page.html")]
    [InlineData("chrome://settings")]
    [InlineData("not an address")]
    public void Only_a_web_page_has_logins(string url) => UiThread.Run(async () =>
    {
        var reply = await Ask(Request(BrowserCommands.Match, url: url));
        Assert.True(reply.Ok);
        Assert.Empty(reply.Rows!);
    });

    [Fact]
    public void While_locked_only_an_asked_match_brings_the_window_up() => UiThread.Run(async () =>
    {
        await using var app = Model();

        var quiet = await app.Browser.HandleAsync(Request(BrowserCommands.Match));
        Assert.Equal(BridgeCodes.VaultLocked, quiet.Code);
        Assert.True(quiet.AutoShow);
        Assert.Equal(0, _shown);

        await app.Browser.HandleAsync(Request(BrowserCommands.Match) with { Foreground = true, Silent = true });
        Assert.Equal(0, _shown);
        await app.Browser.HandleAsync(Request(BrowserCommands.Match) with { Reveal = true });
        Assert.Equal(1, _shown);

        Assert.Equal(BridgeCodes.VaultLocked, (await app.Browser.HandleAsync(Fill("a"))).Code);
        Assert.Equal(2, _shown);
        Assert.Equal(BridgeCodes.VaultLocked, (await app.Browser.HandleAsync(Submit("p"))).Code);
        Assert.Equal(2, _shown);
    });

    [Fact]
    public void Codes_come_only_when_asked_for_and_approved() => UiThread.Run(async () =>
    {
        var focused = await Ask(Request(BrowserCommands.Match) with { Codes = true });
        Assert.Null(focused.Rows![0].Code);
        Assert.Empty(_asked);

        _allow = false;
        var refused = await Ask(Request(BrowserCommands.Match) with { Codes = true, Reveal = true });
        Assert.Null(refused.Rows![0].Code);
        Assert.Single(refused.Rows);

        _allow = true;
        var shown = await Ask(Request(BrowserCommands.Match) with { Codes = true, Reveal = true });
        Assert.Equal(Totp.Parse(Secret)!.Code(_clock.GetUtcNow()), shown.Rows![0].Code);
        Assert.Equal("show one-time codes for example.com", _asked[^1].Action);
    });

    [Fact]
    public void A_revealed_site_stays_approved_for_a_minute() => UiThread.Run(async () =>
    {
        _app.SetBrowserApprovalSeconds(0);
        var codes = Request(BrowserCommands.Match) with { Codes = true, Reveal = true };
        await Ask(codes);
        // Not the last seconds of a code: a fill there waits for the next one.
        Wait(55);
        await Ask(codes);
        // The fill that follows is covered too.
        Assert.True((await Ask(Fill("a"))).Ok);
        Assert.Single(_asked);

        Wait(6);
        await Ask(codes);
        Assert.Equal(2, _asked.Count);
    });

    [Fact]
    public void Codes_shown_to_one_browser_do_not_cover_another() => UiThread.Run(async () =>
    {
        _app.SetBrowserApprovalSeconds(0);
        var codes = Request(BrowserCommands.Match) with { Codes = true, Reveal = true };
        await Ask(codes);

        await Ask(codes with { Browser = Firefox });
        Assert.Equal(2, _asked.Count);
        await Ask(Fill("a", browser: @"C:\Programs\other.exe"));
        Assert.Equal(3, _asked.Count);
    });

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(600, 0)]
    [InlineData(-1, 600)]
    public void A_changed_approval_time_takes_back_what_was_approved(int before, int after) => UiThread.Run(async () =>
    {
        _app.SetBrowserApprovalSeconds(before);
        await Ask(Fill("a"));
        await Ask(Fill("a"));
        Assert.Single(_asked);

        _app.SetBrowserApprovalSeconds(after);
        await Ask(Fill("a"));

        Assert.Equal(2, _asked.Count);
    });

    [Fact]
    public void Fill_needs_an_approval_that_names_the_browser_the_item_and_the_site() => UiThread.Run(async () =>
    {
        _allow = false;
        var refused = await Ask(Fill("a"));
        Assert.False(refused.Ok);
        Assert.Null(refused.Password);

        var approval = Assert.Single(_asked);
        Assert.Equal("Google Chrome", approval.Browser);
        Assert.Equal("fill “Example” on example.com", approval.Action);

        _allow = true;
        var filled = await Ask(Fill("a"));
        Assert.Equal("me@example.com", filled.Username);
        Assert.Equal("made-up-one", filled.Password);
        Assert.Equal(Totp.Parse(Secret)!.Code(_clock.GetUtcNow()), filled.Totp);
        Assert.Equal(30, filled.TotpPeriod);
    });

    [Fact]
    public void A_login_of_another_site_is_refused_without_asking() => UiThread.Run(async () =>
    {
        var reply = await Ask(Fill("a", "https://evil.test/"));
        Assert.False(reply.Ok);
        Assert.Null(reply.Password);
        Assert.Empty(_asked);
        Assert.False((await Ask(Fill("a", "https://example.com.evil.test/"))).Ok);
        Assert.False((await Ask(Request(BrowserCommands.Copy, "a", "https://evil.test/"))).Ok);
        Assert.Empty(_asked);
    });

    [Fact]
    public void A_login_of_a_shared_host_is_not_given_to_its_customers() => UiThread.Run(async () =>
    {
        _source.Add(Login("d", "DuckDNS", "made-up-two", "https://duckdns.org"));

        Assert.Empty((await Ask(Request(BrowserCommands.Match, url: "https://evil.duckdns.org/"))).Rows!);
        Assert.Null((await Ask(Fill("d", "https://evil.duckdns.org/"))).Password);
        Assert.Empty(_asked);
        Assert.Equal("made-up-two", (await Ask(Fill("d", "https://duckdns.org/"))).Password);
    });

    [Fact]
    public void An_unencrypted_page_of_an_https_login_is_always_asked_about() => UiThread.Run(async () =>
    {
        _app.SetBrowserApprovalSeconds(-1);
        await Ask(Fill("a"));
        Assert.Single(_asked);

        // The approval that stands covers https only, and a fill allowed here covers nothing after it.
        const string plain = "http://example.com/login";
        Assert.Equal("made-up-one", (await Ask(Fill("a", plain))).Password);
        Assert.Contains("without encryption", _asked[^1].Action);
        _allow = false;
        Assert.Null((await Ask(Fill("a", plain))).Password);
        Assert.False((await Ask(Request(BrowserCommands.Copy, "a", plain))).Ok);
        Assert.Contains("without encryption", _asked[^1].Action);
        Assert.Null(_clipboard.Text);
        Assert.Equal(4, _asked.Count);

        // The user name is no secret, and https goes on as before.
        Assert.True((await Ask(Request(BrowserCommands.Copy, "a", plain) with { Field = "username" })).Ok);
        Assert.True((await Ask(Fill("a"))).Ok);
        Assert.Equal(4, _asked.Count);
    });

    [Fact]
    public void Codes_shown_on_an_unencrypted_page_do_not_cover_a_fill() => UiThread.Run(async () =>
    {
        _app.SetBrowserApprovalSeconds(-1);
        await Ask(Fill("a"));

        var codes = Request(BrowserCommands.Match, url: "http://example.com/login") with { Codes = true, Reveal = true };
        Assert.NotNull(Assert.Single((await Ask(codes)).Rows!).Code);
        Assert.Contains("without encryption", _asked[^1].Action);
        _allow = false;
        Assert.Null((await Ask(Fill("a", "http://example.com/login"))).Password);
        Assert.Null(Assert.Single((await Ask(codes)).Rows!).Code);
        Assert.Equal(4, _asked.Count);
    });

    [Fact]
    public void A_search_on_an_unencrypted_page_says_so_too() => UiThread.Run(async () =>
    {
        await Ask(Fill("a", "http://other.test/") with { AnySite = true });
        Assert.Contains("a site it isn't saved for", _asked[0].Action);
        Assert.Contains("without encryption", _asked[0].Action);
    });

    [Theory]
    [InlineData("http://plain.test", "http://plain.test/login")] // Saved for http itself: Watchtower lists it.
    [InlineData("http://plain.test", "http://www.plain.test/login")]
    [InlineData("https://nas.local", "http://nas.local/login")] // The local network, as for the server's address.
    [InlineData("192.168.1.10", "http://192.168.1.10/")]
    [InlineData("localhost", "http://localhost:3000/")]
    public void Http_that_was_saved_or_is_local_is_asked_about_as_usual(string site, string page) => UiThread.Run(async () =>
    {
        _source.Add(Login("h", "Plain", "made-up-three", site));
        await Ask(Fill("h", page));
        await Ask(Fill("h", page));
        Assert.DoesNotContain("without encryption", Assert.Single(_asked).Action);
    });

    [Fact]
    public void An_unidentified_browser_gets_no_reusable_approval() => UiThread.Run(async () =>
    {
        var request = Fill("a", browser: "");
        Assert.True((await Ask(request)).Ok);
        _allow = false;
        Assert.False((await Ask(request)).Ok);
        Assert.Equal(2, _asked.Count);
    });

    [Fact]
    public void A_clock_change_cannot_extend_a_browser_approval() => UiThread.Run(async () =>
    {
        Assert.True((await Ask(Fill("a"))).Ok);
        _clock.AdjustWallClock(TimeSpan.FromHours(-1));
        Wait(600);
        _allow = false;
        Assert.False((await Ask(Fill("a"))).Ok);
    });

    [Fact]
    public void Revealing_codes_covers_only_the_approved_origin() => UiThread.Run(async () =>
    {
        _app.SetBrowserApprovalSeconds(0);
        var codes = Request(BrowserCommands.Match) with { Codes = true, Reveal = true };
        Assert.NotNull(Assert.Single((await Ask(codes)).Rows!).Code);
        _allow = false;
        Assert.Null(Assert.Single((await Ask(codes with { Url = "https://example.com:8443" })).Rows!).Code);
        Assert.NotNull(Assert.Single((await Ask(codes with { Url = "https://example.com:443/next" })).Rows!).Code);
    });

    [Fact]
    public void An_approval_covers_one_browser_for_its_time() => UiThread.Run(async () =>
    {
        await Ask(Fill("a"));
        Wait(595);
        await Ask(Fill("a"));
        Assert.Single(_asked);

        await Ask(Fill("a", browser: Firefox));
        Assert.Equal(2, _asked.Count);
        Assert.Equal("Firefox", _asked[1].Browser);

        Wait(6);
        await Ask(Fill("a"));
        Assert.Equal(3, _asked.Count);
    });

    [Theory]
    [InlineData(0, 2)]
    [InlineData(-1, 1)]
    public void The_approval_time_can_be_every_time_or_until_a_lock(int seconds, int asked) => UiThread.Run(async () =>
    {
        _app.SetBrowserApprovalSeconds(seconds);
        await Ask(Fill("a"));
        Wait(100_000);
        await Ask(Fill("a"));
        Assert.Equal(asked, _asked.Count);
    });

    [Fact]
    public void A_login_picked_from_a_search_is_always_asked_about_and_grants_nothing() => UiThread.Run(async () =>
    {
        var elsewhere = Fill("a", "https://other.test/") with { AnySite = true };
        Assert.Equal("made-up-one", (await Ask(elsewhere)).Password);
        Assert.Contains("a site it isn't saved for", _asked[0].Action);
        await Ask(elsewhere);
        Assert.Equal(2, _asked.Count);

        await Ask(Fill("a"));
        Assert.Equal(3, _asked.Count);
        // What was filled from the search is not offered as a new login.
        Assert.Equal("unchanged", (await Ask(Submit("made-up-one", url: "https://other.test/"))).Value);
        Assert.Empty(_app.Browser.PendingSaves);
    });

    [Fact]
    public void Search_gives_names_of_any_site_but_no_secrets() => UiThread.Run(async () =>
    {
        var reply = await Ask(Request(BrowserCommands.Search, "exam", "https://other.test/"));
        var row = Assert.Single(reply.Rows!);
        Assert.Equal("a", row.Id);
        Assert.Null(row.Code);
        Assert.Null(reply.Password);
        Assert.Empty(_asked);
    });

    [Fact]
    public void Remember_works_once_for_exactly_that_login_and_site() => UiThread.Run(async () =>
    {
        BridgeRequest Remember(string url, string id = "a") => Request(BrowserCommands.Remember, id, url);
        var fill = Fill("a", "https://other.test:8443/x") with { AnySite = true, Remember = true };

        Assert.False((await Ask(Remember("https://other.test:8443/"))).Ok);
        await Ask(fill);
        Assert.Contains("add this site", _asked[^1].Action);
        Assert.False((await Ask(Remember("https://evil.test/"))).Ok);
        Assert.False((await Ask(Remember("https://other.test:8443/", "b"))).Ok);
        Assert.False((await Ask(Remember("http://other.test:8443/"))).Ok);
        Assert.False((await Ask(Remember("https://other.test/"))).Ok);
        Assert.False((await Ask(Remember("https://other.test:8443/") with { Browser = Firefox })).Ok);
        Assert.Empty(_source.Updated);

        Assert.True((await Ask(Remember("https://other.test:8443/"))).Ok);
        var (id, edit) = Assert.Single(_source.Updated);
        Assert.Equal("a", id);
        Assert.Equal(["https://example.com", "https://other.test:8443"], edit.Uris!);
        Assert.False((await Ask(Remember("https://other.test:8443/"))).Ok);

        await Ask(fill);
        Wait(61);
        Assert.False((await Ask(Remember("https://other.test:8443/"))).Ok);
    });

    [Fact]
    public void Changing_approval_settings_revokes_a_pending_remember() => UiThread.Run(async () =>
    {
        const string url = "https://other.test/";
        Assert.True((await Ask(Fill("a", url) with { AnySite = true, Remember = true })).Ok);
        _app.SetBrowserApprovalSeconds(0);
        Assert.False((await Ask(Request(BrowserCommands.Remember, "a", url))).Ok);
        Assert.Empty(_source.Updated);
    });

    [Fact]
    public void A_fill_without_remember_allows_none() => UiThread.Run(async () =>
    {
        await Ask(Fill("a", "https://other.test/") with { AnySite = true });
        Assert.False((await Ask(Request(BrowserCommands.Remember, "a", "https://other.test/"))).Ok);
    });

    [Fact]
    public void Copy_puts_the_value_on_the_clipboard_and_not_in_the_reply() => UiThread.Run(async () =>
    {
        var reply = await Ask(Request(BrowserCommands.Copy, "a") with { Field = "password" });
        Assert.Equal("copied", reply.Value);
        Assert.Null(reply.Password);
        Assert.Equal("made-up-one", _clipboard.Text);
        Assert.Equal("copy the password of “Example” for example.com", _asked[0].Action);

        Assert.False((await Ask(Request(BrowserCommands.Copy, "a") with { Field = "notes" })).Ok);
    });

    [Fact]
    public void A_login_that_asks_for_the_master_password_is_never_copied_or_covered() => UiThread.Run(async () =>
    {
        _source.Add(Login("r", "Bank", "made-up-bank", "https://example.com") with { Reprompt = true, Totp = Totp.Parse(Secret) });

        foreach (var field in new[] { "password", "totp" })
        {
            var copy = await Ask(Request(BrowserCommands.Copy, "r") with { Field = field });
            Assert.False(copy.Ok);
        }

        Assert.Empty(_asked);
        Assert.Null(_clipboard.Text);

        // Codes revealed for the site leave this one out, and do not cover filling it.
        var codes = await Ask(Request(BrowserCommands.Match) with { Codes = true, Reveal = true });
        Assert.Null(codes.Rows!.Single(row => row.Id == "r").Code);
        Assert.NotNull(codes.Rows!.Single(row => row.Id == "a").Code);

        _allow = false;
        Assert.False((await Ask(Fill("r"))).Ok);
        Assert.Equal(2, _asked.Count);
        // The prompt asks for the master password.
        Assert.Equal("r", _asked[1].Confirm?.Id);
    });

    [Fact]
    public void A_pending_fill_cannot_use_a_login_that_now_requires_confirmation() => UiThread.Run(async () =>
    {
        _app.ApprovalChanged += () =>
        {
            if (_app.Approval is not null)
                _source.Entries[0] = _source.Entries[0] with { Reprompt = true };
        };

        var reply = await Ask(Fill("a"));
        Assert.False(reply.Ok);
        Assert.Null(reply.Password);
        Assert.Null(reply.Totp);
        Assert.Null(_clipboard.Text);
    });

    [Fact]
    public void Filling_a_login_that_asks_for_the_master_password_is_asked_about_every_time() => UiThread.Run(async () =>
    {
        _source.Add(Login("r", "Bank", "made-up-bank", "https://example.com") with { Reprompt = true });
        _app.SetBrowserApprovalSeconds(-1);
        await Ask(Fill("a"));
        await Ask(Fill("r"));
        await Ask(Fill("r"));
        Assert.Equal(3, _asked.Count);
    });

    [Fact]
    public void A_code_about_to_expire_is_waited_out() => UiThread.Run(async () =>
    {
        // Two seconds of the code are left.
        _clock.Advance(TimeSpan.FromSeconds(28 - _clock.GetUtcNow().Second % 30));
        var fill = Ask(Fill("a"));
        Assert.False(fill.IsCompleted);

        _clock.Advance(TimeSpan.FromSeconds(2.1));
        var reply = await fill;
        Assert.Equal(Totp.Parse(Secret)!.Code(_clock.GetUtcNow()), reply.Totp);
        Assert.Equal(30, reply.TotpRemaining);
    });

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(true, false, false)]
    [InlineData(false, null, false)]
    public void A_fill_copies_the_code_when_that_is_turned_on(bool setting, bool? wanted, bool copied) => UiThread.Run(async () =>
    {
        _app.SetBrowserCopyTotp(setting);
        var reply = await Ask(Fill("a") with { CopyTotp = wanted });
        Assert.Equal(copied ? true : null, reply.TotpCopied);
        Assert.Equal(copied ? reply.Totp : null, _clipboard.Text);
    });

    [Fact]
    public void A_submitted_login_waits_and_writes_nothing() => UiThread.Run(async () =>
    {
        Assert.Equal("unchanged", (await Ask(Submit("made-up-one"))).Value);
        Assert.Equal("ignored", (await Ask(Submit("typed", user: ""))).Value);
        Assert.Equal("pending", (await Ask(Submit("made-up-two"))).Value);

        var waiting = Assert.Single(_app.Browser.PendingSaves);
        Assert.Equal("a", Assert.Single(waiting.Targets).ItemId);
        Assert.True(waiting.IsUpdate);
        Assert.Null(waiting.AccountLabel);
        Assert.Empty(_source.Updated);
        Assert.Empty(_source.Created);
        Assert.Empty(_asked);
        Assert.DoesNotContain("made-up-two", waiting.ToString());
    });

    [Fact]
    public void At_most_eight_wait_and_a_retry_takes_the_place_of_the_attempt_before() => UiThread.Run(async () =>
    {
        for (var i = 0; i < 10; i++) await Ask(Submit("pw" + i, url: $"https://site{i}.test/"));
        Assert.Equal(8, _app.Browser.PendingSaves.Count);
        Assert.Equal("site2.test", _app.Browser.PendingSaves[0].Host);

        await Ask(Submit("typo", url: "https://site9.test/"));
        await Ask(Submit("typo", url: "https://site9.test/", user: "other@example.com"));
        var last = Assert.Single(_app.Browser.PendingSaves, save => save.Host == "site9.test");
        Assert.Equal("other@example.com", last.Username);
        Assert.Equal(8, _app.Browser.PendingSaves.Count);
    });

    [Fact]
    public void Discard_silences_only_that_password() => UiThread.Run(async () =>
    {
        await Ask(Submit("made-up-two"));
        await _app.Browser.AnswerSaveAsync(_app.Browser.PendingSaves[0].Id, save: false);

        Assert.Empty(_app.Browser.PendingSaves);
        Assert.Equal("skipped", (await Ask(Submit("made-up-two"))).Value);
        Assert.Equal("pending", (await Ask(Submit("made-up-three"))).Value);
    });

    [Fact]
    public void The_page_lists_its_own_saves_and_an_update_needs_an_approval() => UiThread.Run(async () =>
    {
        await Ask(Submit("made-up-two"));
        var other = await Ask(Request(BrowserCommands.Pending, url: "https://other.test/"));
        Assert.Empty(other.Rows!);
        var listed = await Ask(Request(BrowserCommands.Pending));
        var row = Assert.Single(listed.Rows!);
        Assert.Equal("Example", row.Name);
        Assert.Equal("me@example.com", row.Detail);

        _allow = false;
        var save = Request(BrowserCommands.Pending, row.Id) with { Field = "save" };
        Assert.False((await Ask(save)).Ok);
        Assert.Empty(_source.Updated);
        Assert.Single(_app.Browser.PendingSaves);

        _allow = true;
        Assert.True((await Ask(save)).Ok);
        Assert.Equal("update the password of “Example” from example.com", _asked[^1].Action);
        Assert.Equal("made-up-two", Assert.Single(_source.Updated).Edit.Password);
        Assert.False((await Ask(save)).Ok);
    });

    [Theory]
    [InlineData(600)]
    [InlineData(-1)]
    public void An_update_from_the_page_is_asked_about_every_time(int seconds) => UiThread.Run(async () =>
    {
        _app.SetBrowserApprovalSeconds(seconds);
        // What was allowed before does not cover it.
        Assert.True((await Ask(Request(BrowserCommands.Fill, "a"))).Ok);
        Assert.Single(_asked);
        foreach (var (password, asked) in new[] { ("made-up-two", 2), ("made-up-three", 3) })
        {
            await Ask(Submit(password));
            var id = Assert.Single(_app.Browser.PendingSaves).Id;
            Assert.True((await Ask(Request(BrowserCommands.Pending, id) with { Field = "save" })).Ok);
            Assert.Equal(asked, _asked.Count);
            Assert.StartsWith("update the password of", _asked[^1].Action);
            Assert.Equal(password, _source.Updated[^1].Edit.Password);
        }

        // Allowing an update takes nothing back, and stands for nothing else.
        Assert.True((await Ask(Request(BrowserCommands.Fill, "a"))).Ok);
        Assert.Equal(3, _asked.Count);
    });

    [Fact]
    public void Allowing_an_update_does_not_allow_a_fill() => UiThread.Run(async () =>
    {
        await Ask(Submit("made-up-two"));
        var id = Assert.Single(_app.Browser.PendingSaves).Id;
        Assert.True((await Ask(Request(BrowserCommands.Pending, id) with { Field = "save" })).Ok);
        Assert.Single(_asked);

        Assert.True((await Ask(Request(BrowserCommands.Fill, "a"))).Ok);
        Assert.Equal(2, _asked.Count);
    });

    [Fact]
    public void A_new_login_is_saved_with_the_site_as_its_name() => UiThread.Run(async () =>
    {
        await Ask(Submit("made-up-new", user: "new@shop.test", url: "https://www.shop.test/join"));
        var id = _app.Browser.PendingSaves[0].Id;
        var reply = await Ask(
            Request(BrowserCommands.Pending, id, "https://www.shop.test/done") with { Field = "save" });

        Assert.True(reply.Ok);
        Assert.Empty(_asked);
        var (kind, edit, _, _) = Assert.Single(_source.Created);
        Assert.Equal(CipherKind.Login, kind);
        Assert.Equal("shop.test", edit.Name);
        Assert.Equal("new@shop.test", edit.Username);
        Assert.Equal("made-up-new", edit.Password);
        Assert.Equal(["https://www.shop.test"], edit.Uris!);
    });

    [Fact]
    public void A_save_that_fails_stays_in_the_list() => UiThread.Run(async () =>
    {
        await Ask(Submit("made-up-new", url: "https://shop.test/"));
        _source.WriteFailure = new IOException("offline");
        Assert.False((await _app.Browser.AnswerSaveAsync(_app.Browser.PendingSaves[0].Id, save: true)).Ok);
        var waiting = Assert.Single(_app.Browser.PendingSaves);
        Assert.False(waiting.IsSaving);
        Assert.Equal("Couldn't save it. It's still waiting in Veylo.", waiting.Problem);

        _source.WriteFailure = null;
        Assert.True((await _app.Browser.AnswerSaveAsync(waiting.Id, save: true)).Ok);
        Assert.Empty(_app.Browser.PendingSaves);
    });

    [Fact]
    public void A_sign_in_with_is_saved_as_a_custom_field() => UiThread.Run(async () =>
    {
        var submit = Request(BrowserCommands.Save, url: "https://shop.test/") with
        {
            Provider = "google", Username = "me@gmail.com",
        };
        Assert.Equal("pending", (await Ask(submit)).Value);
        await _app.Browser.AnswerSaveAsync(_app.Browser.PendingSaves[0].Id, save: true);

        var edit = Assert.Single(_source.Created).Edit;
        Assert.Null(edit.Password);
        var field = Assert.Single(edit.CustomFields!);
        Assert.Equal(("Sign in with", "Google"), (field.Name, field.Value));
    });

    [Theory]
    [InlineData("myspace", null)]
    [InlineData("google", "a password")]
    public void Only_a_known_provider_without_a_password_is_taken(string provider, string? password) => UiThread.Run(async () =>
    {
        var reply = await Ask(
            Request(BrowserCommands.Save, url: "https://shop.test/") with { Provider = provider, Password = password });
        Assert.False(reply.Ok);
        Assert.Empty(_app.Browser.PendingSaves);
    });

    [Fact]
    public void With_two_accounts_every_save_names_its_account() => UiThread.Run(async () =>
    {
        var second = new FakeVaultSource("two", "work@example.com");
        await using var app = Model(_source, second);

        await app.Browser.HandleAsync(Submit("made-up-new", url: "https://shop.test/"));
        var listed = await app.Browser.HandleAsync(Request(BrowserCommands.Pending, url: "https://shop.test/"));
        Assert.Equal("alex@example.com", Assert.Single(listed.Rows!).Account);
        Assert.Equal(2, listed.Accounts!.Count);

        var save = Request(BrowserCommands.Pending, listed.Rows![0].Id, "https://shop.test/") with { Field = "save" };
        var unknown = await app.Browser.HandleAsync(save with { Account = "nobody" });
        Assert.Equal(BridgeCodes.SaveAccount, unknown.Code);
        Assert.Single(app.Browser.PendingSaves);
        Assert.True((await app.Browser.HandleAsync(save with { Account = "two" })).Ok);
        Assert.Single(second.Created);
        Assert.Empty(_source.Created);
    });

    [Fact]
    public void With_one_account_a_save_names_none() => UiThread.Run(async () =>
    {
        await Ask(Submit("made-up-new", url: "https://shop.test/"));
        var listed = await Ask(Request(BrowserCommands.Pending, url: "https://shop.test/"));

        Assert.Null(Assert.Single(listed.Rows!).Account);
        Assert.Null(listed.Accounts);
        Assert.True(listed.CanChooseFolder);
        Assert.True(listed.CanReportShown);
        Assert.Equal("one", listed.Rows![0].AccountId);
        Assert.Null(listed.Rows[0].LoginChoices);
        Assert.Equal(new SaveDestination("one"), Assert.Single(_app.Browser.PendingSaves).Destination);
    });

    [Fact]
    public void A_login_asked_about_on_its_page_goes_on_waiting() => UiThread.Run(async () =>
    {
        var shown = await Waiting(field: "shown");
        Assert.False(Assert.Single(_app.Browser.PendingSaves).IsOnPage);
        var changes = 0;
        _app.Browser.PendingSavesChanged += () => changes++;

        Assert.Equal("shown", (await Ask(shown)).Value);
        Assert.Equal("shown", (await Ask(shown)).Value);

        Assert.True(Assert.Single(_app.Browser.PendingSaves).IsOnPage);
        Assert.Equal(1, changes);
        Assert.Empty(_source.Created);
        Assert.False((await Ask(shown with { Url = "https://other.test/" })).Ok);
    });

    [Fact]
    public void Folder_names_are_told_only_after_an_approval() => UiThread.Run(async () =>
    {
        _source.Folders = [new Grouping("f2", "Work"), new Grouping("f1", "home")];
        var folders = await Waiting(field: "folders");

        _allow = false;
        var refused = await Ask(folders);
        Assert.False(refused.Ok);
        Assert.Null(refused.Rows);

        _allow = true;
        var told = await Ask(folders);
        Assert.Equal([("f1", "home"), ("f2", "Work")], told.Rows!.Select(row => (row.Id, row.Name)));
        Assert.Equal(2, _asked.Count);
        Assert.Equal("show the folder names of alex@example.com", _asked[^1].Action);
        Assert.Single(_app.Browser.PendingSaves);
    });

    [Fact]
    public void Without_folders_there_is_nothing_to_ask_about() => UiThread.Run(async () =>
    {
        var none = await Ask(await Waiting(field: "folders"));
        Assert.True(none.Ok);
        Assert.Empty(none.Rows!);
        Assert.Empty(_asked);
    });

    [Fact]
    public void Folder_names_are_not_told_once_the_login_was_answered() => UiThread.Run(async () =>
    {
        // An app whose question waits.
        _source.Folders = [new Grouping("f1", "Home")];
        await using var app = new AppModel(new AppServices { Time = _clock, DemoSources = [_source] });
        app.Start();
        app.SetBrowserEnabled(true);
        await app.Browser.HandleAsync(Submit("made-up-new", url: "https://shop.test/"));
        var id = Assert.Single(app.Browser.PendingSaves).Id;

        var folders = app.Browser.HandleAsync(
            Request(BrowserCommands.Pending, id, "https://shop.test/") with { Field = "folders" });
        await app.Browser.AnswerSaveAsync(id, save: false);
        app.Approval!.Allow();

        var reply = await folders;
        Assert.False(reply.Ok);
        Assert.Null(reply.Rows);
    });

    [Fact]
    public void A_new_login_goes_to_the_folder_picked_on_the_card() => UiThread.Run(async () =>
    {
        _source.Folders = [new Grouping("f1", "Home")];
        var save = await Waiting(field: "save");

        // Deleted since the list was opened: the card asks again, and the login is not lost.
        var gone = await Ask(save with { Folder = "deleted" });
        Assert.Equal(BridgeCodes.SaveFolder, gone.Code);
        Assert.Empty(_source.Created);
        Assert.Single(_app.Browser.PendingSaves);

        Assert.True((await Ask(save with { Folder = "f1" })).Ok);
        Assert.Equal(new FolderChoice("f1"), Assert.Single(_source.Created).Edit.Folder);
        Assert.Empty(_asked);
    });

    [Fact]
    public void The_folder_is_one_of_the_account_picked_on_the_card() => UiThread.Run(async () =>
    {
        _source.Folders = [new Grouping("f1", "Home")];
        var second = new FakeVaultSource("two", "work@example.com") { Folders = [new Grouping("f2", "Team")] };
        await using var app = Model(_source, second);
        await app.Browser.HandleAsync(Submit("made-up-new", url: "https://shop.test/"));
        var request = Request(BrowserCommands.Pending, app.Browser.PendingSaves[0].Id, "https://shop.test/") with
        {
            Account = "two",
        };

        var told = await app.Browser.HandleAsync(request with { Field = "folders" });
        Assert.Equal("Team", Assert.Single(told.Rows!).Name);
        Assert.Equal("show the folder names of work@example.com", _asked[^1].Action);

        var save = request with { Field = "save" };
        Assert.Equal(BridgeCodes.SaveFolder, (await app.Browser.HandleAsync(save with { Folder = "f1" })).Code);
        Assert.True((await app.Browser.HandleAsync(save with { Folder = "f2" })).Ok);
        Assert.Equal(new FolderChoice("f2"), Assert.Single(second.Created).Edit.Folder);
        Assert.Empty(_source.Created);
    });

    [Theory]
    [InlineData("folders", null, null)]
    [InlineData("save", "one", null)]
    [InlineData("save", null, "f1")]
    public void An_update_stays_where_the_login_is(string field, string? account, string? folder) => UiThread.Run(async () =>
    {
        _source.Folders = [new Grouping("f1", "Home")];
        await Ask(Submit("made-up-two"));
        var id = Assert.Single(_app.Browser.PendingSaves).Id;

        var reply = await Ask(
            Request(BrowserCommands.Pending, id) with { Field = field, Account = account, Folder = folder });

        Assert.Equal(BridgeCodes.SaveAccount, reply.Code);
        Assert.Empty(_asked);
        Assert.Empty(_source.Updated);
        Assert.Single(_app.Browser.PendingSaves);
    });

    [Fact]
    public void Of_several_logins_the_one_to_update_has_to_be_chosen() => UiThread.Run(async () =>
    {
        _source.Add(Login("b", "Example two", "made-up-b", "https://example.com"));
        await Ask(Submit("made-up-new"));
        var row = Assert.Single((await Ask(Request(BrowserCommands.Pending))).Rows!);
        Assert.Equal("", row.Name);
        Assert.Null(row.LoginChoice);
        Assert.Equal(["Example", "Example two"], row.LoginChoices!.Select(login => login.Name));
        Assert.Equal(["me@example.com", "me@example.com"], row.LoginChoices!.Select(login => login.Detail));

        var save = Request(BrowserCommands.Pending, row.Id) with { Field = "save" };
        foreach (var choice in (string?[])[null, "b", row.Id + "-2", "other-1"])
        {
            Assert.Equal(BridgeCodes.SaveLogin, (await Ask(save with { LoginChoice = choice })).Code);
        }

        var chosen = save with { LoginChoice = row.LoginChoices![1].Id };
        Assert.Equal(BridgeCodes.SaveAccount, (await Ask(chosen with { Account = "one" })).Code);
        Assert.Equal(BridgeCodes.SaveAccount, (await Ask(chosen with { Folder = "" })).Code);
        Assert.Empty(_asked);
        Assert.Empty(_source.Updated);
        Assert.Empty(_source.Created);

        Assert.True((await Ask(chosen)).Ok);
        Assert.Equal("update the password of “Example two” (me@example.com) from example.com", Assert.Single(_asked).Action);
        Assert.Equal(("b", "made-up-new"), (_source.Updated[0].Id, _source.Updated[0].Edit.Password));
        Assert.Single(_source.Updated);
        Assert.Empty(_app.Browser.PendingSaves);
    });

    [Fact]
    public void Beside_several_logins_a_new_one_can_be_saved() => UiThread.Run(async () =>
    {
        _source.Folders = [new Grouping("f1", "Home")];
        _source.Add(Login("b", "Example two", "made-up-b", "https://example.com"));
        await Ask(Submit("made-up-new"));

        var save = Request(BrowserCommands.Pending, _app.Browser.PendingSaves[0].Id) with { Field = "save" };
        Assert.True((await Ask(save with { LoginChoice = "", Folder = "f1" })).Ok);
        Assert.Equal(new FolderChoice("f1"), Assert.Single(_source.Created).Edit.Folder);
        Assert.Empty(_source.Updated);
        Assert.Empty(_asked);
    });

    [Fact]
    public void Logins_that_look_alike_are_told_apart_without_a_secret() => UiThread.Run(async () =>
    {
        foreach (var id in (string[])["first-abcdef", "second-123456", "third-123456"])
        {
            _source.Add(Login(id, "Store", "made-up-old", "https://shop.test") with
            {
                FolderName = "made-up-folder", Revised = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero),
            });
        }

        await Ask(Submit("made-up-new", url: "https://shop.test/"));
        var choices = Assert.Single(_app.Browser.PendingSaves).Choices!;
        Assert.Equal(["#abcdef", "#2", "#3"], choices.Select(login => login.Detail.Split(' ')[0]));
        Assert.All(choices, login =>
        {
            Assert.EndsWith(" · me@example.com", login.Detail);
            Assert.Contains("edited", login.Detail);
            Assert.DoesNotContain("made-up", login.Detail);
            Assert.DoesNotContain("first", login.Detail);
        });

        // The ids stay when others go: a card that is open means the same login as before.
        _source.Entries.RemoveAll(item => item.Id == "first-abcdef");
        Assert.Equal(choices.Skip(1).Select(login => login.Id), _app.Browser.PendingSaves[0].Choices!.Select(login => login.Id));
    });

    public static TheoryData<string> Changes => ["gone", "deleted", "archived", "edited"];

    void ChangeExample(string how)
    {
        var item = _source.Entries[0];
        if (how == "gone") _source.Entries.RemoveAt(0);
        else
        {
            _source.Entries[0] = how switch
            {
                "deleted" => item with { IsDeleted = true },
                "archived" => item with { Archived = DateTimeOffset.UnixEpoch },
                _ => item with { Revised = DateTimeOffset.UnixEpoch },
            };
        }
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public void An_update_whose_login_changed_never_becomes_a_new_login_by_itself(string how) => UiThread.Run(async () =>
    {
        await Ask(Submit("made-up-two"));
        ChangeExample(how);

        var row = Assert.Single((await Ask(Request(BrowserCommands.Pending))).Rows!);
        Assert.Equal("", row.Name);
        Assert.Empty(row.LoginChoices!);
        var save = Request(BrowserCommands.Pending, row.Id) with { Field = "save" };
        Assert.Equal(BridgeCodes.SaveLogin, (await Ask(save)).Code);
        Assert.Equal(BridgeCodes.SaveLogin, (await Ask(save with { LoginChoice = row.Id + "-0" })).Code);
        Assert.Empty(_source.Created);

        Assert.True((await Ask(save with { LoginChoice = "" })).Ok);
        Assert.Equal("made-up-two", Assert.Single(_source.Created).Edit.Password);
        Assert.Empty(_source.Updated);
        Assert.Empty(_asked);
    });

    // An app whose questions the test answers itself.
    async Task WithQuestions(Func<AppModel, Task> test)
    {
        await using var app = new AppModel(new AppServices { Time = _clock, DemoSources = [_source] });
        app.Start();
        app.SetBrowserEnabled(true);
        await test(app);
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public void A_login_that_changes_while_the_approval_waits_is_not_updated(string how) => UiThread.Run(() => WithQuestions(async app =>
    {
        await app.Browser.HandleAsync(Submit("made-up-two"));
        var save = app.Browser.HandleAsync(
            Request(BrowserCommands.Pending, app.Browser.PendingSaves[0].Id) with { Field = "save" });
        ChangeExample(how);
        app.Approval!.Allow();

        Assert.Equal(BridgeCodes.SaveLogin, (await save).Code);
        Assert.Empty(_source.Updated);
        Assert.Empty(_source.Created);
        Assert.Single(app.Browser.PendingSaves);
    }));

    [Fact]
    public void An_update_answered_in_the_app_while_the_approval_waits_is_not_written_twice() => UiThread.Run(() => WithQuestions(async app =>
    {
        await app.Browser.HandleAsync(Submit("made-up-two"));
        var id = app.Browser.PendingSaves[0].Id;
        var save = app.Browser.HandleAsync(Request(BrowserCommands.Pending, id) with { Field = "save" });
        await app.Browser.AnswerSaveAsync(id, save: false);
        app.Approval!.Allow();

        Assert.Equal(BridgeCodes.SaveGone, (await save).Code);
        Assert.Empty(_source.Updated);
    }));

    [Fact]
    public void A_retry_keeps_the_account_and_the_folder_that_were_chosen() => UiThread.Run(async () =>
    {
        var second = new FakeVaultSource("two", "work@example.com") { Folders = [new Grouping("f2", "Team")] };
        await using var app = Model(_source, second);
        await app.Browser.HandleAsync(Submit("made-up-new", url: "https://shop.test/"));
        var list = Request(BrowserCommands.Pending, url: "https://shop.test/");
        var save = list with { Query = app.Browser.PendingSaves[0].Id, Field = "save" };

        second.WriteFailure = new IOException("offline");
        Assert.False((await app.Browser.HandleAsync(save with { Account = "two", Folder = "f2" })).Ok);
        var row = Assert.Single((await app.Browser.HandleAsync(list)).Rows!);
        Assert.Equal(("two", "f2", "work@example.com"), (row.AccountId, row.FolderId, row.Account));
        Assert.Equal("Saves to work@example.com › Team", app.Browser.PendingSaves[0].Goal(app.Text));

        // The folder goes: it is neither left out nor looked for in the other account.
        second.WriteFailure = null;
        second.Folders = [];
        Assert.Equal(BridgeCodes.SaveFolder, (await app.Browser.HandleAsync(save)).Code);
        Assert.Empty(second.Created);
        Assert.True((await app.Browser.HandleAsync(save with { Folder = "" })).Ok);
        Assert.Null(Assert.Single(second.Created).Edit.Folder);
        Assert.Empty(_source.Created);
    });

    [Fact]
    public void Two_servers_with_one_email_are_told_apart_and_so_are_their_logins() => UiThread.Run(async () =>
    {
        var second = new FakeVaultSource("two", "Alex@example.com", ServerEnvironment.Eu);
        second.Add(Login("a", "Example", "made-up-other", "https://example.com") with { AccountId = "two" });
        await using var app = Model(_source, second);

        await app.Browser.HandleAsync(Submit("made-up-new"));
        var listed = await app.Browser.HandleAsync(Request(BrowserCommands.Pending));
        Assert.Equal(
            ["alex@example.com · bitwarden.com", "Alex@example.com · bitwarden.eu"], listed.Accounts!.Select(row => row.Name));
        var choices = Assert.Single(listed.Rows!).LoginChoices!;
        Assert.Equal("me@example.com · Alex@example.com · bitwarden.eu", choices[1].Detail);

        // Both items have the same id.
        Assert.True((await app.Browser.HandleAsync(Request(BrowserCommands.Pending, listed.Rows![0].Id) with
        {
            Field = "save", LoginChoice = choices[1].Id,
        })).Ok);
        Assert.Equal("made-up-new", Assert.Single(second.Updated).Edit.Password);
        Assert.Empty(_source.Updated);
    });

    [Fact]
    public void A_login_that_is_being_saved_is_not_answered_again() => UiThread.Run(async () =>
    {
        var save = await Waiting(field: "save");
        _source.WriteHold = new TaskCompletionSource();
        var first = Ask(save);

        Assert.True(Assert.Single(_app.Browser.PendingSaves).IsSaving);
        Assert.Equal(BridgeCodes.SaveBusy, (await Ask(save)).Code);
        Assert.Equal(BridgeCodes.SaveBusy, (await Ask(save with { Field = "never" })).Code);
        Assert.Equal(BridgeCodes.SaveBusy, (await Ask(Request(BrowserCommands.Pending, url: "https://shop.test/"))).Code);

        _source.WriteHold.SetResult();
        Assert.True((await first).Ok);
        Assert.Single(_source.Created);
        Assert.Equal(BridgeCodes.SaveGone, (await Ask(save)).Code);
        Assert.Empty((await Ask(Request(BrowserCommands.Pending, url: "https://shop.test/"))).Rows!);
    });

    [Fact]
    public void A_login_that_was_replaced_while_it_was_saved_does_not_come_back() => UiThread.Run(async () =>
    {
        var save = await Waiting(field: "save");
        _source.WriteHold = new TaskCompletionSource();
        var first = Ask(save);
        await Ask(Submit("made-up-newer", url: "https://shop.test/"));
        _source.WriteFailure = new IOException("offline");
        _source.WriteHold.SetResult();

        Assert.Equal(BridgeCodes.SaveGone, (await first).Code);
        Assert.Equal("made-up-newer", Assert.Single(_app.Browser.PendingSaves).Password);
    });

    [Fact]
    public void An_unknown_answer_drops_nothing() => UiThread.Run(async () =>
    {
        Assert.False((await Ask(await Waiting(field: "later"))).Ok);
        Assert.Single(_app.Browser.PendingSaves);
        Assert.True((await Ask(await Waiting(field: "never"))).Ok);
        Assert.Empty(_app.Browser.PendingSaves);
    });

    // A new login of shop.test that waits, and the request of its card about it.
    async Task<BridgeRequest> Waiting(string field)
    {
        await Ask(Submit("made-up-new", url: "https://shop.test/"));
        return Request(BrowserCommands.Pending, _app.Browser.PendingSaves[^1].Id, "https://shop.test/") with { Field = field };
    }

    [Fact]
    public void Clearing_takes_back_approvals_and_what_waits() => UiThread.Run(async () =>
    {
        _app.SetBrowserApprovalSeconds(-1);
        await Ask(Fill("a"));
        await Ask(Submit("made-up-two"));

        _app.Browser.Clear();

        Assert.Empty(_app.Browser.PendingSaves);
        await Ask(Fill("a"));
        Assert.Equal(2, _asked.Count);
    });

    [Fact]
    public void A_question_still_open_at_a_clear_is_a_no() => UiThread.Run(async () =>
    {
        // An app whose questions nobody answers.
        await using var app = new AppModel(new AppServices { Time = _clock, DemoSources = [_source] });
        app.Start();
        app.SetBrowserEnabled(true);

        var first = app.Browser.HandleAsync(Fill("a"));
        var second = app.Browser.HandleAsync(Fill("a", browser: Firefox));
        Assert.NotNull(app.Approval);
        app.Browser.Clear();

        Assert.False((await first).Ok);
        Assert.False((await second).Ok);
        Assert.Null(app.Approval);
    });

    [Fact]
    public void A_question_nobody_answers_is_a_no() => UiThread.Run(async () =>
    {
        await using var app = new AppModel(new AppServices { Time = _clock, DemoSources = [_source] });
        app.Start();
        app.SetBrowserEnabled(true);

        var fill = app.Browser.HandleAsync(Fill("a"));
        _clock.Advance(TimeSpan.FromMinutes(2));

        Assert.False((await fill).Ok);
        Assert.Null(app.Approval);
    });

    [Fact]
    public void Generate_follows_and_keeps_the_generator_settings() => UiThread.Run(async () =>
    {
        var reply = await Ask(
            Request(BrowserCommands.Generate) with { Length = 500, Symbols = false, MinSpecial = 0 });
        Assert.Equal(PasswordGenerator.MaxLength, reply.Value!.Length);
        Assert.True(reply.Value.All(char.IsAsciiLetterOrDigit));
        Assert.False(_app.Generator.Password.Symbols);
        Assert.Equal("example.com", _app.Generated[0].Site);

        var phrase = await Ask(Request(BrowserCommands.Generate) with { Field = "passphrase", Length = 4, Separator = "....." });
        Assert.Equal(4, phrase.Value!.Split("...").Length);
        Assert.Equal("...", _app.Generator.Passphrase.Separator);
    });

    [Fact]
    public void Emails_are_offered_only_while_unlocked() => UiThread.Run(async () =>
    {
        var reply = await Ask(Request(BrowserCommands.Generate) with { Field = "email" });
        Assert.Equal(["alex@example.com", "me@example.com"], reply.Rows!.Select(row => row.Id));
        Assert.Matches(@"^alex\+\w+@example\.com$", reply.Value!);

        await using var locked = Model();
        var none = await locked.Browser.HandleAsync(Request(BrowserCommands.Generate) with { Field = "email" });
        Assert.Empty(none.Rows!);
        Assert.NotEmpty(none.Value!);
    });

    [Fact]
    public void An_unreadable_or_unknown_request_is_refused() => UiThread.Run(async () =>
    {
        var reply = await _app.Browser.AnswerAsync("not json"u8.ToArray());
        Assert.Contains("\"ok\":false", Encoding.UTF8.GetString(reply));
        Assert.False((await Ask(Request("lock"))).Ok);
        Assert.False((await Ask(Request("get", "a"))).Ok);
    });
}

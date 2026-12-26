using AwAUI.Platform;
using AwAUI.UI;
using Veylo.Bridge;
using Veylo.Browser;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.ViewModels;

namespace Veylo.Tests;

sealed class FakeBrowserChannel : IBrowserChannel
{
    public bool Listening { get; private set; }

    public bool Taken { get; set; }

    public bool Start(Func<byte[], CancellationToken, Task<byte[]>> answer) => Listening = !Taken;

    public void Stop() => Listening = false;

    public void Dispose() => Stop();
}

/// <summary>The browser's question, the logins to save and the settings of the connection, through the real page.</summary>
public sealed class BrowserPageTests : IDisposable
{
    const string Master = "made-up master password";

    readonly FakeVaultSource _source = new();
    readonly TemporaryFolder _folder = new();
    readonly FakeRegistry _registry = new();
    readonly FakeBrowserChannel _channel = new();
    PageHost? _page;

    public void Dispose()
    {
        _page?.Dispose();
        _folder.Dispose();
    }

    public BrowserPageTests()
    {
        _source.Add(new VaultItem
        {
            Id = "a", AccountId = "one", Name = "Mail", Username = "alex", Password = "made-up-mail",
            Uris = ["https://example.com"],
        });
        _source.Add(new VaultItem
        {
            Id = "b", AccountId = "one", Name = "Bank", Username = "alex", Password = "made-up-bank",
            Uris = ["https://bank.example"], Reprompt = true,
        });
        File.WriteAllBytes(Path.Combine(_folder.Path, NativeHost.HostFileName), []);
    }

    PageHost Page(bool enabled = true)
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [_source],
            Time = new FixedTimeProvider(),
            CheckMasterPassword = (_, password) => password == Master,
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
            BrowserChannel = _channel,
            BrowserRegistrar = new BrowserRegistrar(_registry, _folder.Path),
        });
        app.Start();
        if (enabled) app.SetBrowserEnabled(true);
        return _page = new PageHost(app);
    }

    static Task<BridgeReply> Fill(PageHost page, string id, string url) =>
        page.App.Browser.HandleAsync(new() { Command = BrowserCommands.Fill, Query = id, Url = url });

    static Task<BridgeReply> Submit(PageHost page, string password) => page.App.Browser.HandleAsync(new()
    {
        Command = BrowserCommands.Save, Url = "https://shop.example/join", Username = "new@shop.example", Password = password,
    });

    static BridgeReply Answered(PageHost page, Task<BridgeReply> request)
    {
        page.WaitFor(() => request.IsCompleted);
        return request.GetAwaiter().GetResult();
    }

    [Fact]
    public void A_question_names_the_browser_and_the_item_and_is_answered_on_the_page()
    {
        var page = Page();
        var fill = Fill(page, "a", "https://example.com/");
        page.WaitFor(() => page.Has("browser-approval"));
        Assert.Equal("Allow A program to fill “Mail” on example.com?", page.ById("browser-approval-action").TextContent);
        Assert.False(page.Has("browser-approval-password"));

        page.Click("browser-allow");

        Assert.Equal("made-up-mail", Answered(page, fill).Password);
        Assert.False(page.Has("browser-approval"));
    }

    [Fact]
    public void Deny_and_Escape_refuse()
    {
        var page = Page();
        var fill = Fill(page, "a", "https://example.com/");
        page.WaitFor(() => page.Has("browser-approval"));
        page.Click("browser-deny");
        Assert.False(Answered(page, fill).Ok);

        var again = Fill(page, "a", "https://example.com/");
        page.WaitFor(() => page.Has("browser-approval"));
        page.ById("browser-deny").Focus();
        page.Window.TypeKey(PhysicalKey.Escape);
        page.Settle();
        Assert.False(Answered(page, again).Ok);
    }

    [Fact]
    public void A_key_still_on_its_way_when_the_question_appears_can_only_refuse()
    {
        var page = Page();
        var fill = Fill(page, "a", "https://example.com/");
        page.WaitFor(() => page.Has("browser-approval"));
        Assert.True(page.ById("browser-deny").IsFocused);

        page.Window.TypeKey(PhysicalKey.Enter);
        page.Window.TypeKey(PhysicalKey.Space);
        page.Settle();

        Assert.False(Answered(page, fill).Ok);
    }

    [Fact]
    public void A_login_that_asks_for_the_master_password_needs_it_to_be_allowed()
    {
        var page = Page();
        var fill = Fill(page, "b", "https://bank.example/");
        page.WaitFor(() => page.Has("browser-approval-password"));

        page.Type("browser-approval-password", "wrong");
        page.Click("browser-allow");
        page.WaitFor(() => page.Has("browser-approval-wrong"));
        Assert.False(fill.IsCompleted);

        page.Type("browser-approval-password", Master);
        page.Click("browser-allow");
        Assert.Equal("made-up-bank", Answered(page, fill).Password);
    }

    [Fact]
    public void A_submitted_login_is_saved_from_the_list()
    {
        var page = Page();
        Assert.False(page.Has("pending-saves"));
        Assert.Equal("pending", Answered(page, Submit(page, "made-up-new")).Value);
        page.WaitFor(() => page.Has("pending-saves"));
        Assert.Contains("1 login to save", page.ById("pending-saves").TextContent);

        page.Click("pending-saves");
        Assert.Contains("Save the login for shop.example?", page.ById("saves-dialog").TextContent);
        Assert.DoesNotContain("made-up-new", page.Text);
        page.Click($"save-{page.App.Browser.PendingSaves[0].Id}");

        page.WaitFor(() => _source.Created.Count == 1 && !page.Has("saves-dialog"));
        Assert.Equal("made-up-new", _source.Created[0].Edit.Password);
        Assert.False(page.Has("pending-saves"));
    }

    [Fact]
    public void Not_now_in_the_list_writes_nothing()
    {
        var page = Page();
        Answered(page, Submit(page, "made-up-new"));
        page.WaitFor(() => page.Has("pending-saves"));
        page.Click("pending-saves");

        page.Click($"not-now-{page.App.Browser.PendingSaves[0].Id}");

        page.WaitFor(() => !page.Has("saves-dialog"));
        Assert.Empty(_source.Created);
    }

    [Fact]
    public void The_extension_is_turned_on_and_a_browser_connected_in_Settings()
    {
        var page = Page(enabled: false);
        Assert.False(_channel.Listening);
        page.OpenSettings(SettingsSection.Browser);
        Assert.False(page.Has("browser-approval-time"));

        page.Click("browser-enabled");
        Assert.True(page.App.BrowserEnabled);
        Assert.True(_channel.Listening);
        page.Pick("browser-approval-time", "Every time");
        Assert.Equal(0, page.App.BrowserApprovalSeconds);
        page.Click("browser-copy-totp");
        Assert.True(page.App.BrowserCopyTotp);
        Assert.Empty(_registry.Keys);

        Assert.True(page.IsDisabled("disconnect-firefox"));
        page.Click("connect-firefox");
        Assert.Equal("Connected", page.ById("browser-state-firefox").TextContent);
        Assert.Single(_registry.Keys);

        // Off but still registered: the app goes on answering, to say that it is off.
        page.Click("browser-enabled");
        Assert.True(_channel.Listening);

        page.Click("disconnect-firefox");
        Assert.Empty(_registry.Keys);
        Assert.False(_channel.Listening);
    }

    [Fact]
    public void Another_copy_that_answers_the_browser_is_said_so()
    {
        _channel.Taken = true;
        var page = Page();
        page.OpenSettings(SettingsSection.Browser);
        Assert.True(page.Has("browser-taken"));
    }

    [Fact]
    public void Without_the_host_beside_the_app_nothing_can_be_connected()
    {
        File.Delete(Path.Combine(_folder.Path, NativeHost.HostFileName));
        var page = Page();
        page.OpenSettings(SettingsSection.Browser);
        Assert.True(page.Has("browser-host-missing"));
        Assert.True(page.IsDisabled("connect-chrome"));
    }
}

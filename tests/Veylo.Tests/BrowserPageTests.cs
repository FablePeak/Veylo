using AwAUI.Platform;
using AwAUI.UI;
using Veylo.Bridge;
using Veylo.Browser;
using Veylo.State;
using Veylo.Updates;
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

    static Task<BridgeReply> Submit(PageHost page, string password, string site = "shop.example") => page.App.Browser.HandleAsync(new()
    {
        Command = BrowserCommands.Save, Url = $"https://{site}/join", Username = "new@shop.example", Password = password,
    });

    const string Edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";

    static string? State(PageHost page, string browser) => page.ById("browser-state-" + browser).TextContent;

    // What the extension of that program sends by itself when a page has loaded.
    static BridgeReply Call(PageHost page, string? program)
    {
        var reply = Answered(page, page.App.Browser.HandleAsync(
            new() { Command = BrowserCommands.Match, Browser = program, Url = "https://example.com/" }));
        page.Settle();
        return reply;
    }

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
    public void Discard_in_the_list_writes_nothing()
    {
        var page = Page();
        Answered(page, Submit(page, "made-up-new"));
        page.WaitFor(() => page.Has("pending-saves"));
        page.Click("pending-saves");

        page.Click($"discard-{page.App.Browser.PendingSaves[0].Id}");

        page.WaitFor(() => !page.Has("saves-dialog"));
        Assert.Empty(_source.Created);
    }

    [Fact]
    public void The_open_list_follows_the_logins_that_wait()
    {
        var page = Page();
        string Arrives(string password, string site)
        {
            Answered(page, Submit(page, password, site));
            page.Settle();
            return page.App.Browser.PendingSaves[^1].Id;
        }

        var first = Arrives("made-up-one", "one.example");
        var second = Arrives("made-up-two", "two.example");
        page.Click("pending-saves");
        Assert.True(page.Has($"save-{first}"));
        Assert.True(page.Has($"save-{second}"));

        page.Click($"save-{first}");
        page.WaitFor(() => _source.Created.Count == 1);
        Assert.Equal("made-up-one", _source.Created[0].Edit.Password);
        Assert.Contains("1 login to save", page.ById("pending-saves").TextContent);
        Assert.False(page.Has($"save-{first}"));
        Assert.True(page.Has($"save-{second}"));

        var third = Arrives("made-up-three", "three.example");
        Assert.True(page.Has($"save-{third}"));

        // Another password for the same login takes the place of the one before: as many wait as before.
        var again = Arrives("made-up-four", "three.example");
        Assert.False(page.Has($"save-{third}"));
        Assert.True(page.Has($"save-{again}"));

        page.Click($"save-{second}");
        page.WaitFor(() => _source.Created.Count == 2);
        Assert.Equal("made-up-two", _source.Created[1].Edit.Password);
        Assert.False(page.Has($"save-{second}"));
        Assert.True(page.Has($"save-{again}"));
    }

    // Opens the list with one login in it, whose id it returns.
    string Open(PageHost page, string password, string site)
    {
        Assert.Equal("pending", Answered(page, Submit(page, password, site)).Value);
        page.Settle();
        page.Click("pending-saves");
        return Assert.Single(page.App.Browser.PendingSaves).Id;
    }

    static VaultItem Shop(string id, bool reprompt = false) => new()
    {
        Id = id, AccountId = "one", Name = "Shop " + id, Username = "new@shop.example", Password = "made-up-old",
        Uris = ["https://shop.example"], Reprompt = reprompt,
    };

    [Fact]
    public void With_several_logins_the_list_asks_which_one_to_update()
    {
        _source.Add(Shop("c"));
        _source.Add(Shop("d", reprompt: true));
        var page = Page();
        var id = Open(page, "made-up-new", "shop.example");
        Assert.Contains("Which login for shop.example should be updated?", page.ById("saves-dialog").TextContent);
        Assert.True(page.IsDisabled("save-" + id));
        Assert.False(page.Has("change-" + id));

        page.Pick("login-" + id, "Shop d · new@shop.example");
        Assert.Equal("Update", page.ById("save-" + id).TextContent.Trim());
        page.Click("save-" + id);

        // That one asks for the master password first, as everywhere in the app.
        page.WaitFor(() => page.Has("dialog-password"));
        Assert.Empty(_source.Updated);
        page.Type("dialog-password", Master);
        page.Click("dialog-ok");
        page.WaitFor(() => _source.Updated.Count == 1 && !page.Has("saves-dialog"));
        Assert.Equal(("d", "made-up-new"), (_source.Updated[0].Id, _source.Updated[0].Edit.Password));
    }

    [Fact]
    public void Escape_closes_an_open_choice_first_and_the_list_after_it()
    {
        _source.Add(Shop("c"));
        _source.Add(Shop("d"));
        var page = Page();
        var id = Open(page, "made-up-new", "shop.example");
        var host = page.ById("login-" + id);
        page.Click(PageHost.Descendants(host).Prepend(host).First(e => e.Role == Role.ComboBox));
        Assert.Contains(page.All(), e => e.Role == Role.Option);

        page.Window.TypeKey(PhysicalKey.Escape);
        page.Settle();
        Assert.DoesNotContain(page.All(), e => e.Role == Role.Option);
        Assert.True(page.Has("saves-dialog"));

        page.Window.TypeKey(PhysicalKey.Escape);
        page.Settle();
        Assert.False(page.Has("saves-dialog"));
        // The login still waits.
        Assert.Single(page.App.Browser.PendingSaves);
    }

    [Fact]
    public void Save_as_new_in_the_list_goes_to_the_folder_that_was_picked()
    {
        _source.Folders = [new Grouping("f1", "Home"), new Grouping("f2", "Work")];
        _source.Add(Shop("c"));
        _source.Add(Shop("d"));
        var page = Page();
        var id = Open(page, "made-up-new", "shop.example");

        page.Pick("login-" + id, "Save as new");
        Assert.Equal("Save", page.ById("save-" + id).TextContent.Trim());
        Assert.False(page.Has("folder-" + id));
        page.Click("change-" + id);
        page.Pick("folder-" + id, "Work");
        page.Click("save-" + id);

        page.WaitFor(() => _source.Created.Count == 1 && !page.Has("saves-dialog"));
        Assert.Equal(new FolderChoice("f2"), _source.Created[0].Edit.Folder);
        Assert.Empty(_source.Updated);
    }

    [Fact]
    public void Another_destination_can_be_picked_and_taken_back()
    {
        _source.Folders = [new Grouping("f1", "Home")];
        var page = Page();
        var id = Open(page, "made-up-new", "shop.example");
        page.Click("change-" + id);
        page.Pick("folder-" + id, "Home");
        page.Click("keep-" + id);
        Assert.False(page.Has("folder-" + id));

        page.Click("save-" + id);
        page.WaitFor(() => _source.Created.Count == 1);
        Assert.Null(_source.Created[0].Edit.Folder);
    }

    [Fact]
    public void A_login_whose_folder_went_away_needs_another_one()
    {
        _source.Folders = [new Grouping("f1", "Home"), new Grouping("f2", "Work")];
        var page = Page();
        var id = Open(page, "made-up-new", "shop.example");
        _source.WriteFailure = new IOException("offline");
        page.Click("change-" + id);
        page.Pick("folder-" + id, "Work");
        page.Click("save-" + id);
        page.WaitFor(() => page.Has("problem-" + id));
        Assert.Contains("Couldn't save it.", page.ById("problem-" + id).TextContent);

        _source.WriteFailure = null;
        _source.Folders = [new Grouping("f1", "Home")];
        _source.Change();
        page.Settle();
        Assert.True(page.IsDisabled("save-" + id));
        Assert.Contains("Choose another folder.", page.ById("pending-" + id).TextContent);

        page.Pick("folder-" + id, "Home");
        page.Click("save-" + id);
        page.WaitFor(() => _source.Created.Count == 1 && !page.Has("saves-dialog"));
        Assert.Equal(new FolderChoice("f1"), _source.Created[0].Edit.Folder);
    }

    [Fact]
    public void An_update_whose_login_went_away_is_only_saved_as_new_on_purpose()
    {
        _source.Add(Shop("c"));
        var page = Page();
        var id = Open(page, "made-up-new", "shop.example");
        Assert.Equal("Update", page.ById("save-" + id).TextContent.Trim());

        _source.Entries.RemoveAll(item => item.Id == "c");
        _source.Change();
        page.Settle();
        Assert.Contains("was changed or removed", page.ById("pending-" + id).TextContent);
        Assert.Equal("Save as new", page.ById("save-" + id).TextContent.Trim());

        page.Click("save-" + id);
        page.WaitFor(() => _source.Created.Count == 1 && !page.Has("saves-dialog"));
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
        Assert.Equal("Waiting for the extension", State(page, "firefox"));
        Assert.Single(_registry.Keys);

        // Off but still registered: the app goes on answering, to say that it is off.
        page.Click("browser-enabled");
        Assert.True(_channel.Listening);
        Assert.Equal("The browser extension is turned off above", State(page, "firefox"));

        page.Click("disconnect-firefox");
        Assert.Empty(_registry.Keys);
        Assert.False(_channel.Listening);
    }

    [Fact]
    public void A_browser_is_connected_only_once_its_extension_has_called()
    {
        var page = Page();
        page.OpenSettings(SettingsSection.Browser);
        Assert.False(page.Has("extension-steps"));
        page.Click("connect-edge");
        Assert.Equal("Waiting for the extension", State(page, "edge"));

        Call(page, @"C:\Program Files\Mozilla Firefox\firefox.exe");
        Call(page, @"C:\made-up\other.exe");
        Call(page, null);
        Assert.Equal("Waiting for the extension", State(page, "edge"));
        Assert.True(page.Has("extension-steps"));

        Call(page, Edge);
        Assert.Equal("Connected", State(page, "edge"));
        Assert.Equal("Not connected", State(page, "firefox"));
        Assert.False(page.Has("extension-steps"));
        Assert.False(page.Has("extension-get"));

        page.Click("disconnect-edge");
        Assert.Equal("Not connected", State(page, "edge"));
        page.Click("connect-edge");
        Assert.Equal("Waiting for the extension", State(page, "edge"));
        Assert.True(page.Has("extension-steps"));
    }

    [Fact]
    public void Only_the_first_call_of_a_browser_draws_the_page_again()
    {
        var page = Page();
        Call(page, Edge);
        var revision = page.App.Revision;
        Call(page, Edge);
        Call(page, @"C:\another folder\msedge.exe");
        Call(page, @"C:\made-up\other.exe");
        Assert.Equal(revision, page.App.Revision);
    }

    [Fact]
    public void An_extension_that_calls_while_it_is_turned_off_is_remembered()
    {
        var page = Page(enabled: false);
        page.OpenSettings(SettingsSection.Browser);
        page.Click("connect-edge");
        Assert.False(page.App.BrowserEnabled);
        Assert.Equal("The browser extension is turned off above", State(page, "edge"));
        Assert.True(page.Has("extension-steps"));

        Assert.False(Call(page, Edge).Ok);
        Assert.Equal("The browser extension is turned off above", State(page, "edge"));
        Assert.False(page.Has("extension-steps"));

        page.Click("browser-enabled");
        Assert.Equal("Connected", State(page, "edge"));
    }

    [Fact]
    public void Edge_gets_the_extension_from_its_store()
    {
        var page = Page();
        page.OpenSettings(SettingsSection.Browser);
        page.Click("connect-edge");
        Assert.Contains("Press \"Get it for Microsoft Edge\"", page.ById("extension-steps-edge").TextContent);
        Assert.False(page.Has("extension-steps-chromium"));
        Assert.False(page.Has("extension-get"));

        page.Click("extension-store-edge");
        var store = Assert.Single(page.Platform.HeadlessLauncher.LaunchUriCalls);
        // AwAUI opens no scheme of a browser, such as microsoft-edge.
        Assert.Equal(Uri.UriSchemeHttps, store.Scheme);
        // The host answers the very extension that the page installs.
        Assert.Contains(store.OriginalString.Split('/')[^1], NativeHost.StoreExtensionIds);

        Call(page, Edge);
        Assert.False(page.Has("extension-steps-edge"));
    }

    [Fact]
    public void The_steps_name_the_waiting_browsers_and_the_button_opens_the_downloads()
    {
        var page = Page();
        page.OpenSettings(SettingsSection.Browser);
        page.Click("connect-vivaldi");
        Assert.Contains("open vivaldi://extensions and", page.ById("extension-steps-chromium").TextContent);
        Assert.False(page.Has("extension-steps-firefox"));

        page.Click("connect-brave");
        page.Click("connect-edge");
        page.Click("connect-firefox");
        var chromium = page.ById("extension-steps-chromium").TextContent;
        Assert.StartsWith("Brave, Vivaldi", chromium);
        Assert.Contains("open brave://extensions / vivaldi://extensions and", chromium);
        Assert.Contains("about:debugging", page.ById("extension-steps-firefox").TextContent);

        Call(page, @"C:\made-up\vivaldi.exe");
        Assert.DoesNotContain("vivaldi", page.ById("extension-steps-chromium").TextContent, StringComparison.OrdinalIgnoreCase);

        page.Click("extension-get");
        Assert.Equal(UpdateFeed.Page, Assert.Single(page.Platform.HeadlessLauncher.LaunchUriCalls));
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

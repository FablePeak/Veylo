using AwAUI.Headless;
using AwAUI.Platform;
using Veylo.Bridge;
using Veylo.State;
using Veylo.Tray;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

/// <summary>What the notification about a login that waits to be saved says, and what a click on it does.</summary>
public sealed class SaveNotificationsTests : IAsyncDisposable
{
    readonly ManualTime _clock = new();
    readonly FakeVaultSource _source = new();
    readonly HeadlessNotificationService _service = new();
    readonly AppModel _app;
    int _shown;

    public SaveNotificationsTests()
    {
        _app = new AppModel(new AppServices { Time = _clock, DemoSources = [_source], Clipboard = new FakeClipboard() });
        _app.Start();
        _app.SetBrowserEnabled(true);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    SaveNotifications Listen() => new(_app, _service, () => _shown++);

    Task SubmitAsync(string password) => _app.Browser.HandleAsync(new BridgeRequest
    {
        Command = BrowserCommands.Save,
        Url = "https://example.com/login",
        Username = "me@example.com",
        Password = password,
    });

    // What waits for the time goes on on the thread of the test, as it does on the UI thread of the app.
    async Task<HeadlessNotificationRecord> NotifiedAsync(string password)
    {
        await SubmitAsync(password);
        _clock.Advance(SaveNotices.CardTime);
        await Task.Yield();
        return Assert.Single(_service.ActiveNotifications);
    }

    [Fact]
    public void It_names_the_site_and_the_username_but_not_the_password() => UiThread.Run(async () =>
    {
        using var notifications = Listen();
        var notice = await NotifiedAsync("made-up-new");

        Assert.Equal("Save the login for example.com?", notice.Title);
        Assert.StartsWith("me@example.com · ", notice.Body);
        Assert.Equal([("save", "Save"), ("discard", "Discard")], notice.Actions.Select(action => (action.Id, action.Title)));
        Assert.DoesNotContain("made-up-new", notice.Title + notice.Subtitle + notice.Body + notice.Payload);
    });

    [Fact]
    public void Its_buttons_answer_and_take_it_back() => UiThread.Run(async () =>
    {
        using var notifications = Listen();
        var notice = await NotifiedAsync("made-up-new");

        Assert.True(_service.SimulateActivate(notice.Id, "save"));
        Assert.Equal("made-up-new", Assert.Single(_source.Created).Edit.Password);
        Assert.Empty(_app.Browser.PendingSaves);
        Assert.Empty(_service.ActiveNotifications);

        var other = await NotifiedAsync("made-up-other");
        Assert.True(_service.SimulateActivate(other.Id, "discard"));
        Assert.Single(_source.Created);
        Assert.Empty(_app.Browser.PendingSaves);
        Assert.Empty(_service.ActiveNotifications);
        Assert.Equal(0, _shown);
    });

    [Fact]
    public void A_click_beside_the_buttons_opens_the_list() => UiThread.Run(async () =>
    {
        using var notifications = Listen();
        var notice = await NotifiedAsync("made-up-new");

        Assert.True(_service.SimulateActivate(notice.Id));
        Assert.Equal(1, _shown);
        Assert.True(_app.SavesOpen);
        Assert.Single(_app.Browser.PendingSaves);
    });

    [Fact]
    public void With_several_logins_to_update_the_choice_is_made_in_the_list() => UiThread.Run(async () =>
    {
        _source.Add(Login("a"));
        _source.Add(Login("b"));
        using var notifications = Listen();
        var notice = await NotifiedAsync("made-up-new");

        Assert.Equal("Which login for example.com should be updated?", notice.Title);
        Assert.Equal(["discard"], notice.Actions.Select(action => action.Id));
    });

    [Fact]
    public void An_update_of_a_login_that_changed_since_opens_the_list_instead() => UiThread.Run(async () =>
    {
        _source.Add(Login("a"));
        using var notifications = Listen();
        var notice = await NotifiedAsync("made-up-new");
        Assert.Equal("Update", notice.Actions[0].Title);

        _source.Entries[0] = _source.Entries[0] with { Revised = DateTimeOffset.UnixEpoch };
        Assert.True(_service.SimulateActivate(notice.Id, "save"));
        Assert.Empty(_source.Updated);
        Assert.Empty(_source.Created);
        Assert.Equal(1, _shown);
        Assert.True(_app.SavesOpen);
    });

    static VaultItem Login(string id) => new()
    {
        Id = id,
        AccountId = "one",
        Name = "Example " + id,
        Username = "me@example.com",
        Password = "made-up-one",
        Uris = ["https://example.com"],
    };

    [Fact]
    public void Those_left_from_before_go_at_the_start_and_its_own_at_the_end() => UiThread.Run(async () =>
    {
        await _service.ShowAsync(new NotificationRequest { Id = "login-save-old", Title = "Old" });

        var notifications = Listen();
        Assert.Empty(_service.ActiveNotifications);

        var notice = await NotifiedAsync("made-up-new");
        notifications.Dispose();
        Assert.Empty(_service.ActiveNotifications);

        // Shown again by hand: nobody listens any more.
        await _service.ShowAsync(new NotificationRequest { Id = notice.Id, Title = "Again" });
        _service.SimulateActivate(notice.Id);
        Assert.Equal(0, _shown);
    });
}

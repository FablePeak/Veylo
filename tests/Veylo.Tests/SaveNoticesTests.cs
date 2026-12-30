using Veylo.Browser;
using Veylo.Tray;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

/// <summary>When a login that waits to be saved gets a notification beside the card on its page.</summary>
public sealed class SaveNoticesTests
{
    readonly ManualTime _clock = new();
    readonly List<string> _shown = [];
    readonly List<string> _closed = [];
    readonly SaveNotices _notices;
    readonly PendingLoginSave _first = Save("first");
    readonly PendingLoginSave _second = Save("second");

    public SaveNoticesTests() => _notices = new SaveNotices(
        _clock,
        (save, _) =>
        {
            _shown.Add(save.Id);
            return Task.CompletedTask;
        },
        _closed.Add);

    static PendingLoginSave Save(string username) => new()
    {
        Scheme = "https",
        Host = "shop.test",
        Username = username,
        Password = "made-up",
        Destination = new SaveDestination("one"),
    };

    // What waits for the time goes on on the thread of the test, as it does on the UI thread of the app.
    async Task WaitAsync(TimeSpan time)
    {
        _clock.Advance(time);
        await Task.Yield();
    }

    [Fact]
    public void A_login_that_no_card_asks_about_is_shown_after_the_time_for_the_card() => UiThread.Run(async () =>
    {
        var moment = TimeSpan.FromMilliseconds(1);
        _notices.Follow([_first]);
        await WaitAsync(SaveNotices.CardTime - moment);
        Assert.Empty(_shown);

        // Another login does not start the time of the first one again.
        _notices.Follow([_first, _second]);
        await WaitAsync(moment);
        Assert.Equal([_first.Id], _shown);

        await WaitAsync(SaveNotices.CardTime);
        Assert.Equal([_first.Id, _second.Id], _shown);
        Assert.Empty(_closed);
    });

    [Fact]
    public void A_card_or_an_answer_in_time_leaves_no_notification() => UiThread.Run(async () =>
    {
        _notices.Follow([_first, _second]);
        _notices.Follow([_first with { IsOnPage = true }]);
        await WaitAsync(SaveNotices.CardTime * 2);

        Assert.Empty(_shown);
        Assert.Empty(_closed);
    });

    [Fact]
    public void A_login_is_quiet_while_it_is_saved_and_shown_again_when_that_failed() => UiThread.Run(async () =>
    {
        _notices.Follow([_first]);
        await WaitAsync(SaveNotices.CardTime);
        _notices.Follow([_first with { IsSaving = true }]);
        Assert.Equal([_first.Id], _closed);

        await WaitAsync(SaveNotices.CardTime);
        Assert.Single(_shown);
        _notices.Follow([_first]);
        await WaitAsync(SaveNotices.CardTime);
        Assert.Equal([_first.Id, _first.Id], _shown);
    });

    [Fact]
    public void A_card_or_an_answer_that_comes_later_takes_the_notification_back() => UiThread.Run(async () =>
    {
        _notices.Follow([_first, _second]);
        await WaitAsync(SaveNotices.CardTime);
        Assert.Equal(2, _shown.Count);

        _notices.Follow([_first with { IsOnPage = true }]);
        Assert.Equal(_shown.Order(), _closed.Order());

        _notices.Follow([]);
        Assert.Equal(2, _closed.Count);
    });
}

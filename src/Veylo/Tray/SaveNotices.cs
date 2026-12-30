using Veylo.Browser;

namespace Veylo.Tray;

/// <summary>
/// Which logins waiting to be saved get a notification: those that no card on their page asks about. The card gets the
/// first chance, so that the same question does not come twice. Call it on the UI thread.
/// </summary>
/// <param name="show">Shows the notification of a login, unless it is withdrawn before that.</param>
/// <param name="close">Takes back the notification of the login with that id.</param>
sealed class SaveNotices(TimeProvider time, Func<PendingLoginSave, CancellationToken, Task> show, Action<string> close)
{
    /// <summary>Enough for a redirect to finish and for the card on the next page to say that it is there.</summary>
    public static readonly TimeSpan CardTime = TimeSpan.FromSeconds(3);

    readonly Dictionary<string, CancellationTokenSource> _notices = [with(StringComparer.Ordinal)];
    readonly HashSet<string> _shown = [with(StringComparer.Ordinal)];

    /// <summary>Follows the list: a login that is new in it, was answered, is being saved, or is asked about on its page.</summary>
    public void Follow(IReadOnlyList<PendingLoginSave> waiting)
    {
        var wanted = waiting.Where(save => save is { IsOnPage: false, IsSaving: false }).ToDictionary(save => save.Id, StringComparer.Ordinal);
        foreach (var id in _notices.Keys.Where(id => !wanted.ContainsKey(id)).ToList()) Withdraw(id);
        foreach (var (id, save) in wanted)
        {
            if (_notices.ContainsKey(id)) continue;
            var notice = new CancellationTokenSource();
            _notices[id] = notice;
            _ = ShowLaterAsync(save, notice.Token);
        }
    }

    async Task ShowLaterAsync(PendingLoginSave save, CancellationToken withdrawn)
    {
        await Task.Delay(CardTime, time, withdrawn)
            .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (withdrawn.IsCancellationRequested) return;
        _shown.Add(save.Id);
        await show(save, withdrawn);
    }

    void Withdraw(string id)
    {
        if (!_notices.Remove(id, out var notice)) return;
        notice.Cancel();
        notice.Dispose();
        if (_shown.Remove(id)) close(id);
    }
}

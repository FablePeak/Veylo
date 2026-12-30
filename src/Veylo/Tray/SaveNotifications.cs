using AwAUI.Platform;
using Veylo.Browser;
using Veylo.State;

namespace Veylo.Tray;

/// <summary>
/// Notifies about the logins that wait to be saved while no card on their page asks about them, and takes the answer
/// from the notification. Use it on the UI thread.
/// </summary>
sealed class SaveNotifications : IDisposable
{
    readonly AppModel _app;
    readonly NotificationService _service;
    readonly Action _showMain;
    readonly SaveNotices _notices;

    public SaveNotifications(AppModel app, NotificationService service, Action showMain)
    {
        _app = app;
        _service = service;
        _showMain = showMain;
        _notices = new SaveNotices(
            app.Services.Time,
            (save, withdrawn) => QuietlyAsync(() => NotifyAsync(save.Id, withdrawn)),
            save => _ = QuietlyAsync(() => service.CloseAsync(NotificationId(save))));
        service.Activated += OnActivated;
        app.Browser.PendingSavesChanged += Follow;
        // Those of a run that ended without closing them: nothing waits for their answer any more.
        _ = QuietlyAsync(service.ClearAllAsync);
        Follow();
    }

    void Follow() => _notices.Follow(_app.Browser.PendingSaves);

    PendingLoginSave? Waiting(string id) => _app.Browser.PendingSaves.FirstOrDefault(save => save.Id == id);

    // Names only: a notification can be read over a shoulder and stays in the list of Windows.
    async Task NotifyAsync(string id, CancellationToken withdrawn)
    {
        if (await _service.GetPermissionAsync() == NotificationPermission.NotDetermined)
        {
            await _service.RequestPermissionAsync();
        }

        // As the login is now: some time went by since it was submitted.
        if (withdrawn.IsCancellationRequested || Waiting(id) is not { } save) return;
        var text = _app.Text;
        var request = new NotificationRequest
        {
            Id = NotificationId(save.Id),
            Title = save.Title(text),
            Body = save.Username.Length > 0 ? save.Username + " · " + text.FromYourBrowser(save.Host) : text.FromYourBrowser(save.Host),
        };
        if (_service.Capabilities.HasFlag(NotificationCapabilities.Actions))
        {
            // Which login to update is chosen in the list, which a click on the notification opens.
            if (save.ActionFor(null) is not null) request.Actions.Add(new NotificationAction("save", save.Verb(text)));
            request.Actions.Add(new NotificationAction("discard", text.Discard));
        }

        await _service.ShowAsync(request, CancellationToken.None);
    }

    // A click on the notification, or on one of its buttons.
    void OnActivated(NotificationActivatedEventArgs args)
    {
        if (_app.Browser.PendingSaves.FirstOrDefault(save => NotificationId(save.Id) == args.NotificationId) is not { } save) return;
        if (args.ActionId == "discard") _app.AnswerSave(save, keep: false);
        // Not when the login it was for has changed since: then there is a choice to make after all.
        else if (args.ActionId == "save" && save.ActionFor(null) is not null) _app.AnswerSave(save, keep: true);
        else
        {
            _showMain();
            _app.ShowSaves(true);
        }
    }

    static string NotificationId(string save) => "login-save-" + save;

    static async Task QuietlyAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception error)
        {
            // The list in the app has it either way.
            System.Diagnostics.Debug.WriteLine(error.GetType().Name);
        }
    }

    public void Dispose()
    {
        _app.Browser.PendingSavesChanged -= Follow;
        _service.Activated -= OnActivated;
        // Nobody is left to answer them.
        _notices.Follow([]);
    }
}

using System.Text;
using System.Text.Json;
using Veylo.Bridge;
using Veylo.Browser;

namespace Veylo.State;

/// <summary>The browser extension: its settings, the app's end of the pipe, and what waits for the user.</summary>
public sealed partial class AppModel
{
    /// <summary>A question nobody answers is a no.</summary>
    static readonly TimeSpan ApprovalLimit = TimeSpan.FromMinutes(2);

    SynchronizationContext? _browserUi;
    bool _browserListening;

    // The programs whose extension has called since the app started, and the id of the browser each one is.
    readonly Dictionary<string, string> _heardBrowsers = [with(StringComparer.OrdinalIgnoreCase)];

    public BrowserBridge Browser { get; private set; } = null!;

    public bool BrowserEnabled => _settings.BrowserEnabled;

    public bool BrowserAutoShow => _settings.BrowserAutoShow;

    public bool BrowserCopyTotp => _settings.BrowserCopyTotp;

    public int BrowserApprovalSeconds => _settings.BrowserApprovalSeconds;

    public void SetBrowserAutoShow(bool show) => Change(_settings with { BrowserAutoShow = show });

    public void SetBrowserCopyTotp(bool copy) => Change(_settings with { BrowserCopyTotp = copy });

    public void SetBrowserApprovalSeconds(int seconds)
    {
        if (seconds == _settings.BrowserApprovalSeconds) return;
        Change(_settings with { BrowserApprovalSeconds = seconds });
        // What was approved under the old time does not outlast it, "until a lock" least of all.
        Browser.ForgetApprovals();
    }

    public void SetBrowserEnabled(bool enabled)
    {
        Change(_settings with { BrowserEnabled = enabled });
        // Nothing approved while it was on outlasts turning it off.
        if (!enabled) Browser.Clear();
        ListenForBrowser();
    }

    /// <summary>True when the app should answer the browser and cannot: another copy does.</summary>
    public bool BrowserChannelTaken { get; private set; }

    /// <summary>Starts answering the browser, when that is turned on or a browser is connected. Call it on the UI thread.</summary>
    public void StartBrowser()
    {
        _browserUi = SynchronizationContext.Current;
        ListenForBrowser();
    }

    // With the connection turned off but a browser still registered, the app answers, to say that it is off.
    void ListenForBrowser()
    {
        if (_services.BrowserChannel is not { } channel) return;
        var wanted = BrowserEnabled || IsBrowserRegistered();
        if (wanted == _browserListening) return;
        if (wanted) RefreshBrowserHost();
        _browserListening = wanted && channel.Start(AnswerBrowserAsync);
        BrowserChannelTaken = wanted && !_browserListening;
        if (!wanted) channel.Stop();
        Touch();
    }

    void RefreshBrowserHost()
    {
        try
        {
            _services.BrowserRegistrar?.Refresh();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // The host that is there goes on working.
        }
    }

    bool IsBrowserRegistered()
    {
        try
        {
            return _services.BrowserRegistrar?.IsAnyConnected() == true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    // A request arrives on a thread of the pipe; the vault is only touched on the UI thread.
    Task<byte[]> AnswerBrowserAsync(byte[] request, CancellationToken cancellationToken)
    {
        if (_browserUi is not { } ui) return Browser.AnswerAsync(request, cancellationToken);

        var reply = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        ui.Post(async _ =>
        {
            try
            {
                reply.TrySetResult(await Browser.AnswerAsync(request, cancellationToken));
            }
            catch (OperationCanceledException)
            {
                reply.TrySetCanceled(cancellationToken);
            }
            catch (Exception)
            {
                // The request and the reply carry secrets, so nothing of the failure is passed on.
                reply.TrySetResult(
                    JsonSerializer.SerializeToUtf8Bytes(BridgeReply.Failure(Text.BrowserNoAnswer), BridgeJson.Default.BridgeReply));
            }
        }, null);
        return reply.Task;
    }

    /// <summary>Registers or unregisters a browser.</summary>
    /// <returns>False when the registry or the folder of the app did not allow it.</returns>
    public bool SetBrowserConnection(ConnectableBrowser browser, bool connect)
    {
        if (_services.BrowserRegistrar is not { } registrar) return false;
        try
        {
            if (connect) registrar.Connect(browser);
            else registrar.Remove(browser);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }

        if (!connect)
        {
            foreach (var (program, id) in _heardBrowsers)
            {
                if (id == browser.Id) _heardBrowsers.Remove(program);
            }
        }

        ListenForBrowser();
        Touch();
        return true;
    }

    /// <summary>
    /// Whether the extension of that browser has called since the app started. Being registered does not show that the
    /// browser has the extension.
    /// </summary>
    public bool HasHeardFrom(ConnectableBrowser browser) => _heardBrowsers.ContainsValue(browser.Id);

    /// <summary>Remembers that a browser's extension has called.</summary>
    /// <param name="program">The path of the browser's program, as the request names it.</param>
    public void HeardFromBrowser(string? program)
    {
        // The extension calls at every page, so a program that is known already is not looked at again.
        if (BrowserIdentity.Normalized(program) is not { } path || _heardBrowsers.ContainsKey(path)) return;
        if (BrowserIdentity.Connectable(path, _services.ProgramName) is not { } browser) return;
        var isNew = !HasHeardFrom(browser);
        _heardBrowsers.Add(path, browser.Id);
        if (isNew) Touch();
    }

    /// <summary>The question a browser waits on, shown over every page.</summary>
    public BrowserApproval? Approval { get; private set; }

    /// <summary>Raised when a question appears or goes.</summary>
    public event Action? ApprovalChanged;

    /// <summary>Shows a question and waits for its answer. One is shown at a time.</summary>
    public async Task<bool> AskBrowserAsync(BrowserApproval approval)
    {
        Approval?.Deny();
        Approval = approval;
        Touch();
        ApprovalChanged?.Invoke();
        bool allowed;
        try
        {
            allowed = await approval.Answer.WaitAsync(ApprovalLimit, _services.Time);
        }
        catch (TimeoutException)
        {
            approval.Deny();
            allowed = false;
        }

        if (ReferenceEquals(Approval, approval))
        {
            Approval = null;
            Touch();
            ApprovalChanged?.Invoke();
        }

        return allowed;
    }

    /// <summary>Whether the list of logins waiting to be saved is open.</summary>
    public bool SavesOpen { get; private set; }

    public void ShowSaves(bool open)
    {
        SavesOpen = open;
        Touch();
    }

    /// <summary>
    /// Saves a waiting login or drops it, as the user chose in the app. An item that asks for the master password gets
    /// it asked first.
    /// </summary>
    /// <param name="choice">See <see cref="PendingLoginSave.ActionFor"/>.</param>
    /// <param name="destination">Where a new login goes; null leaves it where it was meant for.</param>
    public void AnswerSave(PendingLoginSave save, bool keep, string? choice = null, SaveDestination? destination = null)
    {
        var existing = keep && save.Provider is null && save.ActionFor(choice) is SaveAction.Update(var target)
            ? _sources.SelectMany(source => source.Items).FirstOrDefault(target.Matches)
            : null;
        if (existing is null) Answer();
        else UseItem(existing, Answer);

        void Answer() => _ = Browser.AnswerSaveAsync(
            save.Id, keep, destination?.AccountId, destination is null ? null : destination.FolderId ?? "", choice);
    }

    void OnPendingSavesChanged()
    {
        if (Browser.PendingSaveCount == 0) SavesOpen = false;
        Touch();
    }

    void StopBrowser()
    {
        Approval?.Deny();
        _services.BrowserChannel?.Stop();
        _browserListening = false;
    }
}

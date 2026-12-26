using AwAUI.Mvvm;
using Veylo.Crypto;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.ViewModels;

public enum AccountSection
{
    Security,
    Emergency,
    Domains,
    Events,
}

/// <summary>A question the account page asks in a dialog.</summary>
public closed record AccountDialog
{
    private AccountDialog()
    {
    }

    /// <summary>A yes or no before something that cannot be undone. The message names what it happens to.</summary>
    public sealed record Confirm(string Title, string Message, string Button, Func<Task> Action) : AccountDialog
    {
        /// <summary>Whether agreeing takes something away: the button for it is red.</summary>
        public bool Deletes { get; init; }
    }

    public sealed record TurnOff(int Provider) : AccountDialog;

    public sealed record Recovery : AccountDialog;

    public sealed record Authenticator : AccountDialog;

    public sealed record EmailTwoStep : AccountDialog;

    public sealed record ChangePassword : AccountDialog;

    public sealed record ChangeKdf : AccountDialog;

    public sealed record SignOutEverywhere : AccountDialog;

    public sealed record AddContact : AccountDialog;

    /// <param name="Key">The key whose phrase is shown: the one that gets trusted.</param>
    public sealed record ConfirmContact(EmergencyContact Contact, string Key, IReadOnlyList<string> Phrase) : AccountDialog;

    public sealed record AcceptInvite : AccountDialog;

    public sealed record TakeOver(EmergencyContact Contact) : AccountDialog;

    public sealed record TheirVault(EmergencyContact Contact, IReadOnlyList<VaultItem> Items) : AccountDialog;
}

/// <summary>
/// The page of one open account: security, emergency access, sites that share sign-ins and event logs. It holds setup
/// keys, a recovery code and another person's items, so it is dropped when the account locks.
/// </summary>
public sealed partial class AccountViewModel : ObservableObject, IDisposable
{
    readonly AppModel _app;
    bool _gone;

    public AccountViewModel(AppModel app, AccountSession session)
    {
        _app = app;
        Session = session;
    }

    public AccountSession Session { get; }

    public AppText T => _app.Text;

    public string Email => Session.Account.Email;

    /// <summary>The account locked, or the page was closed: nothing may be kept or shown any more.</summary>
    public bool IsGone => _gone || _app.Session(Session.Account.Id) != Session;

    public int Revision { get; private set; }

    public AccountSection Section { get; private set; }

    public AccountDialog? Dialog { get; private set; }

    /// <summary>True while a dialog's command runs.</summary>
    public bool Busy { get; private set; }

    /// <summary>What went wrong in the dialog.</summary>
    public string Error { get; private set; } = "";

    /// <summary>What went wrong on the page itself.</summary>
    public string Problem { get; private set; } = "";

    /// <summary>What a command did, when that is not plain from the page.</summary>
    public string Done { get; private set; } = "";

    public void Dispose()
    {
        _gone = true;
        Forget();
    }

    public async Task ShowAsync(AccountSection section)
    {
        Close();
        Section = section;
        Problem = "";
        Done = "";
        Touch();
        switch (section)
        {
            case AccountSection.Security:
                await LoadSecurityAsync();
                break;
            case AccountSection.Emergency:
                await LoadEmergencyAsync();
                break;
            case AccountSection.Domains:
                await LoadDomainsAsync();
                break;
            case AccountSection.Events:
                break;
        }
    }

    public void Open(AccountDialog dialog)
    {
        Forget();
        Dialog = dialog;
        Error = "";
        Done = "";
        Touch();
    }

    public void Close()
    {
        Forget();
        Dialog = null;
        Error = "";
        Touch();
    }

    /// <summary>Drops what a dialog held.</summary>
    void Forget()
    {
        AuthenticatorSetup = null;
        RecoveryCode = null;
        EmailSent = false;
        _password = "";
    }

    public async Task ConfirmAsync()
    {
        if (Dialog is AccountDialog.Confirm confirm && await RunAsync(confirm.Action) && Dialog == confirm) Close();
    }

    public Task CopyAsync(string value) => _app.CopyAsync(value);

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }

    static bool IsExpected(Exception error) => error is ApiException or SessionException or CryptoException
        or AccountStoreException or CompatibilityException or OperationCanceledException or ObjectDisposedException;

    string Describe(Exception error) => error switch
    {
        CryptoException => T.CouldNotDecrypt,
        _ => T.Failure(error),
    };

    /// <summary>Runs a dialog's command, one at a time, and shows what went wrong.</summary>
    async Task<bool> RunAsync(Func<Task> work)
    {
        if (Busy || IsGone) return false;
        Busy = true;
        Error = "";
        Touch();
        try
        {
            await work();
            return true;
        }
        catch (Exception error) when (IsExpected(error))
        {
            Error = Describe(error);
            return false;
        }
        finally
        {
            Busy = false;
            Touch();
        }
    }

    /// <summary>Reads something for the page; a failure is shown there.</summary>
    async Task<T?> ReadAsync<T>(Func<Task<T>> read) where T : class
    {
        try
        {
            var value = await read();
            return IsGone ? null : value;
        }
        catch (Exception error) when (IsExpected(error))
        {
            Problem = Describe(error);
            return null;
        }
    }
}

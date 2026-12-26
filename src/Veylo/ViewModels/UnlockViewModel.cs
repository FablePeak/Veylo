using AwAUI.Mvvm;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>Opening a saved account with its master password.</summary>
public sealed class UnlockViewModel : ObservableObject
{
    readonly AppModel _app;
    string? _accountId;

    public UnlockViewModel(AppModel app) => _app = app;

    public int Revision { get; private set; }

    public IReadOnlyList<SavedAccount> Accounts => _app.LockedAccounts;

    /// <summary>The account the password is for.</summary>
    public SavedAccount? Account =>
        Accounts.FirstOrDefault(account => account.Id == _accountId) ?? Accounts.FirstOrDefault();

    public string Password { get; set; } = "";

    public bool IsBusy { get; private set; }

    public string Error { get; private set; } = "";

    /// <summary>True while the user is asked to confirm logging out.</summary>
    public bool IsConfirmingLogOut { get; private set; }

    public void Select(int index)
    {
        if (index < 0 || index >= Accounts.Count) return;
        _accountId = Accounts[index].Id;
        Password = "";
        Error = "";
        IsConfirmingLogOut = false;
        Touch();
    }

    public async Task UnlockAsync()
    {
        if (IsBusy || Password.Length == 0 || Account is not { } account) return;
        IsBusy = true;
        Error = "";
        Touch();
        try
        {
            if (await _app.UnlockAsync(account.Id, Password)) Password = "";
            else Error = _app.Text.WrongMasterPassword;
        }
        catch (Exception)
        {
            Error = _app.Text.SomethingWentWrong;
        }
        finally
        {
            IsBusy = false;
            Touch();
        }
    }

    public void AskToLogOut(bool ask)
    {
        IsConfirmingLogOut = ask;
        Touch();
    }

    public async Task LogOutAsync()
    {
        if (Account is not { } account) return;
        try
        {
            await _app.LogOutAsync(account.Id);
            Password = "";
            Error = "";
        }
        catch (Exception)
        {
            Error = _app.Text.SomethingWentWrong;
        }

        IsConfirmingLogOut = false;
        Touch();
    }

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}

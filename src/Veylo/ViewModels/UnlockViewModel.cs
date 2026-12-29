using System.ComponentModel;
using AwAUI.Mvvm;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>Opening a saved account with its master password.</summary>
public sealed class UnlockViewModel : ObservableObject, IDisposable
{
    readonly AppModel _app;
    // Picked by hand; it stays picked for the next lock.
    string? _accountId;
    // On the screen, only while the screen is open: another account that locks meanwhile must not take its place.
    string? _shownId;
    bool _preferPassword;

    // Made while the page is drawn, so nothing is raised here.
    public UnlockViewModel(AppModel app)
    {
        _app = app;
        RememberShown();
        app.PropertyChanged += OnAppChanged;
    }

    public int Revision { get; private set; }

    public IReadOnlyList<SavedAccount> Accounts => _app.LockedAccounts;

    /// <summary>The account the password is for.</summary>
    public SavedAccount? Account => Locked(_shownId) ?? Locked(_accountId) ?? Accounts.FirstOrDefault();

    public string Password { get; set => Type(ref field, value); } = "";

    public string Pin { get; set => Type(ref field, value); } = "";

    /// <summary>True when the account has a PIN.</summary>
    public bool HasPin => _app.CanUsePin && Account is { } account && _app.IsPinEnabled(account.Id);

    public bool HasHello => Account is { } account && _app.IsHelloEnabled(account.Id);

    /// <summary>True when the PIN is asked for rather than the master password.</summary>
    public bool UsesPin => HasPin && !_preferPassword;

    public bool IsBusy { get; private set; }

    public string Error { get; private set; } = "";

    /// <summary>True while the user is asked to confirm logging out.</summary>
    public bool IsConfirmingLogOut { get; private set; }

    public void Select(int index)
    {
        if (IsBusy || index < 0 || index >= Accounts.Count) return;
        _accountId = _shownId = Accounts[index].Id;
        _preferPassword = false;
        Clear();
        Touch();
    }

    /// <summary>Changes between the PIN and the master password.</summary>
    public void SwitchMethod()
    {
        _preferPassword = !_preferPassword;
        Password = "";
        Pin = "";
        Error = "";
        Touch();
    }

    public async Task UnlockHelloAsync()
    {
        if (IsBusy || !HasHello || Account is not { } account) return;
        IsBusy = true;
        Password = Pin = Error = "";
        IsConfirmingLogOut = false;
        Touch();
        try
        {
            if (!await _app.UnlockWithHelloAsync(account.Id)) Error = _app.Text.HelloFailed;
        }
        catch (OperationCanceledException) { }
        catch (Exception) { Error = _app.Text.HelloFailed; }
        finally
        {
            IsBusy = false;
            Touch();
        }
    }

    public async Task UnlockAsync()
    {
        var pin = UsesPin;
        if (IsBusy || Account is not { } account) return;
        if ((pin ? Pin : Password).Length == 0)
        {
            Error = pin ? _app.Text.EnterPin : _app.Text.EnterMasterPassword;
            Touch();
            return;
        }

        IsBusy = true;
        Error = "";
        Touch();
        try
        {
            if (pin) await UnlockWithPinAsync(account.Id);
            else if (await _app.UnlockAsync(account.Id, Password)) Password = "";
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

    async Task UnlockWithPinAsync(string accountId)
    {
        var result = await _app.UnlockWithPinAsync(accountId, Pin);
        Pin = "";
        Error = result switch
        {
            PinResult.Unlocked => "",
            PinResult.Wrong wrong => _app.Text.WrongPin(wrong.TriesLeft),
            PinResult.Erased => _app.Text.PinErased,
            PinResult.NotSet => _app.Text.PinGone,
        };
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

    public void Dispose() => _app.PropertyChanged -= OnAppChanged;

    void OnAppChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppModel.Revision)) return;
        var open = _app.Phase is AppPhase.Locked;
        var gone = _shownId is { } shown && _app.Accounts.All(account => account.Id != shown);
        if (gone) _preferPassword = false;
        // What was typed, told and asked was about one account, while the screen was open. It is emptied on opening
        // too: a log-out can fail after the screen was left.
        if (gone || !open || _shownId is null) Clear();
        RememberShown();
        if (open) Touch();
    }

    void RememberShown() => _shownId = _app.Phase is AppPhase.Locked ? Account?.Id : null;

    SavedAccount? Locked(string? id) => Accounts.FirstOrDefault(account => account.Id == id);

    void Clear()
    {
        Password = "";
        Pin = "";
        Error = "";
        IsConfirmingLogOut = false;
    }

    // The page is drawn again on every change: a box says nothing when its text is back at what was drawn last, so a
    // text that was typed and cleared would otherwise stay here.
    void Type(ref string text, string value)
    {
        if (text == value) return;
        text = value;
        Touch();
    }

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}

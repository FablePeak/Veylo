using System.Security.Cryptography;
using AwAUI.Mvvm;
using Veylo.Crypto;
using Veylo.State;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.ViewModels;

public enum ServerKind
{
    BitwardenUs,
    BitwardenEu,
    SelfHosted,
}

/// <summary>What the check of the typed server address found.</summary>
public closed record ServerStatus
{
    private ServerStatus()
    {
    }

    public sealed record Unknown : ServerStatus;

    public sealed record Checking : ServerStatus;

    public sealed record Reachable(string Server) : ServerStatus;

    public sealed record Unreachable : ServerStatus;
}

/// <summary>Signing in: password, two-step, new-device verification, single sign-on and another device.</summary>
public sealed class SignInViewModel : ObservableObject, IDisposable
{
    const string AccessCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
    const string AuthenticatorProvider = "0";
    static readonly TimeSpan CheckDelay = TimeSpan.FromMilliseconds(450);
    static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);
    /// <summary>As long as Bitwarden keeps a request.</summary>
    static readonly TimeSpan ApprovalTime = TimeSpan.FromMinutes(15);

    readonly AppModel _app;
    VaultClient? _client;
    IReadOnlyList<byte[]> _clientCertificates = [];
    ServerEnvironment? _clientEnvironment;
    IReadOnlyList<CustomHeader> _clientHeaders = [];
    IReadOnlyList<CustomHeader> _savedHeaders = [];
    ServerEnvironment? _savedFor;
    SsoSession? _ssoSession;
    (Uri Callback, SsoStart Start)? _ssoExchange;
    Approval? _approval;
    CancellationTokenSource? _check;
    CancellationTokenSource? _waiting;
    ServerKind _kind;
    int _begun;

    /// <summary>What another device approved. It stays while the two-step code is asked for.</summary>
    sealed record Approval(string Email, string RequestId, string AccessCode, SymmetricKeyPair UserKey);

    public SignInViewModel(AppModel app)
    {
        _app = app;
        app.SignInLeft += OnLeft;
    }

    /// <summary>What is still under way began before the user cancelled or Veylo locked: it may open or show nothing.</summary>
    bool WasLeft => _begun != _app.SignInsLeft;

    void OnLeft()
    {
        CancelWaiting();
        // A lock with no vault open leaves the page where it is, such as on the code that is being fetched.
        if (_app.Phase is AppPhase.Locked or AppPhase.Vault)
        {
            ForgetAttempt();
            Error = "";
        }

        Touch();
    }

    AppText Text => _app.Text;

    public int Revision { get; private set; }

    public ServerKind Kind
    {
        get => _kind;
        set
        {
            if (_kind == value) return;
            _kind = value;
            Status = new ServerStatus.Unknown();
            Error = "";
            Touch();
        }
    }

    public string ServerUrl { get; set => Type(ref field, value); } = "";

    public string WebVaultUrl { get; set => Type(ref field, value); } = "";

    public string ApiUrl { get; set => Type(ref field, value); } = "";

    public string IdentityUrl { get; set => Type(ref field, value); } = "";

    public string IconsUrl { get; set => Type(ref field, value); } = "";

    public string NotificationsUrl { get; set => Type(ref field, value); } = "";

    public string Email { get; set => Type(ref field, value); } = "";

    public string Password { get; set => Type(ref field, value); } = "";

    public string Code { get; set => Type(ref field, value); } = "";

    public string SsoIdentifier { get; set => Type(ref field, value); } = "";

    /// <summary>Extra headers this server needs, such as those of an access proxy. Kept with the account.</summary>
    public IReadOnlyList<CustomHeader> Headers { get; private set; } = [];

    public void SetHeaders(IReadOnlyList<CustomHeader> headers)
    {
        Headers = headers;
        HeadersHost = Host;
        Touch();
        _ = CheckServerAsync();
    }

    /// <summary>Where the typed headers may go: the host of your own server they were added for.</summary>
    public string? HeadersHost { get; private set; }

    /// <summary>The host of the typed server, when it is one of your own.</summary>
    public string? Host => Environment() is { IsOfficialCloud: false } environment ? environment.ApiUrl.Authority : null;

    public bool IsBusy { get; private set; }

    /// <summary>Empty when nothing went wrong.</summary>
    public string Error { get; private set; } = "";

    /// <summary>A message that is not an error, such as that the hint is on its way.</summary>
    public string Notice { get; private set; } = "";

    /// <summary>The phrase to compare while another device is asked to approve, else null.</summary>
    public IReadOnlyList<string>? DevicePhrase { get; private set; }

    public bool IsWaitingForBrowser { get; private set; }

    public ServerStatus Status { get; private set; } = new ServerStatus.Unknown();

    public bool HasCustomUrls =>
        new[] { WebVaultUrl, ApiUrl, IdentityUrl, IconsUrl, NotificationsUrl }.Any(IsFilled);

    /// <summary>Why the self-hosted addresses cannot be used, or null.</summary>
    public string? ServerProblem
    {
        get
        {
            if (Kind != ServerKind.SelfHosted) return null;
            foreach (var text in new[] { ServerUrl, WebVaultUrl, ApiUrl, IdentityUrl, IconsUrl, NotificationsUrl })
            {
                if (!IsFilled(text)) continue;
                if (ServerAddress.Parse(text) is not { } url) return Text.InvalidUrl(text.Trim());
                if (ServerAddress.IsPublicPlainHttp(url)) return Text.PlainHttpNotAllowed;
            }

            return null;
        }
    }

    /// <summary>The server the form describes, or null when it is not complete or not allowed.</summary>
    public ServerEnvironment? Environment()
    {
        if (Kind == ServerKind.BitwardenUs) return ServerEnvironment.Us;
        if (Kind == ServerKind.BitwardenEu) return ServerEnvironment.Eu;
        if (ServerProblem is not null) return null;

        var server = IsFilled(ServerUrl) ? ServerAddress.Parse(ServerUrl) : null;
        if (!HasCustomUrls) return server is null ? null : new ServerEnvironment.SelfHosted(server);

        var urls = new CustomUrls(
            server, Url(WebVaultUrl), Url(ApiUrl), Url(IdentityUrl), Url(IconsUrl), Url(NotificationsUrl));
        return urls.IsUsable ? new ServerEnvironment.Custom(urls) : null;

        static Uri? Url(string text) => IsFilled(text) ? ServerAddress.Parse(text) : null;
    }

    /// <summary>The one button of the current step.</summary>
    public Task SubmitAsync() => RunAsync(() => _app.Phase switch
    {
        AppPhase.SsoPassword => FinishSsoAsync(),
        AppPhase.TwoFactor or AppPhase.DeviceVerification when Code.Trim().Length == 0 => Tell(Text.EnterCode),
        AppPhase.TwoFactor => SignInAsync(Code.Trim(), newDeviceCode: null),
        AppPhase.DeviceVerification => SignInAsync(twoStepCode: null, Code.Trim()),
        AppPhase.Login or AppPhase.Locked or AppPhase.Vault => SignInAsync(null, null),
    });

    public Task ResendCodeAsync() => RunAsync(() => SignInAsync(null, null));

    public Task SingleSignOnAsync() => RunAsync(async () =>
    {
        if (_app.Services.Sso is not { } browser || Client() is not { } client) return;
        var cancel = NewWait();
        var start = await client.BeginSsoAsync(SsoIdentifier.Trim(), cancel);
        IsWaitingForBrowser = true;
        Touch();
        try
        {
            var callback = await browser.AuthorizeAsync(start.AuthorizeUrl, cancel);
            await ExchangeSsoAsync(client, callback, start, twoFactor: null);
        }
        finally
        {
            IsWaitingForBrowser = false;
        }
    });

    public Task SignInWithDeviceAsync() => RunAsync(async () =>
    {
        if (EmailOrTell() is not { } email || Client() is not { } client) return;

        var cancel = NewWait();
        using var key = RsaPrivateKey.Generate();
        var publicKey = key.PublicKeySpki();
        var accessCode = RandomNumberGenerator.GetString(AccessCodeAlphabet, 25);
        var time = _app.Services.Time;
        try
        {
            string id;
            try
            {
                id = await client.RequestSignInAsync(email, publicKey, accessCode, cancel);
            }
            catch (ApiException refused) when (refused.Error is ApiError.Http { Status: 400 or 404 })
            {
                // Nobody was asked: the server takes requests only from a device that signed in to the account before.
                Error = Text.DeviceNotKnown;
                return;
            }

            DevicePhrase = Fingerprint.Phrase(publicKey, Kdf.NormalizedEmail(email));
            Touch();

            var deadline = time.GetUtcNow() + ApprovalTime;
            string? wrappedKey;
            while (true)
            {
                await Task.Delay(PollInterval, time, cancel);
                var (approved, answer) = await client.SignInResponseAsync(id, accessCode, cancel);
                if (approved == true && answer is not null)
                {
                    wrappedKey = answer;
                    break;
                }

                if (approved == false || time.GetUtcNow() >= deadline)
                {
                    Error = Text.SignInNotApproved;
                    return;
                }
            }

            ForgetApproval();
            _approval = new Approval(email, id, accessCode, SymmetricKeyPair.FromCombined(key.Decrypt(wrappedKey)));
            await UseApprovalAsync(client, _approval, twoFactor: null, cancel);
        }
        catch (ApiException failure) when (failure.Error is ApiError.Http http)
        {
            // A request that was turned down or has run out is gone from some servers.
            Error = http.Status is 400 or 404 ? Text.SignInNotApproved : Text.Error(http);
        }
        finally
        {
            DevicePhrase = null;
        }
    });

    async Task UseApprovalAsync(VaultClient client, Approval approval, TwoFactorCode? twoFactor, CancellationToken cancel = default)
    {
        if (_clientEnvironment is not { } environment) return;
        var login = await client.LoginWithApprovedRequestAsync(
            approval.Email, approval.RequestId, approval.AccessCode, twoFactor, cancel);
        // The session owns the key from here on.
        _approval = null;
        await FinishAsync(new SignIn(
            environment, approval.Email, login.Kdf, login.Salt, login.ProtectedUserKey, approval.UserKey, login.RefreshToken));
    }

    public Task RequestHintAsync() => RunAsync(async () =>
    {
        if (EmailOrTell() is not { } email || Client() is not { } client) return;
        await client.RequestPasswordHintAsync(email);
        Notice = Text.HintSent;
    });

    /// <summary>Asks the typed server who it is, once the typing has stopped.</summary>
    public async Task CheckServerAsync()
    {
        _check?.Cancel();
        if (_app.IsDemo || Environment() is not { } environment)
        {
            Status = new ServerStatus.Unknown();
            Touch();
            return;
        }

        var check = _check = new CancellationTokenSource();
        Status = new ServerStatus.Checking();
        Touch();
        try
        {
            await Task.Delay(CheckDelay, _app.Services.Time, check.Token);
            using var probe = _app.MakeClient(environment, HeadersFor(environment));
            var config = await probe.ConfigAsync(check.Token);
            if (check.IsCancellationRequested) return;
            var name = config.ServerName is { Length: > 0 } server ? server : "Bitwarden";
            Status = new ServerStatus.Reachable($"{name} {config.Version}".Trim());
        }
        catch (Exception)
        {
            if (check.IsCancellationRequested) return;
            Status = new ServerStatus.Unreachable();
        }

        Touch();
    }

    /// <summary>Stops waiting for another device or the browser.</summary>
    public void CancelWaiting() => _waiting?.Cancel();

    /// <summary>Goes back from a code or the single sign-on password to the first step.</summary>
    public void Back()
    {
        CancelWaiting();
        ForgetAttempt();
        Error = "";
        _app.Show(new AppPhase.Login());
        Touch();
    }

    public void Dispose()
    {
        _app.SignInLeft -= OnLeft;
        _check?.Cancel();
        CancelWaiting();
        ForgetApproval();
        _client?.Dispose();
        _client = null;
    }

    static bool IsFilled(string text) => text.Trim() is not ("" or "https://" or "http://");

    /// <summary>The client for the form's server, kept so that the steps of one sign-in share it.</summary>
    VaultClient? Client()
    {
        if (Environment() is not { } environment)
        {
            Error = ServerProblem ?? Text.EnterValidServer;
            return null;
        }

        var headers = HeadersFor(environment);
        // A client trusts what was trusted when it was made. The list is a new one after each change.
        var certificates = _app.TrustedCertificates;
        if (_client is null || _clientEnvironment != environment || !headers.SequenceEqual(_clientHeaders)
            || _clientCertificates != certificates)
        {
            _client?.Dispose();
            _client = _app.MakeClient(environment, headers);
            _clientEnvironment = environment;
            _clientHeaders = headers;
            _clientCertificates = certificates;
        }

        return _client;
    }

    // A header can be a secret: it goes to the server it was added or saved for, never to another address.
    IReadOnlyList<CustomHeader> HeadersFor(ServerEnvironment environment)
    {
        if (environment.IsOfficialCloud) return [];
        if (Headers.Count > 0) return environment.ApiUrl.Authority == HeadersHost ? Headers : [];
        return _savedFor == environment ? _savedHeaders : [];
    }

    // Signing in again to a saved account: its server still needs the headers saved with it.
    async Task LoadSavedHeadersAsync(string email)
    {
        _savedHeaders = [];
        _savedFor = null;
        if (Headers.Count > 0 || Environment() is not { IsOfficialCloud: false } environment) return;
        _savedHeaders = await _app.HeadersAsync(SavedAccount.MakeId(environment, email));
        _savedFor = environment;
    }

    /// <summary>The typed address. Without one the button that needs it says so.</summary>
    string? EmailOrTell()
    {
        if (Email.Trim() is { Length: > 0 } email) return email;
        Error = Text.EnterEmailFirst;
        return null;
    }

    Task Tell(string error)
    {
        Error = error;
        return Task.CompletedTask;
    }

    CancellationToken NewWait()
    {
        _waiting?.Cancel();
        _waiting = new CancellationTokenSource();
        return _waiting.Token;
    }

    async Task SignInAsync(string? twoStepCode, string? newDeviceCode)
    {
        if (EmailOrTell() is not { } email) return;

        if (_ssoExchange is { } exchange && twoStepCode is not null && _client is { } waiting)
        {
            await ExchangeSsoAsync(
                waiting, exchange.Callback, exchange.Start, new TwoFactorCode(AuthenticatorProvider, twoStepCode));
            return;
        }

        if (_approval is { } approval && twoStepCode is not null && _client is { } approved)
        {
            await UseApprovalAsync(approved, approval, new TwoFactorCode(AuthenticatorProvider, twoStepCode));
            return;
        }

        if (Password.Length == 0)
        {
            Error = Text.EnterMasterPassword;
            return;
        }

        ForgetApproval();
        await LoadSavedHeadersAsync(email);
        if (Client() is not { } client || _clientEnvironment is not { } environment) return;

        var result = await client.LoginAsync(
            email,
            Password,
            twoStepCode is null ? null : new TwoFactorCode(AuthenticatorProvider, twoStepCode),
            newDeviceCode);
        await FinishAsync(new SignIn(
            environment, email, result.Kdf, result.Salt, result.ProtectedUserKey, result.UserKey, result.RefreshToken));
    }

    async Task ExchangeSsoAsync(VaultClient client, Uri callback, SsoStart start, TwoFactorCode? twoFactor)
    {
        try
        {
            _ssoSession = await client.FinishSsoAsync(callback, start, twoFactor);
        }
        catch (ApiException failure) when (failure.Error is ApiError.TwoFactorRequired)
        {
            _ssoExchange = (callback, start);
            throw;
        }

        if (WasLeft)
        {
            _ssoSession = null;
            throw new OperationCanceledException();
        }

        _ssoExchange = null;
        Email = _ssoSession.Email;
        Code = "";
        _app.Show(new AppPhase.SsoPassword(_ssoSession.Email));
    }

    async Task FinishSsoAsync()
    {
        if (_ssoSession is not { } session || _client is not { } client || _clientEnvironment is not { } environment)
        {
            return;
        }

        if (Password.Length == 0)
        {
            Error = Text.EnterMasterPassword;
            return;
        }

        var userKey = VaultClient.UnlockSso(session, Password);
        await FinishAsync(new SignIn(
            environment, session.Email, session.Kdf, session.Salt, session.ProtectedUserKey, userKey,
            session.RefreshToken));
    }

    async Task FinishAsync(SignIn signIn)
    {
        if (WasLeft)
        {
            signIn.UserKey.Dispose();
            throw new OperationCanceledException();
        }

        // The session owns the client from here on.
        var client = _client!;
        _client = null;
        await _app.FinishSignInAsync(signIn with { Headers = HeadersFor(signIn.Environment) }, client);
        ForgetAttempt();
        Email = "";
        Headers = [];
        HeadersHost = null;
    }

    void ForgetAttempt()
    {
        Password = "";
        Code = "";
        Notice = "";
        _ssoSession = null;
        _ssoExchange = null;
        ForgetApproval();
    }

    void ForgetApproval()
    {
        _approval?.UserKey.Dispose();
        _approval = null;
    }

    async Task RunAsync(Func<Task> work)
    {
        if (IsBusy) return;
        IsBusy = true;
        _begun = _app.SignInsLeft;
        Error = "";
        Notice = "";
        Touch();
        try
        {
            await work();
        }
        catch (ApiException failure)
        {
            Handle(failure.Error);
        }
        catch (CryptoException failure)
        {
            Handle(new ApiError.Crypto(failure.Error));
        }
        catch (OperationCanceledException)
        {
            // The user stopped waiting.
        }
        catch (Exception)
        {
            Error = Text.SomethingWentWrong;
        }
        finally
        {
            if (WasLeft) Error = "";
            IsBusy = false;
            Touch();
        }
    }

    void Handle(ApiError error)
    {
        if (WasLeft) return;
        switch (error)
        {
            case ApiError.TwoFactorRequired twoFactor:
                Code = "";
                _app.Show(new AppPhase.TwoFactor(twoFactor.Providers));
                break;
            case ApiError.NewDeviceVerificationRequired:
                Code = "";
                _app.Show(new AppPhase.DeviceVerification());
                break;
            // The words of the protocol, which come alone or beside a sentence in English.
            case ApiError.Http { Message: { } message } when
                message.Trim().ToLowerInvariant() is "invalid_username_or_password" or "invalid_grant":
                // Bitwarden's server says the same about a wrong code, which it only looks at after the password.
                Error = _app.Phase is AppPhase.TwoFactor ? Text.WrongCode
                    : Kind == ServerKind.SelfHosted ? Text.WrongEmailOrPassword : Text.CheckEmailPasswordAndRegion;
                break;
            case ApiError.Http { Status: >= 0, Message: { Length: > 0 } message }:
                Error = message;
                break;
            case ApiError.Crypto crypto:
                Error = crypto.Error is CryptoError.KdfOutOfBounds ? Text.UnsafeKeySettings : Text.WrongEmailOrPassword;
                break;
            default:
                Error = Text.Error(error);
                break;
        }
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

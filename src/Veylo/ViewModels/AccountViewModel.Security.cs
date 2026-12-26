using Veylo.Crypto;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.ViewModels;

public sealed partial class AccountViewModel
{
    public const int Authenticator = 0;
    public const int EmailProvider = 1;

    /// <summary>The shortest master password Bitwarden's clients accept.</summary>
    public const int MinimumPasswordLength = 12;

    string _password = "";

    public IReadOnlyList<string> Fingerprint { get; private set; } = [];

    /// <summary>Which two-step methods are on; null until read.</summary>
    public IReadOnlyDictionary<int, bool>? Providers { get; private set; }

    /// <summary>The server lets only its web vault change two-step login.</summary>
    public bool TwoStepWebOnly { get; private set; }

    public IReadOnlyList<DeviceInfo>? Devices { get; private set; }

    public bool ShowAllDevices { get; private set; }

    public AuthenticatorSetup? AuthenticatorSetup { get; private set; }

    /// <summary>The key of the last setup ran out: the one shown now replaces it in the authenticator app.</summary>
    public bool KeyReplaced { get; private set; }

    public string? RecoveryCode { get; private set; }

    public bool EmailSent { get; private set; }

    public KdfConfig Kdf => Session.Account.Kdf;

    async Task LoadSecurityAsync()
    {
        try
        {
            Fingerprint = Session.Fingerprint();
        }
        catch (Exception error) when (IsExpected(error))
        {
            Fingerprint = [];
        }

        Touch();
        await ReloadProvidersAsync();
        if (await ReadAsync(Session.DevicesAsync) is { } devices)
        {
            Devices = [.. devices.OrderByDescending(device => device.IsCurrent)
                .ThenByDescending(device => device.LastActive, StringComparer.Ordinal)];
        }

        Touch();
    }

    async Task ReloadProvidersAsync()
    {
        try
        {
            var providers = await Session.TwoFactorProvidersAsync();
            if (IsGone) return;
            Providers = providers;
        }
        catch (ApiException error) when (error.Error is ApiError.Http { Status: 403 })
        {
            TwoStepWebOnly = true;
        }
        catch (Exception error) when (IsExpected(error))
        {
            Problem = Describe(error);
        }

        Touch();
    }

    public void ShowDevices()
    {
        ShowAllDevices = true;
        Touch();
    }

    /// <summary>The web vault's two-step login settings.</summary>
    public Uri TwoStepPage => new(WebVault.TrimEnd('/') + "/#/settings/security/two-factor");

    public string WebVault => Session.Account.Environment switch
    {
        ServerEnvironment.BitwardenUs => "https://vault.bitwarden.com",
        ServerEnvironment.BitwardenEu => "https://vault.bitwarden.eu",
        ServerEnvironment.SelfHosted server => server.Base.AbsoluteUri,
        ServerEnvironment.Custom custom => (custom.Urls.WebVault ?? custom.Urls.Base)?.AbsoluteUri ?? "",
    };

    public async Task TurnOffAsync(int provider, string password)
    {
        var dialog = Dialog;
        if (await RunAsync(() => Session.DisableTwoFactorAsync(provider, password)) && Dialog == dialog)
        {
            Close();
            await ReloadProvidersAsync();
        }
    }

    public async Task ShowRecoveryCodeAsync(string password)
    {
        var dialog = Dialog;
        await RunAsync(async () =>
        {
            var code = await Session.RecoveryCodeAsync(password);
            if (!IsGone && Dialog == dialog) RecoveryCode = code ?? T.NoRecoveryCode;
        });
    }

    public async Task StartAuthenticatorAsync(string password)
    {
        var dialog = Dialog;
        await RunAsync(async () =>
        {
            var setup = await Session.AuthenticatorSetupAsync(password);
            if (IsGone || Dialog != dialog) return;
            KeyReplaced = false;
            _password = password;
            AuthenticatorSetup = setup;
        });
    }

    public async Task EnableAuthenticatorAsync(string code)
    {
        if (AuthenticatorSetup is not { } setup) return;
        var dialog = Dialog;
        var expired = false;
        var done = await RunAsync(async () =>
        {
            try
            {
                await Session.EnableAuthenticatorAsync(setup, code.Trim(), _password);
            }
            catch (ApiException error) when (error.Error.IsExpiredVerification)
            {
                // Not a wrong password: the server's token for this setup ran out. Get a new one.
                var again = await Session.AuthenticatorSetupAsync(_password);
                if (IsGone || Dialog != dialog) return;
                AuthenticatorSetup = again;
                KeyReplaced = true;
                expired = true;
            }
        });
        if (!done || expired || Dialog != dialog) return;
        Close();
        await ReloadProvidersAsync();
    }

    public async Task SendTwoStepEmailAsync(string email, string password)
    {
        var dialog = Dialog;
        await RunAsync(async () =>
        {
            await Session.SendTwoFactorEmailAsync(email.Trim(), password);
            if (IsGone || Dialog != dialog) return;
            _password = password;
            EmailSent = true;
        });
    }

    public async Task EnableTwoStepEmailAsync(string email, string code)
    {
        if (!EmailSent) return;
        var dialog = Dialog;
        if (await RunAsync(() => Session.EnableEmailTwoFactorAsync(email.Trim(), code.Trim(), _password)) && Dialog == dialog)
        {
            Close();
            await ReloadProvidersAsync();
        }
    }

    // These lock the account. The page goes with it, and the outcome shows as a notice.

    public Task ChangePasswordAsync(string current, string next, string hint) =>
        RunAsync(() => _app.ChangeMasterPasswordAsync(
            Session.Account.Id, current, next, Kdf, hint.Trim() is { Length: > 0 } text ? text : null));

    public Task ChangeKdfAsync(string password, KdfConfig kdf) =>
        RunAsync(() => _app.ChangeMasterPasswordAsync(Session.Account.Id, password, password, kdf, null));

    public Task SignOutEverywhereAsync(string password) =>
        RunAsync(() => _app.SignOutEverywhereAsync(Session.Account.Id, password));
}

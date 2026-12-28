using Veylo.Crypto;
using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.State;

public enum SecurityAction
{
    MasterPassword,
    KeySettings,
    SignOutEverywhere,
}

/// <summary>What became of a change that locked its account. A null outcome: still being sent.</summary>
public sealed record SecurityNotice(string AccountId, string Email, SecurityAction Action, SecurityOutcome? Outcome)
{
    public bool IsProblem => Outcome is not (null or SecurityOutcome.Done or SecurityOutcome.LoggedOut);
}

/// <summary>Another device waiting to be approved.</summary>
/// <param name="Phrase">The asking device's fingerprint phrase, to compare with its screen.</param>
public sealed record SignInPrompt(
    string AccountId, string Email, SignInRequest Request, IReadOnlyList<string> Phrase, bool Failed = false, bool Busy = false);

/// <summary>Account security, server settings and the sign-in requests of other devices.</summary>
public sealed partial class AppModel
{
    static readonly TimeSpan SignInCheck = TimeSpan.FromSeconds(30);

    /// <summary>How long a server keeps a sign-in request open.</summary>
    static readonly TimeSpan SignInLife = TimeSpan.FromMinutes(15);

    readonly HashSet<string> _answeredSignIns = new(StringComparer.Ordinal);
    ITimer? _signInWatch;
    bool _checkingSignIns;

    public SecurityNotice? Notice { get; private set; }

    public SignInPrompt? SignInPrompt { get; private set; }

    /// <summary>The open session of an account, or null while it is locked (and always for the sample data).</summary>
    public AccountSession? Session(string accountId) =>
        _sources.Find(source => source.Account.Id == accountId) as AccountSession;

    public void DismissNotice()
    {
        Notice = null;
        Touch();
    }

    // Changes that end every sign-in. The account is locked first: what follows asks the server, which can fail or
    // hang, and nothing of the vault stays on screen meanwhile.

    /// <param name="next">The current password again changes only the key settings.</param>
    /// <exception cref="SessionException">The current password is wrong, or the account cannot reach its server.</exception>
    public async Task<SecurityOutcome> ChangeMasterPasswordAsync(
        string accountId, string current, string next, KdfConfig kdf, string? hint)
    {
        var session = Session(accountId) ?? throw new SessionException(SessionError.Offline);
        var action = next == current ? SecurityAction.KeySettings : SecurityAction.MasterPassword;
        var send = await session.PreparePasswordChangeAsync(current, next, kdf, hint);
        return await LockAndSendAsync(session.Account, action, send);
    }

    /// <exception cref="SessionException">The password is wrong, or the account cannot reach its server.</exception>
    public async Task<SecurityOutcome> SignOutEverywhereAsync(string accountId, string password)
    {
        var session = Session(accountId) ?? throw new SessionException(SessionError.Offline);
        var send = await session.PrepareSignOutEverywhereAsync(password);
        return await LockAndSendAsync(session.Account, SecurityAction.SignOutEverywhere, send);
    }

    async Task<SecurityOutcome> LockAndSendAsync(
        SavedAccount account, SecurityAction action, Func<Task<SecurityOutcome>> send)
    {
        Notice = new SecurityNotice(account.Id, account.Email, action, null);
        // Away from Settings, to the lock screen or what is left of the vault.
        Request(_ => { });
        SecurityOutcome outcome;
        try
        {
            await LockAsync(account.Id);
            outcome = await send();
        }
        catch (Exception)
        {
            // Whatever broke, the notice must not wait for an answer that never comes.
            outcome = new SecurityOutcome.NoAnswer();
        }

        Notice = new SecurityNotice(account.Id, account.Email, action, outcome);
        ReadAccounts();
        Touch();
        // Unlocked again while it was being sent: that session holds the old key settings and the token of the ended
        // sign-in.
        if (Session(account.Id) is { } reopened)
        {
            if (Accounts.FirstOrDefault(saved => saved.Id == account.Id) is { } saved) reopened.TakeKey(saved);
            await reopened.ReconnectAsync();
        }

        return outcome;
    }

    // Server settings

    public IReadOnlyList<byte[]> TrustedCertificates => _settings.TrustedCertificates;

    /// <summary>Whether everything in the file is trusted already, whichever format it was added in.</summary>
    public bool KnowsCertificate(byte[] data) => new ServerTrust(_settings.TrustedCertificates).Includes(new ServerTrust([data]));

    /// <returns>False when the data holds no certificate.</returns>
    public bool AddCertificate(byte[] data)
    {
        if (new ServerTrust([data]).CertificateCount == 0) return false;

        SetCertificates([.. _settings.TrustedCertificates, data]);
        return true;
    }

    public void RemoveCertificate(int index)
    {
        if (index >= 0 && index < _settings.TrustedCertificates.Count)
        {
            SetCertificates([.. _settings.TrustedCertificates.Where((_, i) => i != index)]);
        }
    }

    void SetCertificates(IReadOnlyList<byte[]> certificates)
    {
        _settings = _settings with { TrustedCertificates = certificates };
        SaveSettings();
        Touch();
        // Open connections still trust what they trusted before.
        Reconnect(_sources.OfType<AccountSession>());
    }

    Task _reconnecting = Task.CompletedTask;

    // What was saved is saved: the page does not wait for the server, which can take long or not answer. One after
    // the other, because a second one takes the connection away from the first.
    void Reconnect(IEnumerable<AccountSession> sessions) => _reconnecting = ReconnectAsync(_reconnecting, [.. sessions]);

    static async Task ReconnectAsync(Task before, IReadOnlyList<AccountSession> sessions)
    {
        await before;
        await Task.WhenAll(sessions.Select(TryAsync));

        static async Task TryAsync(AccountSession session)
        {
            try
            {
                await session.ReconnectAsync();
            }
            catch (Exception)
            {
                // Locked meanwhile, or the sign-in is gone. One that fails does not keep the next change from connecting.
            }
        }
    }

    public Task<IReadOnlyList<CustomHeader>> HeadersAsync(string accountId) =>
        _services.Sessions?.Store.HeadersAsync(accountId) ?? Task.FromResult<IReadOnlyList<CustomHeader>>([]);

    /// <returns>False when a header cannot be sent: nothing is saved then.</returns>
    public async Task<bool> SaveHeadersAsync(string accountId, IReadOnlyList<CustomHeader> headers)
    {
        if (_services.Sessions is not { } sessions || !ValidHeaders(headers)) return false;

        await sessions.Store.SetHeadersAsync(headers, accountId);
        if (Session(accountId) is { } session) Reconnect([session]);
        return true;
    }

    public static bool ValidHeaders(IEnumerable<CustomHeader> headers) =>
        Connection.Headers(headers).All(header => Connection.IsValidHeader(header.Key, header.Value));

    // Sign-in requests

    void StartSignInWatch(SynchronizationContext? ui) =>
        _signInWatch ??= _services.Time.CreateTimer(_ => Run(ui, () => _ = CheckSignInsAsync()), null, SignInCheck, SignInCheck);

    /// <summary>Looks for a device waiting to be approved, in every open account.</summary>
    public async Task CheckSignInsAsync()
    {
        if (_checkingSignIns || SignInPrompt is not null) return;
        _checkingSignIns = true;
        try
        {
            foreach (var session in _sources.OfType<AccountSession>().Where(session => session.CanWrite).ToList())
            {
                IReadOnlyList<SignInRequest> pending;
                try
                {
                    pending = await session.PendingSignInsAsync();
                }
                catch (Exception error) when (error is ApiException or SessionException or AccountStoreException
                    or OperationCanceledException or ObjectDisposedException)
                {
                    // One account that fails does not stop the others; the next check tries it again.
                    continue;
                }

                // Locked while it was being asked.
                if (!_sources.Contains(session)) continue;

                var now = _services.Time.GetUtcNow();
                var request = pending.FirstOrDefault(request => !_answeredSignIns.Contains(request.Id)
                    && (!DateTimeOffset.TryParse(request.Created, System.Globalization.CultureInfo.InvariantCulture, out var at)
                        || now - at < SignInLife));
                if (request is null) continue;

                var phrase = session.Fingerprint(request);
                // Without a phrase there is nothing to compare, so there is nothing to approve.
                if (phrase.Count == 0) continue;

                SignInPrompt = new SignInPrompt(session.Account.Id, session.Account.Email, request, phrase);
                Touch();
                ShowMainWindow();
                return;
            }
        }
        finally
        {
            _checkingSignIns = false;
        }
    }

    public async Task AnswerSignInAsync(bool approve)
    {
        if (SignInPrompt is not { Busy: false } prompt || Session(prompt.AccountId) is not { } session) return;
        SignInPrompt = prompt with { Busy = true, Failed = false };
        Touch();
        var failed = false;
        try
        {
            await session.AnswerSignInAsync(prompt.Request, approve);
        }
        catch (Exception error) when (error is ApiException or SessionException or CryptoException
            or AccountStoreException or OperationCanceledException or ObjectDisposedException)
        {
            failed = true;
        }

        // Locked meanwhile: the question went with the account.
        if (SignInPrompt?.Request.Id != prompt.Request.Id) return;
        if (failed)
        {
            SignInPrompt = prompt with { Failed = true };
        }
        else
        {
            _answeredSignIns.Add(prompt.Request.Id);
            SignInPrompt = null;
        }

        Touch();
    }

    /// <summary>Puts the question away without answering it.</summary>
    public void IgnoreSignIn()
    {
        if (SignInPrompt is not { } prompt) return;
        _answeredSignIns.Add(prompt.Request.Id);
        SignInPrompt = null;
        Touch();
    }
}

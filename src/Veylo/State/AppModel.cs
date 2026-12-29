using AwAUI.Mvvm;
using AwAUI.Threading;
using Veylo.Crypto;
using Veylo.Services;
using Veylo.Sessions;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.State;

/// <summary>A finished sign-in. <see cref="UserKey"/> passes to the account's session.</summary>
public sealed record SignIn(
    ServerEnvironment Environment,
    string Email,
    KdfConfig Kdf,
    string? Salt,
    string ProtectedUserKey,
    SymmetricKeyPair UserKey,
    string? RefreshToken)
{
    /// <summary>The extra headers the sign-in needed; they are kept with the account.</summary>
    public IReadOnlyList<CustomHeader> Headers { get; init; } = [];

    private bool PrintMembers(System.Text.StringBuilder builder) => false;
}

/// <summary>The accounts, their open vaults and the screen the app is on. Views redraw on <see cref="Revision"/>.</summary>
public sealed partial class AppModel : ObservableObject, IAsyncDisposable
{
    readonly AppServices _services;
    readonly List<IVaultSource> _sources = [];
    AppSettings _settings;

    public AppModel(AppServices services)
    {
        _services = services;
        _settings = services.Settings?.Load() ?? new AppSettings { DeviceIdentifier = Connection.NewDeviceIdentifier() };
        Text = TextFor(_settings.Language);
        Browser = new(this);
        Browser.PendingSavesChanged += OnPendingSavesChanged;
    }

    public AppServices Services => _services;

    // All visible countdowns share one UI post per second. No wakeups without a code on screen.
    ITimer? _codeTimer;
    Action? _codeTick;

    internal void WatchCodes(IDispatcher dispatcher, Action refresh)
    {
        _codeTick += refresh;
        if (_codeTimer is not null) return;

        // Desktop renders can mount a component without an ambient SynchronizationContext.
        // Re-arm on the UI thread so a busy window never accumulates stale ticks.
        Action tick = RefreshCodes;
        _codeTimer = _services.Time.CreateTimer(_ => dispatcher.Post(tick), null, UntilNextSecond(), Timeout.InfiniteTimeSpan);
    }

    TimeSpan UntilNextSecond() => TimeSpan.FromMilliseconds(1000 - _services.Time.GetUtcNow().Millisecond);

    void RefreshCodes()
    {
        _codeTimer?.Change(UntilNextSecond(), Timeout.InfiniteTimeSpan);
        _codeTick?.Invoke();
    }

    internal void UnwatchCodes(Action refresh)
    {
        _codeTick -= refresh;
        if (_codeTick is null)
        {
            _codeTimer?.Dispose();
            _codeTimer = null;
        }
    }

    public bool IsDemo => _services.Sessions is null;

    public AppText Text { get; private set; }

    /// <summary>The chosen language, or null to follow Windows.</summary>
    public string? Language => _settings.Language;

    public bool ShowWebsiteIcons => _settings.WebsiteIcons;

    public bool NewItemSiteOnly => _settings.NewItemSiteOnly;

    public AppPhase Phase { get; private set; } = new AppPhase.Login();

    public IReadOnlyList<IVaultSource> Sources => _sources;

    public IReadOnlyList<SavedAccount> Accounts { get; private set; } = [];

    /// <summary>Saved accounts that are not unlocked.</summary>
    public IReadOnlyList<SavedAccount> LockedAccounts =>
        [.. Accounts.Where(account => _sources.TrueForAll(source => source.Account.Id != account.Id))];

    /// <summary>Raised when an account is opened, closed or changes its contents.</summary>
    public event Action? SourcesChanged;

    public int Revision { get; private set; }

    public void Start()
    {
        if (IsDemo)
        {
            foreach (var source in _services.DemoSources) Add(source);
            Accounts = [.. _sources.Select(source => source.Account)];
            Show(new AppPhase.Vault());
            SourcesChanged?.Invoke();
            return;
        }

        ReadAccounts();
        Show(Accounts.Count == 0 ? new AppPhase.Login() : new AppPhase.Locked());
    }

    public void Show(AppPhase phase)
    {
        Phase = phase;
        Touch();
        FreeMemorySoon();
    }

    public void SetLanguage(string? language)
    {
        _settings = _settings with { Language = language };
        Text = TextFor(language);
        SaveSettings();
        Touch();
    }

    public void SetWebsiteIcons(bool show)
    {
        _settings = _settings with { WebsiteIcons = show };
        if (!show) _services.Icons?.Clear();
        SaveSettings();
        Touch();
    }

    public void SetNewItemSiteOnly(bool siteOnly)
    {
        _settings = _settings with { NewItemSiteOnly = siteOnly };
        SaveSettings();
        Touch();
    }

    public VaultClient MakeClient(ServerEnvironment environment, IReadOnlyList<CustomHeader>? headers = null) =>
        (_services.Sessions ?? throw new InvalidOperationException("The demo makes no requests."))
        .MakeClient(environment, headers ?? []);

    /// <summary>Saves a signed-in account and opens its vault. A V2 account is verified by a sync first.</summary>
    public async Task FinishSignInAsync(SignIn signIn, VaultClient client)
    {
        var sessions = _services.Sessions!;
        var account = new SavedAccount
        {
            Id = SavedAccount.MakeId(signIn.Environment, signIn.Email),
            Email = signIn.Email,
            Environment = signIn.Environment,
            Kdf = signIn.Kdf,
            PasswordSalt = signIn.Salt,
            ProtectedUserKey = signIn.ProtectedUserKey,
            AddedAt = _services.Time.GetUtcNow(),
        };
        var left = SignInsLeft;
        await CloseAsync(account.Id);

        var verifyFirst = signIn.UserKey.IsV2;
        var session = new AccountSession(account, signIn.UserKey, sessions, client);
        try
        {
            if (verifyFirst)
            {
                await session.RefreshAsync();
                if (session.Problem != SyncProblem.None)
                {
                    throw new ApiException(new ApiError.AccountVerificationFailed());
                }
            }

            // Cancelled or locked while the server was asked.
            if (left != SignInsLeft) throw new OperationCanceledException();
            sessions.Store.Save(account);
            await sessions.Store.SetRefreshTokenAsync(signIn.RefreshToken, account.Id, signIn.UserKey);
            // Signing in again without them keeps the ones saved before.
            if (signIn.Headers.Count > 0) await sessions.Store.SetHeadersAsync(signIn.Headers, account.Id);
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }

        Add(session);
        ReadAccounts();
        NoteActivity();
        Show(new AppPhase.Vault());
        SourcesChanged?.Invoke();
        _ = verifyFirst && signIn.RefreshToken is null ? Task.CompletedTask : session.ResumeAsync();
    }

    /// <returns>False when the password is wrong.</returns>
    public async Task<bool> UnlockAsync(string accountId, string password)
    {
        var sessions = _services.Sessions!;
        if (Saved(accountId) is not { } account) return false;

        var version = _lockVersion;
        var key = await Task.Run(() => sessions.Store.Unlock(accountId, password));
        if (key is null)
        {
            // Argon2 works in tens of megabytes, also for a wrong password.
            FreeMemorySoon();
            return false;
        }

        return TryOpen(account, key, version);
    }

    /// <summary>Only the same saved account can take the key, and only before the next lock.</summary>
    bool TryOpen(SavedAccount account, SymmetricKeyPair key, int version)
    {
        if (version != _lockVersion || Saved(account.Id) is not { } current
            || current.ProtectedUserKey != account.ProtectedUserKey)
        {
            key.Dispose();
            return false;
        }

        // Two ways in at once: the first one stands.
        if (IsUnlocked(account.Id))
        {
            key.Dispose();
            return true;
        }

        if (Notice is { Outcome: not null } && Notice.AccountId == account.Id) Notice = null;
        var session = new AccountSession(current, key, _services.Sessions!);
        session.OpenCache();
        Add(session);
        NoteActivity();
        Show(new AppPhase.Vault());
        SourcesChanged?.Invoke();
        _ = session.ResumeAsync();
        return true;
    }

    /// <summary>Locks one account, or all of them.</summary>
    public async Task LockAsync(string? accountId = null)
    {
        // The demo has no password to unlock with.
        if (IsDemo) return;
        // Windows can lock while the first unlock is still deriving its key.
        _lockVersion++;
        _confirmed.Clear();
        // What the generator made may be a password of the vault being closed.
        Generated = [];
        // Breach counts are filed by password.
        ClearWatchtower();
        if (_sources.Count == 0)
        {
            if (accountId is null) LeaveSignIn();
            await ClearClipboardAsync();
            return;
        }

        // Every vault leaves the screen at once; a slow live connection does not hold the others back.
        List<Task> closing =
        [
            .. _sources.Select(source => source.Account.Id).Where(id => accountId is null || id == accountId)
                .ToList().Select(CloseAsync),
        ];

        if (SignInPrompt is { } prompt && !IsUnlocked(prompt.AccountId)) SignInPrompt = null;
        // Icons in memory tell which sites a locked vault has.
        _services.Icons?.ClearMemory();
        // Copies of attachments that were opened are not encrypted.
        _services.Attachments?.Clear();
        if (_sources.Count == 0)
        {
            Show(new AppPhase.Locked());
            LeaveSignIn();
        }
        else
        {
            Touch();
        }

        SourcesChanged?.Invoke();
        Locked?.Invoke();
        closing.Add(ClearClipboardAsync());
        await Task.WhenAll(closing);
    }

    public async Task LogOutAsync(string accountId)
    {
        if (IsDemo) return;

        // Locked first: erasing can fail or take long, and nothing of the vault may stay on screen meanwhile.
        await LockAsync(accountId);
        _services.Pins?.Disable(accountId);
        if (_services.Hello is { } hello) await hello.DisableAsync(accountId);
        await _services.Sessions!.Store.EraseAsync(accountId);
        // Unlocked again while it was being erased.
        _lockVersion++;
        await CloseAsync(accountId);
        _confirmed.Clear();
        // Cached icons tell which sites the account had.
        _services.Icons?.Clear();
        _services.Attachments?.Clear();
        ReadAccounts();
        if (Accounts.Count == 0) Show(new AppPhase.Login());
        else if (_sources.Count == 0) Show(new AppPhase.Locked());
        else Touch();
        SourcesChanged?.Invoke();
        Locked?.Invoke();
    }

    /// <summary>Leaves the sign-in screen for where the user came from.</summary>
    public void CancelAddAccount()
    {
        if (_sources.Count > 0) Show(new AppPhase.Vault());
        else if (Accounts.Count > 0) Show(new AppPhase.Locked());
        LeaveSignIn();
    }

    /// <summary>How many times a sign-in was left: one that began before the last time may open nothing.</summary>
    public int SignInsLeft { get; private set; }

    /// <summary>The user cancelled signing in, or Veylo locked meanwhile.</summary>
    public event Action? SignInLeft;

    void LeaveSignIn()
    {
        SignInsLeft++;
        SignInLeft?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        _lockVersion++;
        _confirmed.Clear();
        _watch?.Dispose();
        _watch = null;
        _signInWatch?.Dispose();
        _signInWatch = null;
        _updateWatch?.Dispose();
        _updateWatch = null;
        _codeTimer?.Dispose();
        _codeTimer = null;
        _codeTick = null;
        StopBrowser();
        StopMemoryTimers();
        // A value waiting to be cleared does not outlive the app.
        await ClearClipboardAsync(retries: 0);
        foreach (var source in _sources.ToList())
        {
            source.Changed -= OnSourceChanged;
            await source.DisposeAsync();
        }

        _sources.Clear();
        _services.Attachments?.Clear();
    }

    void Add(IVaultSource source)
    {
        source.Changed += OnSourceChanged;
        _sources.Add(source);
    }

    async Task CloseAsync(string accountId)
    {
        if (_sources.Find(source => source.Account.Id == accountId) is not { } source) return;
        source.Changed -= OnSourceChanged;
        _sources.Remove(source);
        await source.DisposeAsync();
    }

    void OnSourceChanged()
    {
        Touch();
        SourcesChanged?.Invoke();
    }

    void ReadAccounts() => Accounts = _services.Sessions!.Store.Accounts();

    void SaveSettings() => _services.Settings?.Save(_settings);

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }

    AppText TextFor(string? language) =>
        (language ?? _services.SystemCulture.TwoLetterISOLanguageName) == "vi" ? new VietnameseText() : new EnglishText();
}

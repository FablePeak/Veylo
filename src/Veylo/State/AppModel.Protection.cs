using System.Security.Cryptography;
using System.Text;
using Veylo.Services;
using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.State;

/// <summary>
/// What protects an open vault: the inactivity timeout, locking on sleep, the clipboard, asking for the master
/// password again and the PIN.
/// </summary>
public sealed partial class AppModel
{
    static readonly TimeSpan TimeoutCheck = TimeSpan.FromSeconds(15);
    static readonly TimeSpan RepromptGrace = TimeSpan.FromSeconds(60);
    static readonly TimeSpan ClearRetry = TimeSpan.FromSeconds(1);
    const int ClearRetries = 30;

    readonly Dictionary<(string Account, string Id), long> _confirmed = [];
    int _lockVersion;
    long _lastActivity;
    ITimer? _watch;
    ITimer? _clipboardTimer;
    byte[]? _copied;

    /// <summary>Raised when a vault was locked or logged out: nothing of it may stay on screen.</summary>
    public event Action? Locked;

    /// <summary>Raised when a copied value starts or stops waiting to be cleared.</summary>
    public event Action? ClipboardChanged;

    // Settings

    public int AutoLockMinutes => _settings.AutoLockMinutes;

    public TimeoutAction TimeoutAction => _settings.TimeoutAction;

    public bool LockOnSleep => _settings.LockOnSleep;

    public int ClipboardSeconds => _settings.ClipboardSeconds;

    public bool HideFromCapture => _settings.HideFromCapture;

    public void SetAutoLockMinutes(int minutes) => Change(_settings with { AutoLockMinutes = minutes });

    public void SetTimeoutAction(TimeoutAction action) => Change(_settings with { TimeoutAction = action });

    public void SetLockOnSleep(bool locks) => Change(_settings with { LockOnSleep = locks });

    public void SetClipboardSeconds(int seconds) => Change(_settings with { ClipboardSeconds = seconds });

    public void SetHideFromCapture(bool hide) => Change(_settings with { HideFromCapture = hide });

    public ColorTheme Theme => _settings.Theme;

    public void SetTheme(ColorTheme theme) => Change(_settings with { Theme = theme });

    /// <summary>Whether Windows asks its apps for dark colours; the page tells it.</summary>
    public bool SystemDark { get; private set; }

    public void SetSystemDark(bool dark)
    {
        if (SystemDark == dark) return;
        SystemDark = dark;
        Touch();
    }

    /// <summary>Whether the windows are dark now.</summary>
    public bool IsDark => Theme switch
    {
        ColorTheme.Light => false,
        ColorTheme.Dark => true,
        _ => SystemDark,
    };

    public bool ReduceMotion => _settings.ReduceMotion;

    public void SetReduceMotion(bool reduce) => Change(_settings with { ReduceMotion = reduce });

    public bool ReduceTransparency => _settings.ReduceTransparency;

    public void SetReduceTransparency(bool reduce) => Change(_settings with { ReduceTransparency = reduce });

    /// <summary>Whether Windows starts the app when the user signs in; the registry is the record of it.</summary>
    public bool OpensAtLogin => _services.StartAtLogin?.IsOn ?? false;

    /// <summary>False when it could not be changed.</summary>
    public bool SetOpenAtLogin(bool open)
    {
        var done = _services.StartAtLogin?.Set(open) ?? false;
        Touch();
        return done;
    }

    SavedAccount? Saved(string accountId) => Accounts.FirstOrDefault(account => account.Id == accountId);

    public int AutoLockMinutesFor(string accountId) => Saved(accountId)?.AutoLockMinutes ?? _settings.AutoLockMinutes;

    public TimeoutAction TimeoutActionFor(string accountId) => Saved(accountId)?.TimeoutAction ?? _settings.TimeoutAction;

    /// <summary>Sets an account's own timeout; null follows the app's setting.</summary>
    public void SetAccountTimeouts(string accountId, int? minutes, TimeoutAction? action)
    {
        if (_services.Sessions is not { } sessions) return;
        sessions.Store.SetTimeouts(accountId, minutes, action);
        ReadAccounts();
        NoteActivity();
        Touch();
    }

    void Change(AppSettings settings)
    {
        _settings = settings;
        SaveSettings();
        NoteActivity();
        Touch();
    }

    // Timeout

    /// <summary>Starts checking the inactivity time. Call it on the UI thread.</summary>
    public void StartWatching()
    {
        if (_watch is not null || IsDemo) return;
        NoteActivity();
        var ui = SynchronizationContext.Current;
        _watch = _services.Time.CreateTimer(
            _ => Run(ui, () => _ = ApplyTimeoutsAsync()), null, TimeoutCheck, TimeoutCheck);
        StartSignInWatch(ui);
        StartUpdateWatch(ui);
    }

    /// <summary>A key, a click or a move of the pointer in one of the app's windows.</summary>
    public void NoteActivity() => _lastActivity = _services.Time.GetTimestamp();

    /// <summary>Locks or logs out each open account whose inactivity time has run out, by its own setting.</summary>
    public async Task ApplyTimeoutsAsync()
    {
        if (IsDemo) return;
        var idle = _services.Time.GetElapsedTime(_lastActivity);
        // All at once: an account that is slow to close or cannot be erased does not leave the others open.
        List<Task> closing = [];
        foreach (var id in _sources.Select(source => source.Account.Id).ToList())
        {
            var minutes = AutoLockMinutesFor(id);
            if (minutes <= 0 || idle <= TimeSpan.FromMinutes(minutes)) continue;
            closing.Add(TimeoutActionFor(id) == TimeoutAction.LogOut ? LogOutAsync(id) : LockAsync(id));
        }

        await Task.WhenAll(closing);
    }

    /// <summary>The computer is going to sleep, or the screen was locked.</summary>
    public Task SystemSuspendedAsync() => _settings.LockOnSleep ? LockAsync() : Task.CompletedTask;

    // Clipboard

    /// <summary>True while a copied value waits to be cleared.</summary>
    public bool HasPendingClear => _clipboardTimer is not null;

    /// <summary>Copies a value out of the vault. It is cleared later unless something else was copied since.</summary>
    /// <returns>False when the clipboard could not be written.</returns>
    public async Task<bool> CopyAsync(string value)
    {
        var version = _lockVersion;
        if (_services.Clipboard is not { } clipboard || !await clipboard.WriteSecretAsync(value)) return false;

        StopClipboardTimer();
        _copied = Fingerprint(value);
        if (version != _lockVersion)
        {
            await ClearClipboardAsync();
            return false;
        }

        NoteActivity();
        if (_settings.ClipboardSeconds > 0)
        {
            ClearLater(TimeSpan.FromSeconds(_settings.ClipboardSeconds), ClearRetries);
        }

        ClipboardChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Clears the clipboard if it still holds what was copied here. When another program holds the clipboard just then,
    /// it is tried again for a while; <see cref="HasPendingClear"/> stays true meanwhile.
    /// </summary>
    public Task ClearClipboardAsync() => ClearClipboardAsync(ClearRetries);

    async Task ClearClipboardAsync(int retries)
    {
        StopClipboardTimer();
        if (_copied is not { } copied || _services.Clipboard is not { } clipboard) return;

        var done = await IsClearedAsync(clipboard, copied);
        // Something else was copied meanwhile, with a timer of its own.
        if (!ReferenceEquals(_copied, copied)) return;

        // After the last try it is still remembered, for the try made when the app closes.
        if (done) _copied = null;
        else if (retries > 0) ClearLater(ClearRetry, retries - 1);
        ClipboardChanged?.Invoke();
    }

    /// <returns>False when the clipboard has no text or cannot be read (it does not say which), or was not cleared.</returns>
    async Task<bool> IsClearedAsync(IClipboardAccess clipboard, byte[] copied)
    {
        if (await clipboard.ReadTextAsync() is not { } now) return false;
        if (!ReferenceEquals(_copied, copied)) return false;

        // The content is compared, not the clipboard's write count: a remote desktop client that writes the same
        // text back would otherwise keep a secret there for good.
        return !Fingerprint(now).AsSpan().SequenceEqual(copied) || await clipboard.ClearAsync();
    }

    void ClearLater(TimeSpan delay, int retries)
    {
        StopClipboardTimer();
        var ui = SynchronizationContext.Current;
        var copied = _copied;
        _clipboardTimer = _services.Time.CreateTimer(
            _ => Run(ui, () =>
            {
                if (ReferenceEquals(_copied, copied)) _ = ClearClipboardAsync(retries);
            }), null, delay, Timeout.InfiniteTimeSpan);
    }

    static byte[] Fingerprint(string text) => SHA256.HashData(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n")));

    void StopClipboardTimer()
    {
        _clipboardTimer?.Dispose();
        _clipboardTimer = null;
    }

    // Asking again

    /// <summary>True when the item asks for the master password and it was not given in the last minute.</summary>
    public bool NeedsConfirmation(VaultItem item) =>
        item.Reprompt
        && !(_confirmed.TryGetValue((item.AccountId, item.Id), out var at)
            && _services.Time.GetElapsedTime(at) < RepromptGrace);

    /// <summary>Checks the master password of the item's account and, when right, lets the item through for a minute.</summary>
    public async Task<bool> ConfirmAsync(VaultItem item, string password)
    {
        var version = _lockVersion;
        if (!await CheckPasswordAsync(item.AccountId, password) || version != _lockVersion) return false;
        _confirmed[(item.AccountId, item.Id)] = _services.Time.GetTimestamp();
        return true;
    }

    /// <summary>Whether this is the master password of the account.</summary>
    public async Task<bool> CheckPasswordAsync(string accountId, string password)
    {
        var check = _services.CheckMasterPassword ?? (IsDemo ? AcceptAny : (Func<string, string, bool>)CheckStoredPassword);
        var version = _lockVersion;
        if (!await Task.Run(() => check(accountId, password)) || version != _lockVersion) return false;
        NoteActivity();
        return true;
    }

    // The demo has no master password, and only made-up data.
    static bool AcceptAny(string accountId, string password) => password.Length > 0;

    bool CheckStoredPassword(string accountId, string password)
    {
        using var key = _services.Sessions?.Store.Unlock(accountId, password);
        return key is not null;
    }

    // Windows Hello

    public bool CanUseHello => !IsDemo && _services.Hello is not null;

    public bool IsHelloEnabled(string id) => CanUseHello && _services.Hello!.Enabled(id);

    public bool HelloBusy { get; private set; }

    /// <summary>False when Windows Hello has not been set up in Windows, or Windows does not say.</summary>
    public async Task<bool> IsHelloSetUpAsync()
    {
        try
        {
            return CanUseHello && await _services.Hello!.AvailableAsync();
        }
        catch (Exception) { return false; }
    }

    public async Task<HelloChange> SetHelloAsync(string id, bool enable, string password)
    {
        if (IsDemo || HelloBusy || _services.Hello is not { } hello || Saved(id) is not { } account) return HelloChange.Failed;
        var version = _lockVersion;
        HelloBusy = true;
        Touch();
        try
        {
            if (!enable)
            {
                await hello.DisableAsync(id);
                return HelloChange.Done;
            }

            if (!await IsHelloSetUpAsync()) return HelloChange.NotSetUp;
            if (_sources.Find(source => source.Account.Id == id) is not AccountSession session) return HelloChange.Failed;
            var right = await CheckPasswordAsync(id, password);
            password = "";
            if (version != _lockVersion || !_sources.Contains(session)) return HelloChange.Cancelled;
            if (!right) return HelloChange.WrongPassword;
            await session.EnableHelloAsync(hello, account, () =>
                version == _lockVersion && _sources.Contains(session) && Saved(id)?.ProtectedUserKey == account.ProtectedUserKey);
            return HelloChange.Done;
        }
        catch (OperationCanceledException) { return HelloChange.Cancelled; }
        catch (Exception) { return HelloChange.Failed; }
        finally
        {
            HelloBusy = false;
            Touch();
        }
    }

    public async Task<bool> UnlockWithHelloAsync(string id)
    {
        if (!IsHelloEnabled(id) || HelloBusy || Saved(id) is not { } account || IsUnlocked(id)
            || Phase is not AppPhase.Locked) return false;
        var version = _lockVersion;
        var phase = Phase;
        HelloBusy = true;
        Touch();
        try
        {
            var key = await _services.Hello!.UnlockAsync(account);
            if (!ReferenceEquals(phase, Phase))
            {
                key.Dispose();
                return false;
            }
            return TryOpen(account, key, version);
        }
        finally
        {
            HelloBusy = false;
            Touch();
        }
    }

    // PIN

    /// <summary>False in the demo, which has no password to replace.</summary>
    public bool CanUsePin => !IsDemo && _services.Pins is not null;

    public bool IsUnlocked(string accountId) => _sources.Exists(source => source.Account.Id == accountId);

    public bool IsPinEnabled(string accountId) => _services.Pins?.IsEnabled(accountId) == true;

    public bool IsPinPersistent(string accountId) => _services.Pins?.IsPersistent(accountId) == true;

    /// <summary>Sets the PIN of an unlocked account.</summary>
    public async Task<bool> SetPinAsync(string accountId, string pin, bool persistent)
    {
        if (_services.Pins is not { } pins || Saved(accountId) is not { } account
            || _sources.Find(source => source.Account.Id == accountId) is not AccountSession session)
        {
            return false;
        }

        var done = await session.EnablePinAsync(pins, account, pin, persistent);
        Touch();
        return done;
    }

    public void DisablePin(string accountId)
    {
        _services.Pins?.Disable(accountId);
        Touch();
    }

    public void SetPinPersistent(string accountId, bool persistent)
    {
        _services.Pins?.SetPersistent(accountId, persistent);
        Touch();
    }

    public async Task<PinResult> UnlockWithPinAsync(string accountId, string pin)
    {
        if (_services.Pins is not { } pins || Saved(accountId) is not { } account) return new PinResult.NotSet();
        var version = _lockVersion;
        var result = await Task.Run(() => pins.Unlock(account, pin));
        if (result is PinResult.Unlocked unlocked)
        {
            if (!TryOpen(account, unlocked.Key, version)) throw new OperationCanceledException();
        }
        else
        {
            FreeMemorySoon();
            Touch();
        }

        return result;
    }

    static void Run(SynchronizationContext? ui, Action action)
    {
        if (ui is null) action();
        else ui.Post(_ => action(), null);
    }
}

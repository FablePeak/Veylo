namespace Veylo.Vault.Tests;

public sealed class ProtectionSettingsTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void The_defaults_are_upstreams()
    {
        var settings = new SettingsStore(_folder.Path, new FakeProtector()).Load();

        Assert.Equal(15, settings.AutoLockMinutes);
        Assert.Equal(TimeoutAction.Lock, settings.TimeoutAction);
        Assert.True(settings.LockOnSleep);
        Assert.Equal(30, settings.ClipboardSeconds);
        Assert.False(settings.HideFromCapture);
    }

    [Fact]
    public void The_protection_settings_are_kept()
    {
        var store = new SettingsStore(_folder.Path, new FakeProtector());
        var changed = store.Load() with
        {
            AutoLockMinutes = 0,
            TimeoutAction = TimeoutAction.LogOut,
            LockOnSleep = false,
            ClipboardSeconds = 0,
            HideFromCapture = true,
        };

        store.Save(changed);

        var read = new SettingsStore(_folder.Path, new FakeProtector()).Load();
        Assert.Equal(0, read.AutoLockMinutes);
        Assert.Equal(TimeoutAction.LogOut, read.TimeoutAction);
        Assert.False(read.LockOnSleep);
        Assert.Equal(0, read.ClipboardSeconds);
        Assert.True(read.HideFromCapture);
    }

    [Fact]
    public void An_accounts_own_timeout_stays_when_it_is_saved_again()
    {
        var store = new AccountStore(_folder.Path, new MemorySecretStore(), new FakeProtector());
        var account = TestAccounts.Saved();
        store.Save(account);

        store.SetTimeouts(account.Id, 5, TimeoutAction.LogOut);
        store.Save(account);

        var read = store.Load(account.Id)!;
        Assert.Equal(5, read.AutoLockMinutes);
        Assert.Equal(TimeoutAction.LogOut, read.TimeoutAction);

        store.SetTimeouts(account.Id, null, null);
        Assert.Null(store.Load(account.Id)!.AutoLockMinutes);
        Assert.Null(store.Load(account.Id)!.TimeoutAction);
    }
}

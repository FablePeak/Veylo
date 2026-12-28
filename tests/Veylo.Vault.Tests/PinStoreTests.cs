using System.Text;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

public sealed class PinStoreTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly FakeProtector _protector = new();
    private readonly SavedAccount _account = TestAccounts.Saved();

    public PinStoreTests() => new AccountStore(_folder.Path, new MemorySecretStore(), new FakeProtector()).Save(_account);

    public void Dispose() => _folder.Dispose();

    private PinStore Store() => new(_folder.Path, _protector);

    private string File_ => Path.Combine(_folder.Path, "Accounts", _account.Id, "pin.json");

    private PinStore Enabled(bool persistent = false, string pin = "2580")
    {
        var store = Store();
        using var key = Key();
        Assert.True(store.Enable(_account, pin, key, persistent));
        return store;
    }

    [Fact]
    public void The_right_pin_gives_the_user_key()
    {
        var result = Enabled().Unlock(_account, "2580");

        var unlocked = Assert.IsType<PinResult.Unlocked>(result);
        using var key = unlocked.Key;
        using var expected = Key();
        Assert.Equal(expected.Combined(), key.Combined());
    }

    [Fact]
    public void A_pin_shorter_than_four_characters_is_refused()
    {
        using var key = Key();

        Assert.False(Store().Enable(_account, "123", key, persistent: false));
        Assert.False(Store().IsEnabled(_account.Id));
    }

    [Fact]
    public void Five_wrong_tries_erase_the_pin()
    {
        var store = Enabled(persistent: true);

        for (var left = 4; left >= 1; left--)
        {
            Assert.Equal(new PinResult.Wrong(left), store.Unlock(_account, "0000"));
        }

        Assert.IsType<PinResult.Erased>(store.Unlock(_account, "0000"));
        Assert.False(store.IsEnabled(_account.Id));
        Assert.False(File.Exists(File_));
        Assert.IsType<PinResult.NotSet>(store.Unlock(_account, "2580"));
    }

    [Fact]
    public void A_right_pin_starts_the_count_again()
    {
        var store = Enabled();
        store.Unlock(_account, "0000");

        Assert.IsType<PinResult.Unlocked>(store.Unlock(_account, "2580"));

        Assert.Equal(new PinResult.Wrong(4), store.Unlock(_account, "0000"));
    }

    [Fact]
    public void A_try_is_counted_before_it_is_made()
    {
        var store = Enabled(persistent: true);
        _protector.Stops = true;

        Assert.Throws<InvalidOperationException>(() => store.Unlock(_account, "2580"));

        _protector.Stops = false;
        Assert.Equal(new PinResult.Wrong(3), Store().Unlock(_account, "0000"));
    }

    [Fact]
    public void A_pin_lasts_for_this_run_unless_it_is_made_persistent()
    {
        var store = Enabled();

        Assert.True(store.IsEnabled(_account.Id));
        Assert.False(store.IsPersistent(_account.Id));
        Assert.False(File.Exists(File_));
        Assert.False(Store().IsEnabled(_account.Id));
    }

    [Fact]
    public void A_persistent_pin_is_there_after_a_restart()
    {
        Enabled(persistent: true);

        var after = Store();

        Assert.True(after.IsPersistent(_account.Id));
        Assert.IsType<PinResult.Unlocked>(after.Unlock(_account, "2580"));
    }

    [Fact]
    public void A_pin_moves_between_the_run_and_the_disk()
    {
        var store = Enabled();

        Assert.True(store.SetPersistent(_account.Id, persistent: true));
        Assert.IsType<PinResult.Unlocked>(Store().Unlock(_account, "2580"));

        Assert.True(store.SetPersistent(_account.Id, persistent: false));
        Assert.False(File.Exists(File_));
        Assert.IsType<PinResult.Unlocked>(store.Unlock(_account, "2580"));
    }

    [Fact]
    public void The_file_is_of_no_use_on_another_computer()
    {
        Enabled(persistent: true);

        var elsewhere = new PinStore(_folder.Path, new FakeProtector("another"));

        Assert.IsType<PinResult.Wrong>(elsewhere.Unlock(_account, "2580"));
    }

    [Fact]
    public void The_file_holds_neither_the_pin_nor_the_key()
    {
        Enabled(persistent: true, pin: "correct horse");

        var text = File.ReadAllText(File_);

        using var key = Key();
        Assert.DoesNotContain("correct horse", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(key.Combined()), text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_changed_account_key_ends_the_pin()
    {
        var store = Enabled(persistent: true);

        var result = store.Unlock(_account with { ProtectedUserKey = "2.another|key|mac" }, "2580");

        Assert.IsType<PinResult.NotSet>(result);
        Assert.False(store.IsEnabled(_account.Id));
    }

    [Fact]
    public void A_damaged_file_is_no_pin()
    {
        var store = Store();
        File.WriteAllBytes(File_, Encoding.UTF8.GetBytes("{\"secret\":\"AA==\"}"));

        Assert.IsType<PinResult.NotSet>(store.Unlock(_account, "2580"));
    }

    [Fact]
    public void Turning_it_off_removes_the_file()
    {
        var store = Enabled(persistent: true);

        store.Disable(_account.Id);

        Assert.False(File.Exists(File_));
        Assert.False(store.IsEnabled(_account.Id));
    }
}

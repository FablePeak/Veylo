using System.Text;
using Veylo.Crypto;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

public sealed class AccountStoreTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly MemorySecretStore _secrets = new();

    private AccountStore Store => new(_folder.Path, _secrets, new FakeProtector());

    public void Dispose() => _folder.Dispose();

    private string PathOf(string id, string file) => Path.Combine(_folder.Path, "Accounts", id, file);

    [Fact]
    public async Task Erasing_all_leaves_no_account_and_no_secret_even_of_a_damaged_one()
    {
        var good = TestAccounts.Saved();
        var damaged = good with { Id = "0123456789abcdef" };
        foreach (var account in new[] { good, damaged })
        {
            Store.Save(account);
            await Store.SetRefreshTokenAsync("made-up", account.Id, TestCrypto.Key());
        }

        File.WriteAllText(PathOf(damaged.Id, "account.json"), "{");
        await Store.EraseAllAsync();

        Assert.Empty(Directory.GetDirectories(Path.Combine(_folder.Path, "Accounts")));
        Assert.Null(await Store.RefreshTokenAsync(good.Id, TestCrypto.Key()));
        Assert.Null(await Store.RefreshTokenAsync(damaged.Id, TestCrypto.Key()));
    }

    [Fact]
    public void The_id_comes_from_the_server_and_the_email()
    {
        var server = new ServerEnvironment.SelfHosted(new Uri("https://Vault.Example.Test/"));

        var id = SavedAccount.MakeId(server, " Usagi@Example.com ");

        // The first 8 bytes of SHA-256("https://vault.example.test|usagi@example.com").
        Assert.Equal(id, SavedAccount.MakeId(TestAccounts.Server, "usagi@example.com"));
        Assert.Equal(16, id.Length);
        Assert.NotEqual(id, SavedAccount.MakeId(ServerEnvironment.Us, "usagi@example.com"));
        Assert.NotEqual(SavedAccount.MakeId(ServerEnvironment.Us, "a@b.c"), SavedAccount.MakeId(ServerEnvironment.Eu, "a@b.c"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Every_kind_of_server_is_read_back(int kind)
    {
        ServerEnvironment environment = kind switch
        {
            0 => ServerEnvironment.Us,
            1 => ServerEnvironment.Eu,
            2 => TestAccounts.Server,
            _ => new ServerEnvironment.Custom(new CustomUrls(
                Api: new Uri("https://api.example.test/"), Identity: new Uri("https://id.example.test/"))),
        };
        var account = TestAccounts.Saved() with { Environment = environment, Id = SavedAccount.MakeId(environment, "a@b.c") };

        Store.Save(account);

        Assert.Equal(account, Store.Load(account.Id));
    }

    [Fact]
    public void Argon_settings_and_the_salt_are_kept()
    {
        var account = TestAccounts.Saved() with { Kdf = new KdfConfig.Argon2Id(3, 64, 4), PasswordSalt = "salt" };

        Store.Save(account);

        Assert.Equal(account, Assert.Single(Store.Accounts()));
    }

    [Fact]
    public void Saving_again_keeps_the_place_in_the_list_and_the_avatar()
    {
        var first = TestAccounts.Saved("first@example.com");
        var second = TestAccounts.Saved("second@example.com") with { AddedAt = Now.AddMinutes(1) };
        Store.Save(second);
        Store.Save(first);
        Store.SetBadge(first.Id, "ME", "teal");

        Store.Save(first with { AddedAt = Now.AddDays(1), ProtectedUserKey = "2.new|key|mac" });

        var accounts = Store.Accounts();
        Assert.Equal([first.Email, second.Email], accounts.Select(account => account.Email));
        Assert.Equal(("ME", "teal", Now, "2.new|key|mac"), (accounts[0].BadgeLabel, accounts[0].BadgeColor, accounts[0].AddedAt, accounts[0].ProtectedUserKey));
    }

    [Fact]
    public void The_password_opens_the_account_without_the_network()
    {
        var account = TestAccounts.Saved();
        Store.Save(account);
        Assert.True(Store.SaveCache(SampleVault.Payload(Key(), [SampleVault.Login(Key(), "c1", "Mail")]), account.Id, TestCrypto.Key()));

        // A new store, as after a restart: nothing but the files.
        var store = new AccountStore(_folder.Path, new MemorySecretStore(), new FakeProtector());
        using var key = store.Unlock(account.Id, SampleVault.Password)!;
        using var vault = VaultDecoder.Decode(store.LoadCache(account.Id, TestCrypto.Key())!, key);

        Assert.Equal("Mail", Assert.Single(vault.Items).Name);
        Assert.Null(store.Unlock(account.Id, "wrong password"));
    }

    [Fact]
    public void The_data_folder_holds_no_item_name_item_email_or_token_in_the_clear()
    {
        var account = TestAccounts.Saved("owner@example.com");
        using var key = Key();
        Store.Save(account);
        Store.SaveCache(SampleVault.Payload(key, [SampleVault.Login(key, "c1", "Secret bank item", "s3cret-password")]), account.Id, TestCrypto.Key());
        _ = Store.SetRefreshTokenAsync("REFRESH-TOKEN-VALUE", account.Id, TestCrypto.Key());
        _ = Store.SetHeadersAsync([new CustomHeader("CF-Access-Client-Secret", "HEADER-VALUE")], account.Id);

        var written = string.Concat(Directory.EnumerateFiles(_folder.Path, "*", SearchOption.AllDirectories)
            .Select(file => File.ReadAllText(file, Encoding.UTF8)));

        foreach (var secret in new[] { "Secret bank item", "s3cret-password", "REFRESH-TOKEN-VALUE", "HEADER-VALUE", SampleVault.Password })
        {
            Assert.DoesNotContain(secret, written);
        }

        Assert.DoesNotContain(SampleVault.Email, written);
        Assert.DoesNotContain("owner@example.com", written);
        Assert.Equal(["account.json", "vault.json"], Directory.EnumerateFiles(Path.Combine(_folder.Path, "Accounts", account.Id))
            .Select(Path.GetFileName).Order()!);
    }

    [Fact]
    public void An_interrupted_write_keeps_the_old_file()
    {
        var account = TestAccounts.Saved();
        Store.Save(account);
        Store.SaveCache(Utf8("old payload"), account.Id, TestCrypto.Key());
        var file = PathOf(account.Id, "vault.json");

        Assert.Throws<IOException>(() => AtomicFile.Write(file, stream =>
        {
            stream.Write(Utf8("half of the new"));
            throw new IOException("The disk went away.");
        }));

        Assert.Equal("old payload", Encoding.UTF8.GetString(Store.LoadCache(account.Id, TestCrypto.Key())!));
        Assert.Equal(["account.json", "vault.json"], Directory.EnumerateFiles(Path.GetDirectoryName(file)!).Select(Path.GetFileName).Order()!);
    }

    [Fact]
    public void A_file_that_another_program_reads_is_still_replaced()
    {
        var account = TestAccounts.Saved();
        Store.Save(account);
        Store.SaveCache(Utf8("old payload"), account.Id, TestCrypto.Key());
        var file = PathOf(account.Id, "vault.json");

        // As a virus scanner opens it: Windows does not rename another file over it then.
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.True(Store.SaveCache(Utf8("new payload"), account.Id, TestCrypto.Key()));
        }

        Assert.Equal("new payload", Encoding.UTF8.GetString(Store.LoadCache(account.Id, TestCrypto.Key())!));
        Assert.Equal(["account.json", "vault.json"], Directory.EnumerateFiles(Path.GetDirectoryName(file)!).Select(Path.GetFileName).Order()!);
    }

    [Fact]
    public void A_transient_replace_failure_reuses_the_flushed_file()
    {
        List<int> waits = [];
        AtomicFile.Replace("staged", "saved", (source, destination, backup) =>
        {
            Assert.Equal("staged", source);
            Assert.Equal("saved", destination);
            Assert.Null(backup);
            if (waits.Count < 2) throw new IOException("File in use", unchecked((int)0x80070497));
        }, waits.Add);

        Assert.Equal([2, 8], waits);
    }

    [Theory]
    [InlineData(unchecked((int)0x80070497), 3)]
    [InlineData(unchecked((int)0x80070070), 0)] // Disk full
    public void A_persistent_replace_failure_is_reported(int code, int expectedWaits)
    {
        var error = new IOException("Replace failed", code);
        var waits = 0;
        var thrown = Assert.Throws<IOException>(() =>
            AtomicFile.Replace("staged", "saved", (_, _, _) => throw error, _ => waits++));

        Assert.Same(error, thrown);
        Assert.Equal(expectedWaits, waits);
    }

    [Fact]
    public void A_cache_that_cannot_be_written_is_reported_and_the_old_one_stays()
    {
        var account = TestAccounts.Saved();
        Store.Save(account);
        Store.SaveCache(Utf8("old payload"), account.Id, TestCrypto.Key());

        using (File.Open(PathOf(account.Id, "vault.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.False(Store.SaveCache(Utf8("new payload"), account.Id, TestCrypto.Key()));
        }

        Assert.Equal("old payload", Encoding.UTF8.GetString(Store.LoadCache(account.Id, TestCrypto.Key())!));
    }

    [Fact]
    public async Task Erasing_removes_the_files_and_the_secrets()
    {
        var account = TestAccounts.Saved();
        Store.Save(account);
        await Store.SetRefreshTokenAsync("token", account.Id, TestCrypto.Key());
        await Store.SetHeadersAsync([new CustomHeader("X-Test", "1")], account.Id);

        await Store.EraseAsync(account.Id);

        Assert.Empty(Store.Accounts());
        Assert.Empty(_secrets.Entries);
        Assert.False(Directory.Exists(Path.Combine(_folder.Path, "Accounts", account.Id)));
    }

    [Fact]
    public async Task What_was_under_way_when_an_account_is_erased_does_not_bring_it_back()
    {
        var account = TestAccounts.Saved();
        var store = Store;
        store.Save(account);
        var written = new TaskCompletionSource();
        _secrets.Writing = () => written.Task;
        var renewing = store.SetRefreshTokenAsync("late", account.Id, TestCrypto.Key());

        await store.EraseAsync(account.Id);
        written.SetResult();
        await renewing;
        await store.SetHeadersAsync([new CustomHeader("X-Test", "1")], account.Id);

        Assert.Empty(_secrets.Entries);
        Assert.False(store.SaveKey(account));
        Assert.Empty(store.Accounts());

        // Signing in again is a new start.
        store.Save(account);
        await store.SetRefreshTokenAsync("new", account.Id, TestCrypto.Key());
        Assert.Equal("new", await store.RefreshTokenAsync(account.Id, TestCrypto.Key()));
        Assert.True(store.SaveKey(account));
    }

    [Fact]
    public async Task An_account_that_could_not_be_erased_stays_in_use()
    {
        var account = TestAccounts.Saved();
        var store = Store;
        store.Save(account);
        using (File.Open(PathOf(account.Id, "account.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => store.EraseAsync(account.Id));
        }

        Assert.False(store.IsErased(account.Id));
        await store.SetRefreshTokenAsync("token", account.Id, TestCrypto.Key());
        Assert.Equal("token", await store.RefreshTokenAsync(account.Id, TestCrypto.Key()));
    }

    [Fact]
    public async Task Extra_headers_are_read_back_and_blank_ones_are_dropped()
    {
        var account = TestAccounts.Saved();

        await Store.SetHeadersAsync([new CustomHeader("X-One", "1"), new CustomHeader("  ", "2")], account.Id);

        Assert.Equal([("X-One", "1")], (await Store.HeadersAsync(account.Id)).Select(header => (header.Name, header.Value)));
        await Store.SetHeadersAsync([], account.Id);
        Assert.Empty(_secrets.Entries);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../../etc")]
    [InlineData("0123456789ABCDEF")]
    [InlineData("")]
    public async Task Only_an_account_id_names_a_folder(string id)
    {
        Assert.Null(Store.Load(id));
        Assert.Null(Store.LoadCache(id, TestCrypto.Key()));
        Assert.Throws<ArgumentException>(() => Store.SaveCache([], id, TestCrypto.Key()));
        await Store.EraseAsync(id);
    }

    [Fact]
    public void A_damaged_account_file_is_skipped()
    {
        var account = TestAccounts.Saved();
        Store.Save(account);
        File.WriteAllText(PathOf(account.Id, "account.json"), "{ not json");

        Assert.Empty(Store.Accounts());
    }

    [Fact]
    public void The_device_identifier_is_made_once()
    {
        var settings = new SettingsStore(_folder.Path, new FakeProtector()).Load();

        Assert.Equal(settings.DeviceIdentifier, new SettingsStore(_folder.Path, new FakeProtector()).Load().DeviceIdentifier);
        Assert.True(Guid.TryParse(settings.DeviceIdentifier, out _));
        new SettingsStore(_folder.Path, new FakeProtector()).Save(settings with { Language = "vi", WebsiteIcons = false });
        var again = new SettingsStore(_folder.Path, new FakeProtector()).Load();
        Assert.Equal(("vi", false, settings.DeviceIdentifier), (again.Language, again.WebsiteIcons, again.DeviceIdentifier));
    }
}

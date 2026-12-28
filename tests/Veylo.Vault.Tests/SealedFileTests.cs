using System.Security.Cryptography;
using System.Text;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

/// <summary>The settings, accounts and cached vaults are sealed, and what an earlier version left in the clear is too.</summary>
public sealed class SealedFileTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly FakeProtector _protector = new();
    private readonly SavedAccount _account = TestAccounts.Saved("owner@example.com");

    private string Settings => Path.Combine(_folder.Path, "settings.json");

    private string Account => Path.Combine(_folder.Path, "Accounts", _account.Id, "account.json");

    private string Vault => Path.Combine(_folder.Path, "Accounts", _account.Id, "vault.json");

    public void Dispose() => _folder.Dispose();

    private AccountStore Accounts(IDataProtector protector) => new(_folder.Path, new MemorySecretStore(), protector);

    /// <summary>Leaves the files as versions before the seal did, and returns their contents.</summary>
    private Dictionary<string, byte[]> LeavePlainFiles()
    {
        var settings = new SettingsStore(_folder.Path, _protector);
        settings.Save(settings.Load() with { Language = "vi", Filters = new() { Folder = "Private folder" } });
        Accounts(_protector).Save(_account);
        var plain = new[] { Settings, Account }.ToDictionary(path => path, path => SealedFile.Read(path, _protector)!);
        plain[Vault] = Utf8("""{"profile":{"name":"Owner Name"}}""");
        foreach (var (path, data) in plain) File.WriteAllBytes(path, data);
        return plain;
    }

    [Fact]
    public void Plain_files_of_an_earlier_version_are_sealed_and_lose_nothing()
    {
        LeavePlainFiles();
        var before = new SettingsStore(_folder.Path, _protector).Load();
        Assert.Contains("owner@example.com", File.ReadAllText(Account));

        SealedFile.SealPlainFiles(_folder.Path, _protector);

        var written = string.Concat(Directory.EnumerateFiles(_folder.Path, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        foreach (var text in new[] { "owner@example.com", "Owner Name", "Private folder", before.DeviceIdentifier, "\"profile\"", "\"email\"" })
        {
            Assert.DoesNotContain(text, written);
        }

        var after = new SettingsStore(_folder.Path, _protector).Load();
        Assert.Equal((before.DeviceIdentifier, "vi", "Private folder"), (after.DeviceIdentifier, after.Language, after.Filters.Folder));
        Assert.Equal(_account, Assert.Single(Accounts(_protector).Accounts()));
        Assert.Equal("""{"profile":{"name":"Owner Name"}}""", Encoding.UTF8.GetString(Accounts(_protector).LoadCache(_account.Id, TestCrypto.Key())!));
    }

    [Fact]
    public void Sealing_again_changes_nothing()
    {
        LeavePlainFiles();
        SealedFile.SealPlainFiles(_folder.Path, _protector);
        var once = File.ReadAllBytes(Vault);

        SealedFile.SealPlainFiles(_folder.Path, _protector);

        Assert.Equal(once, File.ReadAllBytes(Vault));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_file_is_not_replaced_by_one_that_cannot_be_opened(bool fails)
    {
        var plain = LeavePlainFiles();

        SealedFile.SealPlainFiles(_folder.Path, new BrokenProtector(fails));

        Assert.All(plain, file => Assert.Equal(file.Value, File.ReadAllBytes(file.Key)));
        Assert.Equal(_account, Accounts(_protector).Load(_account.Id));
    }

    [Fact]
    public void One_file_in_use_does_not_keep_the_others_plain()
    {
        var plain = LeavePlainFiles();

        using (File.Open(Settings, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            SealedFile.SealPlainFiles(_folder.Path, _protector);
        }

        Assert.Equal(plain[Settings], File.ReadAllBytes(Settings));
        Assert.NotEqual(plain[Account], File.ReadAllBytes(Account));
        Assert.NotEqual(plain[Vault], File.ReadAllBytes(Vault));
    }

    [Fact]
    public void An_empty_data_folder_stays_empty()
    {
        SealedFile.SealPlainFiles(_folder.Path, _protector);
        SealedFile.SealPlainFiles(Path.Combine(_folder.Path, "missing"), _protector);

        Assert.Empty(Directory.GetFileSystemEntries(_folder.Path));
    }

    [Fact]
    public void Files_of_another_user_or_computer_give_no_account_and_the_default_settings()
    {
        LeavePlainFiles();
        SealedFile.SealPlainFiles(_folder.Path, _protector);
        var elsewhere = new FakeProtector("another");

        Assert.Empty(Accounts(elsewhere).Accounts());
        Assert.Null(Accounts(elsewhere).LoadCache(_account.Id, TestCrypto.Key()));
        Assert.Null(new SettingsStore(_folder.Path, elsewhere).Load().Language);

        // Signing in again makes the account usable there.
        Accounts(elsewhere).Save(_account);
        Assert.Equal(_account, Accounts(elsewhere).Load(_account.Id));
    }

    [Fact]
    public void A_seal_that_fails_is_reported_and_keeps_the_old_file()
    {
        Accounts(_protector).Save(_account);
        Accounts(_protector).SaveCache(Utf8("old payload"), _account.Id, TestCrypto.Key());
        var broken = new BrokenProtector(fails: true);

        Assert.False(Accounts(broken).SaveCache(Utf8("new payload"), _account.Id, TestCrypto.Key()));
        Assert.Throws<AccountStoreException>(() => Accounts(broken).Save(_account));
        Assert.False(new SettingsStore(_folder.Path, broken).Save(new AppSettings { DeviceIdentifier = "id" }));

        Assert.Equal("old payload", Encoding.UTF8.GetString(Accounts(_protector).LoadCache(_account.Id, TestCrypto.Key())!));
        Assert.Equal(_account, Accounts(_protector).Load(_account.Id));
    }

    [Fact]
    public void Windows_seals_a_key_of_the_vault_file_and_not_its_megabytes()
    {
        var counting = new CountingProtector();
        var payload = RandomNumberGenerator.GetBytes(300_000);

        Assert.True(Accounts(counting).SaveCache(payload, _account.Id, TestCrypto.Key()));
        Assert.Equal(payload, Accounts(counting).LoadCache(_account.Id, TestCrypto.Key()));

        Assert.Equal(32, counting.LargestSealed);
    }

    [Fact]
    public void A_vault_file_that_Windows_sealed_as_a_whole_opens_and_is_saved_anew()
    {
        Accounts(_protector).SaveCache(Utf8("payload"), _account.Id, TestCrypto.Key());
        SealedFile.Write(Vault, SealedFile.Read(Vault, _protector)!, _protector);
        Assert.StartsWith("VeyloSealed1", File.ReadAllText(Vault));

        // Not with a key that does not open it.
        Assert.Null(Accounts(_protector).LoadCache(_account.Id, TestCrypto.OrganizationKey()));
        Assert.StartsWith("VeyloSealed1", File.ReadAllText(Vault));

        Assert.Equal("payload", Encoding.UTF8.GetString(Accounts(_protector).LoadCache(_account.Id, TestCrypto.Key())!));
        Assert.StartsWith("VeyloSealed2", File.ReadAllText(Vault));
        Assert.Equal("payload", Encoding.UTF8.GetString(Accounts(_protector).LoadCache(_account.Id, TestCrypto.Key())!));

        // It counts as sealed at the next start.
        var once = File.ReadAllBytes(Vault);
        SealedFile.SealPlainFiles(_folder.Path, _protector);
        Assert.Equal(once, File.ReadAllBytes(Vault));
    }

    [Fact]
    public void A_vault_file_changed_or_cut_anywhere_does_not_open()
    {
        Accounts(_protector).SaveCache(Utf8("payload"), _account.Id, TestCrypto.Key());
        var file = File.ReadAllBytes(Vault);

        // After the mark: without it the file counts as one of an earlier version.
        for (var i = "VeyloSealed2\n".Length; i < file.Length; i++)
        {
            var changed = file.ToArray();
            changed[i] ^= 0x80;
            File.WriteAllBytes(Vault, changed);
            Assert.Null(SealedFile.Read(Vault, _protector));
            File.WriteAllBytes(Vault, file[..i]);
            Assert.Null(SealedFile.Read(Vault, _protector));
        }
    }

    private sealed class CountingProtector : IDataProtector
    {
        private readonly FakeProtector _inner = new();

        public int LargestSealed { get; private set; }

        public byte[] Protect(byte[] data)
        {
            LargestSealed = Math.Max(LargestSealed, data.Length);
            return _inner.Protect(data);
        }

        public byte[]? Unprotect(byte[] data) => _inner.Unprotect(data);
    }

    /// <summary>Windows that cannot seal, or that seals what it does not open again.</summary>
    private sealed class BrokenProtector(bool fails) : IDataProtector
    {
        public byte[] Protect(byte[] data) => fails ? throw new CryptographicException() : [1, 2, 3];

        public byte[]? Unprotect(byte[] data) => null;
    }
}

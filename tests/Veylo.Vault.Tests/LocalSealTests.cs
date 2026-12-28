using System.Text;
using Veylo.Crypto;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

/// <summary>
/// The cached vault and the refresh token are sealed with the user key: a program that opens what Windows sealed for
/// this user learns nothing from them while the vault is locked.
/// </summary>
public sealed class LocalSealTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly MemorySecretStore _secrets = new();
    private readonly FakeProtector _protector = new();
    private readonly SavedAccount _account = TestAccounts.Saved();
    private readonly SymmetricKeyPair _key = Key();
    private readonly SymmetricKeyPair _otherKey = OrganizationKey();

    private AccountStore Store => new(_folder.Path, _secrets, _protector);

    private string Vault => Path.Combine(_folder.Path, "Accounts", _account.Id, "vault.json");

    private string TokenName => "refresh." + _account.Id;

    public void Dispose()
    {
        _key.Dispose();
        _otherKey.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void Without_the_user_key_the_seal_of_Windows_shows_nothing_of_the_vault()
    {
        Store.SaveCache(Utf8("""{"profile":{"name":"Owner Name"}}"""), _account.Id, _key);

        var opened = Encoding.Latin1.GetString(SealedFile.Read(Vault, _protector)!);

        Assert.DoesNotContain("Owner Name", opened);
        Assert.DoesNotContain("profile", opened);
        Assert.Null(Store.LoadCache(_account.Id, _otherKey));
        Assert.Equal("""{"profile":{"name":"Owner Name"}}""", Encoding.UTF8.GetString(Store.LoadCache(_account.Id, _key)!));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_vault_of_an_earlier_version_opens_and_is_sealed_by_that(bool sealedByWindows)
    {
        Store.Save(_account);
        File.WriteAllText(Vault, """{"profile":"plain"}""");
        if (sealedByWindows) SealedFile.SealPlainFiles(_folder.Path, _protector);

        Assert.Equal("""{"profile":"plain"}""", Encoding.UTF8.GetString(Store.LoadCache(_account.Id, _key)!));

        Assert.DoesNotContain("profile", Encoding.Latin1.GetString(SealedFile.Read(Vault, _protector)!));
        Assert.Equal("""{"profile":"plain"}""", Encoding.UTF8.GetString(Store.LoadCache(_account.Id, _key)!));
    }

    [Fact]
    public void A_changed_vault_or_one_of_another_account_does_not_open()
    {
        var other = TestAccounts.Saved("other@example.com");
        Store.SaveCache(Utf8("{}"), _account.Id, _key);
        Store.SaveCache(Utf8("{}"), other.Id, _key);
        File.Copy(Path.Combine(_folder.Path, "Accounts", other.Id, "vault.json"), Vault, overwrite: true);
        Assert.Null(Store.LoadCache(_account.Id, _key));

        Store.SaveCache(Utf8("{}"), _account.Id, _key);
        var data = SealedFile.Read(Vault, _protector)!;
        data[^1] ^= 1;
        SealedFile.Write(Vault, data, _protector);
        Assert.Null(Store.LoadCache(_account.Id, _key));
    }

    [Fact]
    public async Task The_refresh_token_is_of_no_use_without_the_user_key()
    {
        await Store.SetRefreshTokenAsync("REFRESH-TOKEN-VALUE", _account.Id, _key);

        var saved = _secrets.Entries[TokenName];
        Assert.DoesNotContain("REFRESH-TOKEN-VALUE", saved);
        Assert.DoesNotContain(Convert.ToBase64String(Utf8("REFRESH-TOKEN-VALUE"))[..^2], saved);
        Assert.Null(await Store.RefreshTokenAsync(_account.Id, _otherKey));
        Assert.Equal("REFRESH-TOKEN-VALUE", await Store.RefreshTokenAsync(_account.Id, _key));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_token_of_an_earlier_version_still_works_and_is_sealed_when_Windows_allows(bool refuses)
    {
        _secrets.Entries[TokenName] = "PLAIN-TOKEN";
        _secrets.RefusesWrites = refuses;

        Assert.Equal("PLAIN-TOKEN", await Store.RefreshTokenAsync(_account.Id, _key));

        Assert.Equal(refuses, _secrets.Entries[TokenName] == "PLAIN-TOKEN");
        Assert.Equal("PLAIN-TOKEN", await Store.RefreshTokenAsync(_account.Id, _key));
    }

    [Theory]
    [InlineData("veylo-sealed-1:")]
    [InlineData("veylo-sealed-1:not base64")]
    [InlineData("veylo-sealed-1:AAAA")]
    public async Task A_damaged_token_counts_as_none(string saved)
    {
        _secrets.Entries[TokenName] = saved;

        Assert.Null(await Store.RefreshTokenAsync(_account.Id, _key));
    }
}

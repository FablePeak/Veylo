using Veylo.Crypto;

namespace Veylo.Vault.Tests;

/// <summary>A made-up account whose user key is the test key, opened by <see cref="SampleVault.Password"/>.</summary>
internal static class TestAccounts
{
    public static readonly ServerEnvironment Server = new ServerEnvironment.SelfHosted(new Uri("https://vault.example.test/"));

    public static SavedAccount Saved(string email = SampleVault.Email)
    {
        var kdf = new KdfConfig.Pbkdf2(600_000);
        var masterKey = Kdf.MasterKey(SampleVault.Password, email, kdf);
        using var stretched = SymmetricKeyPair.Stretched(masterKey);
        using var userKey = TestCrypto.Key();
        return new SavedAccount
        {
            Id = SavedAccount.MakeId(Server, email),
            Email = email,
            Environment = Server,
            Kdf = kdf,
            ProtectedUserKey = EncString.Wrap(userKey.Combined(), stretched).ToString(),
            AddedAt = TestCrypto.Now,
        };
    }
}

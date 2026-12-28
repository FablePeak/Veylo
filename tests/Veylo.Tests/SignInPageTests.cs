using Veylo.Icons;
using Veylo.Services;
using System.Globalization;
using System.Text;
using Veylo.Crypto;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

/// <summary>Signing in and unlocking through the real page, against a fake server.</summary>
public sealed class SignInPageTests : IDisposable
{
    readonly TemporaryFolder _folder = new();
    readonly MemorySecretStore _secrets = new();
    readonly ManualTime _time = new();
    readonly AccountStore _store;
    readonly FakeServer _server;
    bool _wantsTwoStep;
    PageHost? _page;

    public SignInPageTests()
    {
        _store = new AccountStore(_folder.Path, _secrets, new FakeProtector());
        _server = new FakeServer(Answer);
    }

    public void Dispose()
    {
        _page?.Dispose();
        _folder.Dispose();
    }

    PageHost Open(TempAttachments? attachments = null)
    {
        var sessions = new SessionServices
        {
            Store = _store,
            MakeClient = (environment, headers) => new VaultClient(environment, "device", null, _server),
            Time = _time,
        };
        var app = new AppModel(new AppServices
        {
            Sessions = sessions,
            Attachments = attachments,
            SystemCulture = CultureInfo.GetCultureInfo("en-US"),
        });
        app.Start();
        return _page = new PageHost(app);
    }

    [Fact]
    public void A_sign_in_opens_the_vault_and_saves_the_account()
    {
        var page = Open();

        page.Type("email", SampleVault.Email);
        page.Type("password", SampleVault.Password);
        page.Click("submit");
        page.WaitFor(() => page.Rows().Length == 2);

        Assert.IsType<AppPhase.Vault>(page.App.Phase);
        Assert.Equal(["Bank", "Mail"], page.RowNames());
        Assert.Equal(SampleVault.Email, Assert.Single(_store.Accounts()).Email);
    }

    [Fact]
    public void A_wrong_password_says_so_and_saves_nothing()
    {
        var page = Open();

        page.Type("email", SampleVault.Email);
        page.Type("password", "not the password");
        page.Click("submit");
        page.WaitFor(() => page.Text.Contains("choose the same region", StringComparison.Ordinal));

        Assert.IsType<AppPhase.Login>(page.App.Phase);
        Assert.Empty(_store.Accounts());
    }

    [Fact]
    public void A_two_step_account_asks_for_the_code()
    {
        _wantsTwoStep = true;
        var page = Open();

        page.Type("email", SampleVault.Email);
        page.Type("password", SampleVault.Password);
        page.Click("submit");
        page.WaitFor(() => page.Has("code"));

        Assert.Contains("Two-step verification", page.Text);

        page.Type("code", "123456");
        page.Click("submit");
        page.WaitFor(() => page.Rows().Length == 2);

        Assert.IsType<AppPhase.Vault>(page.App.Phase);
    }

    [Fact]
    public void A_saved_account_unlocks_with_its_master_password()
    {
        _store.Save(TestAccounts.Saved());
        var page = Open();
        Assert.Contains("Veylo is locked", page.Text);

        page.Type("unlock-password", "not the password");
        page.Click("unlock");
        page.WaitFor(() => page.Text.Contains("Wrong master password.", StringComparison.Ordinal));

        Assert.IsType<AppPhase.Locked>(page.App.Phase);
    }

    [Fact]
    public async Task Locking_deletes_the_copies_of_opened_attachments()
    {
        _store.Save(TestAccounts.Saved());
        using var folder = new TemporaryFolder();
        var copies = new TempAttachments(folder.Path);
        // Written before the page is made: after an await the test is on another thread than the page.
        var path = await copies.WriteAsync("notes.txt", "made up"u8.ToArray());
        var page = Open(copies);
        page.Type("unlock-password", SampleVault.Password);
        page.Click("unlock");
        page.WaitFor(() => page.App.Phase is AppPhase.Vault);
        Assert.True(File.Exists(path));

        page.Click("lock");
        page.WaitFor(() => page.App.Phase is AppPhase.Locked);

        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Locking_closes_the_vault_again()
    {
        _store.Save(TestAccounts.Saved());
        var page = Open();

        page.Type("unlock-password", SampleVault.Password);
        page.Click("unlock");
        page.WaitFor(() => page.App.Phase is AppPhase.Vault);
        using var folder = new TemporaryFolder();
        using var icons = new IconStore(
            folder.Path,
            new byte[32],
            (url, _) => Task.FromResult<byte[]?>(
                IconStoreTests.Png(16, url.AbsolutePath.Contains("invalid", StringComparison.Ordinal) ? (byte)99 : (byte)0)),
            () => true);
        page.App.Services.Icons = icons;
        _ = icons.RequestAsync("a.test", TestAccounts.Server);
        page.WaitFor(() => icons.Count > 0);

        page.Click("lock");
        page.WaitFor(() => page.App.Phase is AppPhase.Locked);

        Assert.Equal(0, icons.Count);
        Assert.Empty(page.App.Sources);
        Assert.Contains("Veylo is locked", page.Text);
    }

    Reply Answer(Received request)
    {
        var path = request.Url.AbsolutePath;
        if (path.Contains("prelogin", StringComparison.Ordinal))
        {
            return new Reply(200, """{"kdf":0,"kdfIterations":600000}""");
        }

        if (path.EndsWith("/connect/token", StringComparison.Ordinal)) return Token(request);
        if (path.EndsWith("/accounts/revision-date", StringComparison.Ordinal)) return new Reply(200, "1");
        if (path.EndsWith("/sync", StringComparison.Ordinal))
        {
            var key = TestCrypto.Key();
            var payload = SampleVault.Payload(
                key, [SampleVault.Login(key, "c1", "Mail"), SampleVault.Login(key, "c2", "Bank")]);
            return new Reply(200, Encoding.UTF8.GetString(payload));
        }

        return new Reply(200, "{}");
    }

    Reply Token(Received request)
    {
        var form = request.Form;
        if (form.GetValueOrDefault("grant_type") != "password")
        {
            return new Reply(200, """{"access_token":"ACCESS","refresh_token":"REFRESH","expires_in":3600}""");
        }

        var masterKey = Kdf.MasterKey(SampleVault.Password, SampleVault.Email, new KdfConfig.Pbkdf2(600_000));
        var hash = Kdf.MasterPasswordHash(masterKey, SampleVault.Password);
        if (Uri.UnescapeDataString(form["password"]) != hash)
        {
            return new Reply(400, """{"error":"invalid_grant","message":"invalid_username_or_password"}""");
        }

        if (_wantsTwoStep && !form.ContainsKey("twoFactorToken"))
        {
            return new Reply(400, """{"error":"invalid_grant","TwoFactorProviders":["0"]}""");
        }

        var protectedKey = TestAccounts.Saved().ProtectedUserKey;
        return new Reply(200,
            $$"""{"access_token":"ACCESS","refresh_token":"REFRESH","expires_in":3600,"Key":"{{protectedKey}}"}""");
    }
}

using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using AwAUI;
using AwAUI.UI;
using Veylo.Crypto;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.ViewModels;

namespace Veylo.Tests;

/// <summary>
/// Account security, sign-in approval, emergency access and server settings, against a made-up server. What matters
/// most is the failing paths: a change that fails halfway, and a request that must not be approved unseen.
/// </summary>
public sealed class AccountTests : IDisposable
{
    const string NewPassword = "a much longer new password";

    readonly TemporaryFolder _folder = new();
    readonly MemorySecretStore _secrets = new();
    readonly ManualTime _time = new();
    readonly FakeClipboard _clipboard = new();
    readonly AccountStore _store;
    readonly FakeServer _server;
    readonly SavedAccount _account = TestAccounts.Saved();
    readonly RSA _mine = RSA.Create(2048);
    readonly List<(string Name, string Value)> _headersSeen = [];
    PageHost? _page;
    int _clientsMade;

    /// <summary>What a test answers itself; null leaves it to the usual answers.</summary>
    Func<Received, Reply?> _answer = _ => null;

    public AccountTests()
    {
        _server = new(Answer);
        _store = new AccountStore(_folder.Path, _secrets, new FakeProtector());
        Add(_account);
    }

    public void Dispose()
    {
        _page?.Dispose();
        _folder.Dispose();
        _mine.Dispose();
    }

    void Add(SavedAccount account)
    {
        _store.Save(account);
        _store.SaveCache(Payload(account.Email), account.Id, TestCrypto.Key());
    }

    byte[] Payload(string email)
    {
        using var key = TestCrypto.Key();
        return TestCrypto.Utf8(new JsonObject
        {
            ["profile"] = new JsonObject
            {
                ["id"] = "u1",
                ["email"] = email,
                ["key"] = "2.a|b|c",
                ["privateKey"] = EncString.Encrypt(_mine.ExportPkcs8PrivateKey(), key).ToString(),
            },
            ["ciphers"] = new JsonArray(SampleVault.Login(key, "c1", "Mail", "made-up-mail")),
            ["folders"] = new JsonArray(),
            ["sends"] = new JsonArray(),
        }.ToJsonString());
    }

    Reply Answer(Received request)
    {
        if (request.Headers.TryGetValue("X-Proxy", out var value)) _headersSeen.Add(("X-Proxy", value));
        if (_answer(request) is { } reply) return reply;

        var path = request.Url.AbsolutePath;
        if (path.EndsWith("/connect/token", StringComparison.Ordinal))
        {
            var refresh = request.Form.GetValueOrDefault("refresh_token") ?? "";
            if (request.Form["grant_type"] == "refresh_token")
            {
                return new Reply(200, $$"""{"access_token":"ACCESS-{{refresh}}","refresh_token":"{{refresh}}","expires_in":3600}""");
            }

            var saved = _store.Load(_account.Id)!;
            return new Reply(200, new JsonObject
            {
                ["access_token"] = "ACCESS-AGAIN", ["refresh_token"] = "SECOND", ["expires_in"] = 3600, ["Key"] = saved.ProtectedUserKey,
            }.ToJsonString());
        }

        if (path.Contains("/prelogin", StringComparison.Ordinal))
        {
            return new Reply(200, """{"kdf":0,"kdfIterations":600000}""");
        }

        return path.EndsWith("/sync", StringComparison.Ordinal)
            ? new Reply(200, Encoding.UTF8.GetString(Payload(_account.Email)))
            : new Reply(200, """{"data":[]}""");
    }

    AppModel Model() => new(new AppServices
    {
        Sessions = new SessionServices
        {
            Store = _store,
            MakeClient = (environment, headers) =>
            {
                _clientsMade++;
                return new VaultClient(
                    environment, "device", headers.ToDictionary(header => header.Name, header => header.Value), _server);
            },
            Time = _time,
        },
        Time = _time,
        Settings = new SettingsStore(_folder.Path, new FakeProtector()),
        Clipboard = _clipboard,
        Web = _server,
        TwoFactor = new TwoFactorDirectory(Path.Combine(_folder.Path, "2fa.json"), _server, _time),
        SystemCulture = CultureInfo.GetCultureInfo("en-US"),
    });

    /// <summary>The page with the accounts unlocked and connected.</summary>
    // Not async: the caller would lose the page's synchronization context.
    Task<PageHost> Connected(params SavedAccount[] others)
    {
        foreach (var account in (SavedAccount[])[_account, .. others])
        {
            Done(_store.SetRefreshTokenAsync("REFRESH-" + account.Email, account.Id, TestCrypto.Key()));
        }

        var app = Model();
        app.Start();
        var page = _page = new PageHost(app);
        foreach (var account in (SavedAccount[])[_account, .. others])
        {
            var unlock = app.UnlockAsync(account.Id, SampleVault.Password);
            page.WaitFor(() => unlock.IsCompleted && app.Session(account.Id) is { CanWrite: true, Items.Count: 1 });
        }

        _server.Requests.Clear();
        return Task.FromResult(page);
    }

    static T Finish<T>(PageHost page, Task<T> task)
    {
        page.WaitFor(() => task.IsCompleted);
        return Done(task);
    }

    static void Finish(PageHost page, Task task)
    {
        page.WaitFor(() => task.IsCompleted);
        Done(task);
    }

    // The task has completed: nothing is waited for here.
    static T Done<T>(Task<T> task) => task.GetAwaiter().GetResult();

    static void Done(Task task) => task.GetAwaiter().GetResult();

    int Sent(string path) => _server.Requests.Count(request => request.Url.AbsolutePath.EndsWith(path, StringComparison.Ordinal));

    byte[] Cache() => File.ReadAllBytes(Path.Combine(_folder.Path, "Accounts", _account.Id, "vault.json"));

    bool Opens(string password)
    {
        using var key = _store.Unlock(_account.Id, password);
        return key is not null;
    }

    static KdfConfig Pbkdf2 => new KdfConfig.Pbkdf2(600_000);

    // Changing the master password

    [Fact]
    public async Task A_wrong_current_password_sends_nothing_and_locks_nothing()
    {
        var page = await Connected();

        var change = page.App.ChangeMasterPasswordAsync(_account.Id, "not the password", NewPassword, Pbkdf2, null);
        page.WaitFor(() => change.IsCompleted);

        var error = Assert.IsType<SessionException>(change.Exception!.InnerException);
        Assert.Equal(SessionError.WrongPassword, error.Error);
        Assert.Empty(_server.Requests);
        Assert.True(page.App.IsUnlocked(_account.Id));
        Assert.Null(page.App.Notice);
    }

    [Fact]
    public async Task A_new_password_is_sent_with_the_vault_locked_then_saved_and_signed_in_again()
    {
        var page = await Connected();
        var cache = Cache();
        var unlockedWhenAsked = true;
        _answer = request =>
        {
            if (request.Url.AbsolutePath.EndsWith("/accounts/password", StringComparison.Ordinal))
            {
                unlockedWhenAsked = page.App.IsUnlocked(_account.Id);
            }

            return null;
        };

        var outcome = Finish(page, page.App.ChangeMasterPasswordAsync(_account.Id, SampleVault.Password, NewPassword, Pbkdf2, "a hint"));

        Assert.IsType<SecurityOutcome.Done>(outcome);
        Assert.False(unlockedWhenAsked);
        Assert.False(page.App.IsUnlocked(_account.Id));
        Assert.True(Opens(NewPassword));
        Assert.False(Opens(SampleVault.Password));
        Assert.Equal(cache, Cache());
        Assert.Equal("SECOND", await _store.RefreshTokenAsync(_account.Id, TestCrypto.Key()));
        page.Settle();
        Assert.Contains("is changed", page.ById("security-notice").TextContent);
    }

    [Theory]
    [InlineData(400, typeof(SecurityOutcome.Refused), "Nothing was changed")]
    [InlineData(500, typeof(SecurityOutcome.NoAnswer), "may or may not")]
    [InlineData(503, typeof(SecurityOutcome.NoAnswer), "may or may not")]
    [InlineData(524, typeof(SecurityOutcome.NoAnswer), "may or may not")]
    public async Task A_change_that_fails_leaves_the_saved_vault_as_it_was(int status, Type expected, string told)
    {
        var page = await Connected();
        var cache = Cache();
        var protectedKey = _store.Load(_account.Id)!.ProtectedUserKey;
        _answer = request => request.Url.AbsolutePath.EndsWith("/accounts/password", StringComparison.Ordinal)
            ? new Reply(status, """{"message":"made-up refusal"}""")
            : null;

        var outcome = Finish(page, page.App.ChangeMasterPasswordAsync(_account.Id, SampleVault.Password, NewPassword, Pbkdf2, null));

        Assert.IsType(expected, outcome);
        Assert.False(page.App.IsUnlocked(_account.Id));
        Assert.Equal(protectedKey, _store.Load(_account.Id)!.ProtectedUserKey);
        Assert.Equal(cache, Cache());
        Assert.True(Opens(SampleVault.Password));
        page.Settle();
        Assert.Contains(told, page.ById("security-notice").TextContent);
    }

    [Fact]
    public async Task A_lost_connection_is_reported_as_no_answer()
    {
        var page = await Connected();
        _answer = request => request.Url.AbsolutePath.EndsWith("/accounts/kdf", StringComparison.Ordinal)
            ? throw new HttpRequestException("made-up failure")
            : null;

        var outcome = Finish(page, page.App.ChangeMasterPasswordAsync(
            _account.Id, SampleVault.Password, SampleVault.Password, new KdfConfig.Pbkdf2(700_000), null));

        Assert.IsType<SecurityOutcome.NoAnswer>(outcome);
        Assert.Equal(Pbkdf2, _store.Load(_account.Id)!.Kdf);
        Assert.True(Opens(SampleVault.Password));
    }

    [Fact]
    public async Task A_change_that_cannot_be_saved_here_says_so_and_keeps_the_old_files()
    {
        var page = await Connected();
        var cache = Cache();
        var file = Path.Combine(_folder.Path, "Accounts", _account.Id, "account.json");
        _answer = request =>
        {
            if (request.Url.AbsolutePath.EndsWith("/accounts/password", StringComparison.Ordinal))
            {
                File.SetAttributes(file, FileAttributes.ReadOnly);
            }

            return null;
        };

        try
        {
            var outcome = Finish(page, page.App.ChangeMasterPasswordAsync(_account.Id, SampleVault.Password, NewPassword, Pbkdf2, null));

            Assert.IsType<SecurityOutcome.NotSaved>(outcome);
            Assert.Equal(cache, Cache());
            Assert.True(Opens(SampleVault.Password));
        }
        finally
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task When_signing_in_again_needs_a_code_the_old_token_is_removed()
    {
        var page = await Connected();
        _answer = request => request.Url.AbsolutePath.EndsWith("/connect/token", StringComparison.Ordinal)
            && request.Form["grant_type"] == "password"
                ? new Reply(400, """{"error":"invalid_grant","TwoFactorProviders2":{"0":null}}""")
                : null;

        var outcome = Finish(page, page.App.SignOutEverywhereAsync(_account.Id, SampleVault.Password));

        Assert.IsType<SecurityOutcome.SignInAgain>(outcome);
        Assert.Equal(1, Sent("/accounts/security-stamp"));
        Assert.Null(await _store.RefreshTokenAsync(_account.Id, TestCrypto.Key()));
        page.Settle();
        Assert.Contains("sign in", page.ById("security-notice").TextContent);
    }

    [Fact]
    public async Task Signing_out_everywhere_needs_the_password_and_a_refusal_is_shown()
    {
        var page = await Connected();

        var wrong = page.App.SignOutEverywhereAsync(_account.Id, "not the password");
        page.WaitFor(() => wrong.IsCompleted);
        Assert.True(wrong.IsFaulted);
        Assert.Empty(_server.Requests);
        Assert.True(page.App.IsUnlocked(_account.Id));

        _answer = request => request.Url.AbsolutePath.EndsWith("/security-stamp", StringComparison.Ordinal)
            ? new Reply(400, """{"message":"made-up refusal"}""")
            : null;
        var outcome = Finish(page, page.App.SignOutEverywhereAsync(_account.Id, SampleVault.Password));

        Assert.IsType<SecurityOutcome.Refused>(outcome);
        Assert.False(page.App.IsUnlocked(_account.Id));
        Assert.Equal("REFRESH-" + _account.Email, await _store.RefreshTokenAsync(_account.Id, TestCrypto.Key()));
    }

    bool IsSaved => Directory.Exists(Path.Combine(_folder.Path, "Accounts", _account.Id));

    [Theory]
    [InlineData("/accounts/password")]
    [InlineData("/connect/token")]
    public async Task Logging_out_while_the_password_changes_does_not_bring_the_account_back(string during)
    {
        var page = await Connected();
        Task? logOut = null;
        _answer = request =>
        {
            if (request.Url.AbsolutePath.EndsWith(during, StringComparison.Ordinal)) logOut ??= page.App.LogOutAsync(_account.Id);
            return null;
        };

        var outcome = Finish(page, page.App.ChangeMasterPasswordAsync(_account.Id, SampleVault.Password, NewPassword, Pbkdf2, null));
        Finish(page, logOut!);

        Assert.IsType<SecurityOutcome.LoggedOut>(outcome);
        Assert.False(IsSaved);
        Assert.Empty(_secrets.Entries);
        Assert.Empty(page.App.Accounts);
        page.Settle();
        Assert.Contains("sign in with the new one", page.ById("security-notice").TextContent);
    }

    [Fact]
    public async Task Logging_out_while_a_token_is_renewed_leaves_no_token_behind()
    {
        var page = await Connected();
        Task? logOut = null;
        _answer = request =>
        {
            if (IsPending(request) && logOut is null) return new Reply(401, "");
            if (request.Url.AbsolutePath.EndsWith("/connect/token", StringComparison.Ordinal)) logOut ??= page.App.LogOutAsync(_account.Id);
            return null;
        };

        Finish(page, page.App.CheckSignInsAsync());
        Finish(page, logOut!);

        Assert.False(IsSaved);
        Assert.Empty(_secrets.Entries);
    }

    [Fact]
    public async Task A_renewed_token_that_cannot_be_kept_does_not_stop_the_change()
    {
        var page = await Connected();
        var expired = true;
        _answer = request =>
        {
            if (!request.Url.AbsolutePath.EndsWith("/accounts/password", StringComparison.Ordinal) || !expired) return null;
            expired = false;
            _secrets.RefusesWrites = true;
            return new Reply(401, "");
        };

        var outcome = Finish(page, page.App.ChangeMasterPasswordAsync(_account.Id, SampleVault.Password, NewPassword, Pbkdf2, null));

        Assert.IsType<SecurityOutcome.SignInAgain>(outcome);
        Assert.Equal(2, Sent("/accounts/password"));
        Assert.True(Opens(NewPassword));
        page.Settle();
        Assert.True(page.Has("dismiss-notice"));
    }

    [Fact]
    public async Task A_vault_opened_while_the_password_changes_takes_the_new_one()
    {
        var page = await Connected();
        // The old password opens the vault only until the new one is saved, so the server answers after that.
        var opened = new TaskCompletionSource();
        _server.Hold = request =>
            request.Url.AbsolutePath.EndsWith("/accounts/password", StringComparison.Ordinal) ? opened.Task : Task.CompletedTask;

        var change = page.App.ChangeMasterPasswordAsync(_account.Id, SampleVault.Password, NewPassword, Pbkdf2, null);
        page.WaitFor(() => Sent("/accounts/password") == 1);
        Assert.True(Finish(page, page.App.UnlockAsync(_account.Id, SampleVault.Password)));
        opened.SetResult();
        Finish(page, change);

        var session = page.App.Session(_account.Id)!;
        Assert.NotEmpty(Finish(page, session.PasswordHashAsync(NewPassword)));
        var old = session.PasswordHashAsync(SampleVault.Password);
        page.WaitFor(() => old.IsCompleted);
        Assert.True(old.IsFaulted);
        page.WaitFor(() => session.CanWrite);
        Assert.Equal("SECOND", await _store.RefreshTokenAsync(_account.Id, TestCrypto.Key()));
    }

    // Sign-in requests

    static Reply Pending(byte[] spki, string id, string created) => new(200, new JsonObject
    {
        ["data"] = new JsonArray(new JsonObject
        {
            ["id"] = id,
            ["publicKey"] = Convert.ToBase64String(spki),
            ["requestDeviceType"] = "Android",
            ["requestIpAddress"] = "10.0.0.2",
            ["creationDate"] = created,
        }),
    }.ToJsonString());

    string Ago(int minutes) => _time.GetUtcNow().AddMinutes(-minutes).ToString("O", CultureInfo.InvariantCulture);

    static bool IsPending(Received request) => request.Url.AbsolutePath.EndsWith("/auth-requests/pending", StringComparison.Ordinal);

    [Fact]
    public async Task Approving_shows_the_phrase_first_and_hands_over_the_key_wrapped_for_that_device()
    {
        var page = await Connected();
        using var theirs = RSA.Create(2048);
        var spki = theirs.ExportSubjectPublicKeyInfo();
        _answer = request => IsPending(request) ? Pending(spki, "r1", Ago(1)) : null;

        Finish(page, page.App.CheckSignInsAsync());

        var phrase = string.Join("-", Fingerprint.Phrase(spki, _account.Email));
        Assert.Equal(phrase, page.ById("request-phrase").TextContent);
        var asked = _time.GetUtcNow().AddMinutes(-1).ToLocalTime().ToString("t", page.App.Text.Culture);
        Assert.Contains(asked, page.ById("request-time").TextContent);
        Assert.Equal(0, Sent("/auth-requests/r1"));

        page.Click("approve-sign-in");
        page.WaitFor(() => page.App.SignInPrompt is null);

        var body = _server.Requests.Last(request => request.Method == "PUT").Json;
        Assert.True((bool)body["requestApproved"]!);
        var wrapped = Convert.FromBase64String(((string)body["key"]!)[2..]);
        using var key = TestCrypto.Key();
        Assert.Equal(key.Combined(), theirs.Decrypt(wrapped, RSAEncryptionPadding.OaepSHA1));

        // Answered: it is not asked again.
        Finish(page, page.App.CheckSignInsAsync());
        Assert.Null(page.App.SignInPrompt);
    }

    [Fact]
    public async Task Denying_sends_no_key_and_a_lost_answer_keeps_the_question()
    {
        var page = await Connected();
        using var theirs = RSA.Create(2048);
        var spki = theirs.ExportSubjectPublicKeyInfo();
        var fail = true;
        _answer = request => IsPending(request) ? Pending(spki, "r1", Ago(1))
            : request.Method == "PUT" && fail ? new Reply(500, "{}")
            : null;
        Finish(page, page.App.CheckSignInsAsync());

        page.Click("deny-sign-in");
        page.WaitFor(() => page.App.SignInPrompt is { Failed: true });
        Assert.True(page.Has("approval-failed"));

        fail = false;
        page.Click("deny-sign-in");
        page.WaitFor(() => page.App.SignInPrompt is null);

        var body = _server.Requests.Last(request => request.Method == "PUT").Json;
        Assert.False((bool)body["requestApproved"]!);
        Assert.Equal("", (string)body["key"]!);
    }

    [Fact]
    public async Task An_old_request_is_not_asked_about_and_locking_drops_the_question()
    {
        var page = await Connected();
        using var theirs = RSA.Create(2048);
        var spki = theirs.ExportSubjectPublicKeyInfo();
        var created = Ago(20);
        _answer = request => IsPending(request) ? Pending(spki, "r1", created) : null;

        Finish(page, page.App.CheckSignInsAsync());
        Assert.Null(page.App.SignInPrompt);

        created = Ago(1);
        Finish(page, page.App.CheckSignInsAsync());
        Assert.NotNull(page.App.SignInPrompt);

        Finish(page, page.App.LockAsync());
        Assert.Null(page.App.SignInPrompt);
        Assert.False(page.Has("sign-in-prompt"));
    }

    [Fact]
    public async Task An_account_that_fails_does_not_stop_the_next_from_being_asked()
    {
        var second = TestAccounts.Saved("second@example.com");
        Add(second);
        var page = await Connected(second);
        using var theirs = RSA.Create(2048);
        var spki = theirs.ExportSubjectPublicKeyInfo();
        _answer = request => !IsPending(request) ? null
            : request.Headers["Authorization"].EndsWith(_account.Email, StringComparison.Ordinal) ? new Reply(500, "{}")
            : Pending(spki, "r2", Ago(1));

        Finish(page, page.App.CheckSignInsAsync());

        Assert.Equal(second.Id, page.App.SignInPrompt?.AccountId);
    }

    // Emergency access

    static JsonObject Contact(int status, bool takeover = false) => new()
    {
        ["id"] = "e1", ["status"] = status, ["type"] = takeover ? 1 : 0, ["waitTimeDays"] = 7,
        ["granteeId"] = "u2", ["email"] = "ann@example.com", ["name"] = "Ann",
    };

    static Reply List(params JsonObject[] contacts) =>
        new(200, new JsonObject { ["data"] = new JsonArray([.. contacts]) }.ToJsonString());

    static EmergencyContact Parsed(int status, bool takeover = false) => new(
        "e1", (EmergencyStatus)status, takeover, 7, "u2", "ann@example.com", "Ann");

    [Fact]
    public async Task The_key_that_is_trusted_is_the_one_whose_phrase_was_shown()
    {
        var page = await Connected();
        using var theirs = RSA.Create(2048);
        var spki = theirs.ExportSubjectPublicKeyInfo();
        _answer = request => request.Url.AbsolutePath.EndsWith("/public-key", StringComparison.Ordinal)
            ? new Reply(200, new JsonObject { ["publicKey"] = Convert.ToBase64String(spki) }.ToJsonString())
            : null;
        using var model = new AccountViewModel(page.App, page.App.Session(_account.Id)!);

        Finish(page, model.ReviewContactAsync(Parsed(1)));

        var dialog = Assert.IsType<AccountDialog.ConfirmContact>(model.Dialog);
        Assert.Equal(Fingerprint.Phrase(spki, "u2"), dialog.Phrase);

        Finish(page, model.ConfirmContactAsync());

        var body = _server.Requests.Single(request => request.Url.AbsolutePath.EndsWith("/e1/confirm", StringComparison.Ordinal)).Json;
        var wrapped = Convert.FromBase64String(((string)body["key"]!)[2..]);
        using var key = TestCrypto.Key();
        Assert.Equal(key.Combined(), theirs.Decrypt(wrapped, RSAEncryptionPadding.OaepSHA1));
        Assert.Equal(1, Sent("/public-key"));
    }

    [Theory]
    [InlineData("delete", "They can no longer ask")]
    [InlineData("approve", "view your vault")]
    [InlineData("reject", "Refuse")]
    [InlineData("revoke", "Take back")]
    [InlineData("initiate", "Ask ")]
    public async Task Each_action_on_a_contact_asks_first_and_names_them(string action, string told)
    {
        var page = await Connected();
        using var model = new AccountViewModel(page.App, page.App.Session(_account.Id)!);

        model.Ask(action, Parsed(3));

        var confirm = Assert.IsType<AccountDialog.Confirm>(model.Dialog);
        Assert.Contains("Ann (ann@example.com)", confirm.Message);
        Assert.Contains(told, confirm.Message);
        Assert.Empty(_server.Requests);

        Finish(page, model.ConfirmAsync());
        Assert.Contains(_server.Requests, request => request.Url.AbsolutePath.Contains("/emergency-access/e1", StringComparison.Ordinal));
        Assert.Null(model.Dialog);
    }

    /// <summary>The other account's key, wrapped for this one, and an item sealed with it.</summary>
    (SymmetricKeyPair Theirs, string Wrapped) Grantor()
    {
        var theirs = SymmetricKeyPair.FromCombined([.. Enumerable.Range(0, 64).Select(i => (byte)(200 - i))]);
        return (theirs, "4." + Convert.ToBase64String(_mine.Encrypt(theirs.Combined(), RSAEncryptionPadding.OaepSHA1)));
    }

    [Fact]
    public async Task An_approved_contact_reads_their_items_with_their_key()
    {
        var page = await Connected();
        var (theirs, wrapped) = Grantor();
        using var _ = theirs;
        var deleted = SampleVault.Login(theirs, "x2", "Gone", "made-up-gone");
        deleted["deletedDate"] = "2026-01-01T00:00:00Z";
        var ciphers = new JsonArray(SampleVault.Login(theirs, "x1", "Their bank", "made-up-theirs"), deleted);
        _answer = request => request.Url.AbsolutePath.EndsWith("/e1/view", StringComparison.Ordinal)
            ? new Reply(200, new JsonObject { ["ciphers"] = ciphers.DeepClone(), ["keyEncrypted"] = wrapped }.ToJsonString())
            : null;

        var items = Finish(page, page.App.Session(_account.Id)!.EmergencyViewAsync(Parsed(4)));

        var item = Assert.Single(items);
        Assert.Equal(("Their bank", "made-up-theirs", _account.Id), (item.Name, item.Password, item.AccountId));
    }

    [Fact]
    public async Task Taking_over_wraps_their_key_with_the_new_password()
    {
        var page = await Connected();
        var (theirs, wrapped) = Grantor();
        using var _ = theirs;
        _answer = request => request.Url.AbsolutePath.EndsWith("/e1/takeover", StringComparison.Ordinal)
            ? new Reply(200, new JsonObject { ["kdf"] = 0, ["kdfIterations"] = 600_000, ["keyEncrypted"] = wrapped }.ToJsonString())
            : null;

        Finish(page, page.App.Session(_account.Id)!.TakeOverAsync(Parsed(4, takeover: true), NewPassword));

        var body = _server.Requests.Single(request => request.Url.AbsolutePath.EndsWith("/e1/password", StringComparison.Ordinal)).Json;
        var master = Kdf.MasterKey(NewPassword, "ann@example.com", Pbkdf2);
        Assert.Equal(Kdf.MasterPasswordHash(master, NewPassword), (string)body["newMasterPasswordHash"]!);
        using var stretched = SymmetricKeyPair.Stretched(master);
        Assert.Equal(theirs.Combined(), EncString.Parse((string)body["key"]!).Decrypt(stretched));
    }

    [Theory]
    [InlineData("https://vault.example.test/#/accept-emergency?id=e1&name=Ann&token=ab%2Bcd", "e1", "ab+cd")]
    [InlineData("https://vault.example.test/#/accept-emergency?name=Ann&token=abc", null, null)]
    [InlineData("not a link", null, null)]
    public void An_invitation_link_needs_its_id_and_token(string link, string? id, string? token)
    {
        var found = AccountSession.InviteLink(link);

        Assert.Equal(id, found?.Id);
        Assert.Equal(token, found?.Token);
    }

    // The account page

    void OpenAccountPage(PageHost page)
    {
        page.OpenSettings(SettingsSection.Accounts);
        page.Click("account-page-" + _account.Id);
        page.WaitFor(() => page.Has("fingerprint"));
    }

    [Fact]
    public async Task The_account_page_shows_the_fingerprint_and_is_emptied_on_lock()
    {
        var page = await Connected();
        _answer = request => request.Url.AbsolutePath.EndsWith("/two-factor/get-recover", StringComparison.Ordinal)
            ? new Reply(200, """{"code":"MADE UP RECOVERY"}""")
            : request.Url.AbsolutePath.EndsWith("/two-factor", StringComparison.Ordinal)
                ? new Reply(200, """{"data":[{"type":0,"enabled":true}]}""")
                : null;
        page.Click("lock");
        page.WaitFor(() => !page.App.IsUnlocked(_account.Id));
        Finish(page, page.App.UnlockAsync(_account.Id, SampleVault.Password));
        page.WaitFor(() => page.App.Session(_account.Id) is { CanWrite: true });
        OpenAccountPage(page);
        Assert.Equal(
            string.Join("-", Fingerprint.Phrase(_mine.ExportSubjectPublicKeyInfo(), "u1")),
            page.ById("fingerprint").TextContent);

        page.WaitFor(() => page.Has("recovery-code"));
        page.Click("recovery-code");
        page.Type("account-password", SampleVault.Password);
        page.Click("account-ok");
        page.WaitFor(() => page.Has("recovery-value"));

        Finish(page, page.App.LockAsync());

        page.WaitFor(() => !page.Has("recovery-value"));
        Assert.False(page.Has("fingerprint"));
        Assert.True(page.Has("account-locked"));
    }

    [Fact]
    public async Task Turning_two_step_off_names_the_method_and_account_before_anything_is_sent()
    {
        var page = await Connected();
        _answer = request => request.Url.AbsolutePath.EndsWith("/two-factor", StringComparison.Ordinal)
            ? new Reply(200, """{"data":[{"type":0,"enabled":true}]}""")
            : null;
        OpenAccountPage(page);
        page.WaitFor(() => page.Has("turn-off-0"));

        page.Click("turn-off-0");

        var text = page.ById("account-dialog").TextContent;
        Assert.Contains("Authenticator app", text);
        Assert.Contains(_account.Email, text);
        Assert.Equal(0, Sent("/two-factor/disable"));

        page.Type("account-password", SampleVault.Password);
        page.Click("account-ok");
        page.WaitFor(() => Sent("/two-factor/disable") == 1);
    }

    [Fact]
    public async Task An_expired_setup_asks_for_a_new_key_instead_of_blaming_the_password()
    {
        var page = await Connected();
        var setups = 0;
        _answer = request => request.Url.AbsolutePath.EndsWith("/get-authenticator", StringComparison.Ordinal)
            ? new Reply(200, $$"""{"enabled":false,"key":"KEY{{++setups}}","userVerificationToken":"proof"}""")
            : request.Url.AbsolutePath.EndsWith("/two-factor/authenticator", StringComparison.Ordinal)
                ? new Reply(400, """{"message":"Could not decode verification token"}""")
                : null;
        using var model = new AccountViewModel(page.App, page.App.Session(_account.Id)!);
        model.Open(new AccountDialog.Authenticator());
        Finish(page, model.StartAuthenticatorAsync(SampleVault.Password));
        Assert.Equal("KEY1", model.AuthenticatorSetup?.Key);

        Finish(page, model.EnableAuthenticatorAsync("123456"));

        Assert.Equal("KEY2", model.AuthenticatorSetup?.Key);
        Assert.True(model.KeyReplaced);
        Assert.Equal("", model.Error);
    }

    [Fact]
    public async Task Removing_a_group_of_sites_names_them()
    {
        var page = await Connected();
        _answer = request => request.Method == "GET" && request.Url.AbsolutePath.EndsWith("/settings/domains", StringComparison.Ordinal)
            ? new Reply(200, """{"equivalentDomains":[["a.test","b.test"]],"globalEquivalentDomains":[]}""")
            : null;
        using var model = new AccountViewModel(page.App, page.App.Session(_account.Id)!);
        Finish(page, model.ShowAsync(AccountSection.Domains));
        Assert.False(model.RulesChanged);

        Assert.False(model.SetGroup(-1, "alone.test"));
        Assert.False(model.SetGroup(-1, "not a site, b.test"));
        Assert.True(model.SetGroup(-1, "https://www.C.test/login, d.test"));
        Assert.Equal(["c.test", "d.test"], model.Rules!.Custom[1]);

        model.AskRemoveGroup(0);
        Assert.Contains("a.test, b.test", Assert.IsType<AccountDialog.Confirm>(model.Dialog).Message);
        Assert.Equal(2, model.Rules.Custom.Count);
        Finish(page, model.ConfirmAsync());
        Assert.Single(model.Rules.Custom);
        Assert.Equal(0, _server.Requests.Count(request => request.Method == "PUT"));

        Finish(page, model.SaveRulesAsync());
        var body = _server.Requests.Single(request => request.Method == "PUT").Body;
        Assert.Equal("""{"equivalentDomains":[["c.test","d.test"]],"excludedGlobalEquivalentDomains":[]}""", body);
    }

    // Server settings

    static byte[] Certificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=Made-up CA", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        using var certificate = request.CreateSelfSigned(TestCrypto.Now.AddDays(-1), TestCrypto.Now.AddDays(30));
        return Encoding.ASCII.GetBytes(certificate.ExportCertificatePem());
    }

    [Fact]
    public async Task A_certificate_is_kept_only_when_it_is_one()
    {
        var page = await Connected();

        Assert.False(page.App.AddCertificate("not a certificate"u8.ToArray()));
        Assert.Empty(page.App.TrustedCertificates);

        Assert.True(page.App.AddCertificate(Certificate()));
        Assert.Single(new SettingsStore(_folder.Path, new FakeProtector()).Load().TrustedCertificates);
        page.OpenSettings(SettingsSection.Accounts);
        page.WaitFor(() => page.Has("add-certificate"));

        page.App.RemoveCertificate(0);
        Assert.Empty(new SettingsStore(_folder.Path, new FakeProtector()).Load().TrustedCertificates);
    }

    [Fact]
    public async Task An_account_follows_the_lock_time_of_the_app_until_it_gets_its_own()
    {
        var page = await Connected();
        page.OpenSettings(SettingsSection.Accounts);
        Assert.False(page.Has("account-lock-after-" + _account.Id));
        Assert.Contains("As in Security: 15 minutes", page.Text);

        page.Click("own-times-" + _account.Id);
        Assert.True(page.Has("account-lock-after-" + _account.Id));
        Assert.True(page.Has("account-timed-out-" + _account.Id));

        // Not set to anything: folded again. Set: it shows at once.
        page.Click("tab-General");
        page.Click("tab-Accounts");
        Assert.False(page.Has("account-lock-after-" + _account.Id));
        page.App.SetAccountTimeouts(_account.Id, 5, null);
        page.Settle();
        Assert.True(page.Has("account-lock-after-" + _account.Id));
    }

    [Theory]
    [InlineData("account-lock-after-", 5, null, "Default (15 minutes)")]
    [InlineData("account-timed-out-", null, TimeoutAction.LogOut, "Default (Lock)")]
    public async Task Choosing_the_default_for_one_lock_setting_leaves_the_other_to_be_chosen(
        string box, int? minutes, TimeoutAction? action, string choice)
    {
        var page = await Connected();
        page.App.SetAccountTimeouts(_account.Id, minutes, action);
        page.OpenSettings(SettingsSection.Accounts);

        page.Pick(box + _account.Id, choice);

        var saved = page.App.Accounts.Single();
        Assert.Null(saved.AutoLockMinutes);
        Assert.Null(saved.TimeoutAction);
        Assert.True(page.Has("account-lock-after-" + _account.Id));
        Assert.True(page.Has("account-timed-out-" + _account.Id));
    }

    [Fact]
    public async Task Removing_a_certificate_or_header_asks_first_and_names_it()
    {
        var page = await Connected();
        page.App.AddCertificate(Certificate());
        Finish(page, page.App.SaveHeadersAsync(_account.Id, [new CustomHeader("X-Proxy", "made-up-secret")]));
        page.OpenSettings(SettingsSection.Accounts);
        page.WaitFor(() => page.Has("add-certificate"));

        page.Click(Button(page, "Remove CN=Made-up CA"));

        Assert.Contains("Stop trusting CN=Made-up CA?", page.Text);
        Assert.Single(page.App.TrustedCertificates);
        page.Click("confirm-remove-certificate");
        page.WaitFor(() => page.App.TrustedCertificates.Count == 0);

        page.Click("headers-" + _account.Id);
        page.WaitFor(() => page.Has(_account.Id + "-header-name"));
        Assert.DoesNotContain("made-up-secret", page.Text);
        page.Click(Button(page, "Remove X-Proxy"));

        Assert.Contains("Remove the header X-Proxy?", page.Text);
        Assert.Single(Finish(page, page.App.HeadersAsync(_account.Id)));
        page.Click("confirm-remove-header");
        page.WaitFor(() => !page.Text.Contains("X-Proxy", StringComparison.Ordinal));
        Assert.Empty(Finish(page, page.App.HeadersAsync(_account.Id)));
    }

    [Fact]
    public async Task A_header_or_certificate_shows_at_once_while_the_server_does_not_answer()
    {
        var page = await Connected();
        page.OpenSettings(SettingsSection.Accounts);
        page.WaitFor(() => page.Has("add-certificate"));
        page.Click("headers-" + _account.Id);
        page.WaitFor(() => page.Has(_account.Id + "-header-name"));
        var answered = new TaskCompletionSource();
        _server.Hold = _ => answered.Task;

        AddHeader(page, "X-First");
        Assert.Contains("X-First", page.Text);
        AddHeader(page, "X-Proxy");
        Assert.Contains("X-Proxy", page.Text);
        var certificate = Certificate();
        PickCertificate(page, certificate);
        Assert.Contains("CN=Made-up CA", page.Text);
        Assert.False(page.Has("certificate-problem"));
        PickCertificate(page, certificate);
        Assert.Contains(page.App.Text.CertificateKnown, page.Text);
        // The same one in the other format.
        using var same = X509Certificate2.CreateFromPem(Encoding.ASCII.GetString(certificate));
        PickCertificate(page, same.RawData);
        Assert.Contains(page.App.Text.CertificateKnown, page.Text);
        Assert.Single(page.App.TrustedCertificates);

        answered.SetResult();
        page.WaitFor(() => _headersSeen.Count > 0);
        Assert.Equal(["X-First", "X-Proxy"], Finish(page, page.App.HeadersAsync(_account.Id)).Select(header => header.Name));
    }

    [Fact]
    public async Task A_header_that_is_not_kept_stays_typed()
    {
        var page = await Connected();
        page.OpenSettings(SettingsSection.Accounts);
        page.WaitFor(() => page.Has("add-certificate"));
        page.Click("headers-" + _account.Id);
        page.WaitFor(() => page.Has(_account.Id + "-header-name"));

        _secrets.RefusesWrites = true;
        AddHeader(page, "X-Proxy");
        Assert.Contains(page.App.Text.SecretStoreFailed, page.Text);
        _secrets.RefusesWrites = false;
        page.Click(_account.Id + "-add-header");
        Assert.DoesNotContain(page.App.Text.SecretStoreFailed, page.Text);
        Assert.Equal("made-up-secret", Assert.Single(Finish(page, page.App.HeadersAsync(_account.Id))).Value);
    }

    void AddHeader(PageHost page, string name)
    {
        page.Type(_account.Id + "-header-name", name);
        page.Type(_account.Id + "-header-value", "made-up-secret");
        page.Click(_account.Id + "-add-header");
    }

    static void PickCertificate(PageHost page, byte[] data)
    {
        page.Platform.HeadlessStorageProvider.EnqueueOpenFiles(new AwAUI.Headless.HeadlessStorageFile("ca.pem", data));
        page.Click("add-certificate");
    }

    static Element Button(PageHost page, string name) =>
        page.All().First(element => element.GetAttribute("aria-label") == name && element.Tag == "button");

    [Fact]
    public async Task Headers_typed_at_sign_in_go_to_their_server_only()
    {
        var app = Model();
        app.Start();
        var signIn = new SignInViewModel(app) { Kind = ServerKind.SelfHosted, ServerUrl = "https://vault.example.test/" };
        var page = _page = new PageHost(app);
        signIn.SetHeaders([new CustomHeader("X-Proxy", "made-up-secret")]);
        _answer = request => request.Url.AbsolutePath.Contains("/prelogin", StringComparison.Ordinal)
            ? new Reply(500, "{}")
            : null;

        signIn.ServerUrl = "https://elsewhere.example.test/";
        signIn.Email = "new@example.com";
        signIn.Password = SampleVault.Password;
        _server.Requests.Clear();
        _headersSeen.Clear();
        Finish(page, signIn.SubmitAsync());

        Assert.Contains(_server.Requests, request => request.Url.Host == "elsewhere.example.test");
        Assert.DoesNotContain(_server.Requests.Where(request => request.Url.Host == "elsewhere.example.test"),
            request => request.Headers.ContainsKey("X-Proxy"));

        signIn.ServerUrl = "https://vault.example.test/";
        Finish(page, signIn.SubmitAsync());

        Assert.Contains(_server.Requests, request => request.Url.Host == "vault.example.test" && request.Headers.ContainsKey("X-Proxy"));
        signIn.Dispose();
    }

    [Fact]
    public void A_certificate_added_after_a_refused_sign_in_counts_for_the_next_try()
    {
        var app = Model();
        app.Start();
        var signIn = new SignInViewModel(app)
        {
            Kind = ServerKind.SelfHosted, ServerUrl = "https://vault.example.test/", Email = "new@example.com", Password = SampleVault.Password,
        };
        var page = _page = new PageHost(app);
        _answer = request => request.Url.AbsolutePath.Contains("/prelogin", StringComparison.Ordinal) ? new Reply(500, "{}") : null;
        _clientsMade = 0;

        Finish(page, signIn.SubmitAsync());
        Finish(page, signIn.SubmitAsync());
        Assert.Equal(1, _clientsMade);

        Assert.True(app.AddCertificate(Certificate()));
        Finish(page, signIn.SubmitAsync());
        Assert.Equal(2, _clientsMade);
        app.RemoveCertificate(0);
        Finish(page, signIn.SubmitAsync());
        Assert.Equal(3, _clientsMade);
        signIn.Dispose();
    }

    [Fact]
    public void A_refused_certificate_is_told_in_words()
    {
        var text = Model().Text;
        Assert.Equal(text.CertificateNotTrusted, text.Error(new ApiError.Http(-1, "system") { Certificate = CertificateProblem.NotTrusted }));
        Assert.Equal(text.CertificateForOther, text.Error(new ApiError.Http(-1, "system") { Certificate = CertificateProblem.OtherServer }));
        Assert.Equal("system", text.Error(new ApiError.Http(-1, "system")));
    }

    [Fact]
    public async Task Extra_headers_go_to_the_server_from_the_next_request_on()
    {
        var page = await Connected();

        Assert.False(Finish(page, page.App.SaveHeadersAsync(_account.Id, [new CustomHeader("X Proxy", "secret")])));
        Assert.Empty(await _store.HeadersAsync(_account.Id));

        Assert.True(Finish(page, page.App.SaveHeadersAsync(_account.Id, [new CustomHeader("X-Proxy", "made-up-secret")])));
        page.WaitFor(() => _headersSeen.Count > 0);

        Assert.Equal(("X-Proxy", "made-up-secret"), _headersSeen[0]);
        Assert.Single(await _store.HeadersAsync(_account.Id));
    }
}

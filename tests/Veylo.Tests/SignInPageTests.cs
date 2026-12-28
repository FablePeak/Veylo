using Veylo.Icons;
using Veylo.Services;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.Crypto;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.ViewModels;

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
    string? _accessCode;
    string? _askedWith;
    bool _approved;
    string? _wrongCode;

    /// <summary>The answers about signing in with another device.</summary>
    Func<Received, Reply?> _answerDevice = _ => null;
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

    PageHost Open(TempAttachments? attachments = null, bool motion = false)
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
            Time = _time,
            SystemCulture = CultureInfo.GetCultureInfo("en-US"),
        });
        app.Start();
        return _page = new PageHost(app, motion: motion);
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

    [Theory]
    [InlineData("submit")]
    [InlineData("device-login")]
    [InlineData("forgot")]
    public void A_button_that_needs_the_email_says_so(string button)
    {
        var page = Open();

        page.Click(button);

        Assert.Contains(page.App.Text.EnterEmailFirst, page.Text);
        Assert.Empty(_server.Requests);
    }

    [Theory]
    [InlineData(400, "User or known device not found.")]
    [InlineData(400, "AuthRequest doesn't exist")]
    [InlineData(404, "")]
    public void A_computer_the_server_does_not_know_is_told_so_and_not_that_nobody_approved(int status, string message)
    {
        _answerDevice = request => request.Method == "POST" ? new Reply(status, $$"""{"message":"{{message}}"}""") : null;
        var page = Open();

        page.Type("email", SampleVault.Email);
        page.Click("device-login");
        page.WaitFor(() => page.Text.Contains(page.App.Text.DeviceNotKnown, StringComparison.Ordinal));

        Assert.DoesNotContain(page.App.Text.SignInNotApproved, page.Text);
        Assert.False(page.Has("cancel-device"));
    }

    /// <summary>The answers are those of Bitwarden's own server, for an account without and with two-step login.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_request_approved_after_minutes_opens_the_vault(bool twoStep)
    {
        _wantsTwoStep = twoStep;
        _answerDevice = AnswerLikeBitwarden;
        var page = Open();
        page.Type("email", SampleVault.Email);
        page.Click("device-login");
        page.WaitFor(() => page.Has("cancel-device"));

        var polls = _server.Requests.Count;
        for (var minute = 0; minute < 8; minute++)
        {
            _time.Advance(TimeSpan.FromMinutes(1));
            page.WaitFor(() => _server.Requests.Count > polls);
            polls = _server.Requests.Count;
        }

        Assert.True(page.Has("cancel-device"));
        _approved = true;
        page.WaitFor(() =>
        {
            _time.Advance(TimeSpan.FromSeconds(3));
            return page.Has("code") || page.Rows().Length == 2;
        });
        Assert.Equal(twoStep, page.Has("code"));
        if (twoStep)
        {
            page.Type("code", "123456");
            page.Click("submit");
            page.WaitFor(() => page.Rows().Length == 2);
        }

        Assert.IsType<AppPhase.Vault>(page.App.Phase);
        Assert.Equal(SampleVault.Email, Assert.Single(_store.Accounts()).Email);
    }

    Reply AnswerLikeBitwarden(Received request)
    {
        if (request.Method == "POST")
        {
            var body = TestCrypto.Json(request.Body!);
            _askedWith = body["publicKey"]!.GetValue<string>();
            _accessCode = body["accessCode"]!.GetValue<string>();
            return new Reply(200, """{"id":"r1","requestApproved":false,"responseDate":null}""");
        }

        if (!_approved) return new Reply(200, """{"id":"r1","requestApproved":false,"responseDate":null,"key":null}""");
        using var theirs = RSA.Create();
        theirs.ImportSubjectPublicKeyInfo(Convert.FromBase64String(_askedWith!), out _);
        var key = "4." + Convert.ToBase64String(theirs.Encrypt(TestCrypto.Key().Combined(), RSAEncryptionPadding.OaepSHA1));
        return new Reply(200, $$"""{"id":"r1","requestApproved":true,"responseDate":"2026-12-28T09:54:00Z","key":"{{key}}"}""");
    }

    public enum Leaving
    {
        Cancel,
        LockWithVaultOpen,
        LockWithNoneOpen,
    }

    /// <summary>An approval that comes after the page was left opens no vault.</summary>
    [Theory]
    [InlineData(Leaving.Cancel)]
    [InlineData(Leaving.LockWithVaultOpen)]
    [InlineData(Leaving.LockWithNoneOpen)]
    public void Leaving_the_page_ends_the_wait_for_another_device(Leaving leaving)
    {
        _answerDevice = AnswerLikeBitwarden;
        _store.Save(TestAccounts.Saved());
        var page = Open();
        if (leaving == Leaving.LockWithVaultOpen)
        {
            page.Type("unlock-password", SampleVault.Password);
            page.Click("unlock");
            page.WaitFor(() => page.App.Phase is AppPhase.Vault);
        }

        page.App.Show(new AppPhase.Login());
        page.Settle();
        page.Type("email", "second@example.com");
        page.Click("device-login");
        page.WaitFor(() => page.Has("cancel-device"));
        if (leaving == Leaving.Cancel) page.Click("cancel-add");
        else _ = page.App.LockAsync();
        page.WaitFor(() => !page.Has("cancel-device"));

        _approved = true;
        var asked = _server.Requests.Count(request => request.Url.AbsolutePath.EndsWith("/response", StringComparison.Ordinal));
        for (var i = 0; i < 5; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(3));
            page.Settle();
        }

        Assert.Equal(asked, _server.Requests.Count(request => request.Url.AbsolutePath.EndsWith("/response", StringComparison.Ordinal)));
        Assert.Empty(page.App.Sources);
        Assert.Single(_store.Accounts());
        if (leaving == Leaving.LockWithNoneOpen) Assert.IsType<AppPhase.Login>(page.App.Phase);
        else Assert.IsType<AppPhase.Locked>(page.App.Phase);
    }

    [Fact]
    public void A_lock_while_the_server_checks_the_password_opens_no_vault()
    {
        var answered = new TaskCompletionSource();
        _server.Hold = request =>
            request.Url.AbsolutePath.EndsWith("/connect/token", StringComparison.Ordinal) ? answered.Task : Task.CompletedTask;
        var page = Open();
        page.Type("email", SampleVault.Email);
        page.Type("password", SampleVault.Password);
        page.Click("submit");
        page.WaitFor(() => _server.Requests.Any(request => request.Url.AbsolutePath.EndsWith("/connect/token", StringComparison.Ordinal)));

        _ = page.App.LockAsync();
        answered.SetResult();
        page.WaitFor(() => !page.IsDisabled("submit"));

        Assert.Empty(page.App.Sources);
        Assert.Empty(_store.Accounts());
        // The same page still works.
        page.Click("submit");
        page.WaitFor(() => page.Rows().Length == 2);
    }

    [Theory]
    [InlineData("\"error_description\":\"invalid_username_or_password\",")]
    [InlineData("")]
    public void A_wrong_two_step_code_is_named_as_such(string description)
    {
        _wantsTwoStep = true;
        _wrongCode = $$$"""{"error":"invalid_grant",{{{description}}}"ErrorModel":{"Message":"Two-step token is invalid. Try again."}}""";
        var page = Open();
        page.Type("email", SampleVault.Email);
        page.Type("password", SampleVault.Password);
        page.Click("submit");
        page.WaitFor(() => page.Has("code"));

        page.Type("code", "000000");
        page.Click("submit");
        page.WaitFor(() => page.Text.Contains(page.App.Text.WrongCode));

        _wrongCode = null;
        page.Type("code", "123456");
        page.Click("submit");
        page.WaitFor(() => page.Rows().Length == 2);
    }

    [Fact]
    public void A_request_that_was_turned_down_says_it_was_not_approved()
    {
        _answerDevice = request => request.Method == "POST" ? new Reply(200, """{"id":"r1"}""") : new Reply(404, "{}");
        var page = Open();

        page.Type("email", SampleVault.Email);
        page.Click("device-login");
        page.WaitFor(() => page.Has("cancel-device"));
        page.WaitFor(() =>
        {
            _time.Advance(TimeSpan.FromSeconds(5));
            return page.Text.Contains(page.App.Text.SignInNotApproved, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void An_email_that_was_cleared_is_gone()
    {
        var page = Open();
        page.Type("email", "x");

        page.Window.TypeKey(PhysicalKey.Backspace);
        page.Click("device-login");

        Assert.Contains(page.App.Text.EnterEmailFirst, page.Text);
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public void What_is_missing_at_sign_in_is_asked_for()
    {
        _wantsTwoStep = true;
        var page = Open();

        page.Type("email", SampleVault.Email);
        page.Click("submit");
        Assert.Contains(page.App.Text.EnterMasterPassword, page.Text);
        Assert.Empty(_server.Requests);

        page.Type("password", SampleVault.Password);
        page.Click("submit");
        page.WaitFor(() => page.Has("code"));
        Assert.DoesNotContain(page.App.Text.EnterMasterPassword, page.Text);
        var asked = _server.Requests.Count;

        page.Click("submit");
        Assert.Contains(page.App.Text.EnterCode, page.Text);
        Assert.Equal(asked, _server.Requests.Count);
    }

    [Fact]
    public void A_saved_account_unlocks_with_its_master_password()
    {
        _store.Save(TestAccounts.Saved());
        var page = Open();
        Assert.Contains("Veylo is locked", page.Text);

        page.Click("unlock");
        Assert.Contains(page.App.Text.EnterMasterPassword, page.Text);
        page.Type("unlock-password", "x");
        page.Window.TypeKey(PhysicalKey.Backspace);
        page.Click("unlock");
        Assert.Contains(page.App.Text.EnterMasterPassword, page.Text);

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

    [Theory]
    [InlineData(false, "password")]
    [InlineData(true, "unlock-password")]
    public void The_eye_shows_the_master_password_and_hides_it_again(bool locked, string box)
    {
        if (locked) _store.Save(TestAccounts.Saved());
        var page = Open();
        string? Kind() => page.ById(box).GetAttribute("type");
        string? Name() => page.ById(box + "-eye").GetAttribute("aria-label");

        page.Type(box, "made up");
        Assert.Equal("password", Kind());
        Assert.Equal("Reveal Master password", Name(), ignoreCase: true);

        page.Click(box + "-eye");
        Assert.NotEqual("password", Kind());
        Assert.Equal("Hide Master password", Name(), ignoreCase: true);

        // The pointer leaves the focus in the box: typing goes on after what is there.
        page.Window.TypeText(" more");
        page.Settle();
        Assert.Equal("made up more", page.ById(box).GetAttribute("value"));

        page.Click(box + "-eye");
        Assert.Equal("password", Kind());
    }

    [Fact]
    public void A_password_that_was_shown_is_hidden_after_the_next_lock()
    {
        _store.Save(TestAccounts.Saved());
        var page = Open();
        page.Click("unlock-password-eye");
        page.Type("unlock-password", SampleVault.Password);
        page.Click("unlock");
        page.WaitFor(() => page.App.Phase is AppPhase.Vault);

        page.Click("lock");
        page.WaitFor(() => page.App.Phase is AppPhase.Locked);

        Assert.Equal("password", page.ById("unlock-password").GetAttribute("type"));
    }

    [Fact]
    public void The_owl_closes_its_eyes_while_a_hidden_password_is_typed()
    {
        var page = Open();
        // Closed, an eye is a thin line: the point above its middle is white.
        bool EyesOpen()
        {
            var eye = page.All().First(e => e.HasClass("owl-eye")).GetBoundingClientRect();
            return page.Window.Framebuffer!.GetPixel((int)(eye.X + eye.Width / 2), (int)eye.Y + 6).R < 0.5f;
        }

        page.ById("email").Focus();
        page.Settle();
        Assert.True(EyesOpen());

        page.ById("password").Focus();
        page.Settle();
        Assert.False(EyesOpen());

        page.Click("password-eye");
        Assert.True(EyesOpen());
    }

    [Fact]
    public void The_owl_looks_ahead_again_when_the_step_with_the_focus_is_gone()
    {
        _wantsTwoStep = true;
        var page = Open();
        page.Type("email", SampleVault.Email);
        page.Type("password", SampleVault.Password);
        Assert.Equal("door-side away", Side());

        // Sent from the box, so that the focus is still in it when the form is replaced.
        page.Window.TypeKey(PhysicalKey.Enter);
        page.WaitFor(() => page.Has("code"));
        Assert.Equal("door-side", Side());

        page.Click("back");
        page.WaitFor(() => page.Has("password"));
        Assert.Equal("door-side", Side());

        string Side() => page.All().Single(e => e.HasClass("door-side")).GetAttribute("class") ?? "";
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void The_owl_moves_now_and_then_unless_motion_is_reduced(bool windowsAllows, bool appReduces, bool moves)
    {
        var page = Open(motion: windowsAllows);
        if (appReduces)
        {
            page.OpenSettings(SettingsSection.General);
            page.Click("reduce-motion");
            page.Click("settings-done");
        }

        var owl = page.All().Single(e => e.HasClass("owl"));
        bool Moving() => owl.HasClass("blink") || owl.HasClass("tilt") || owl.HasClass("glance");

        page.Wait(TimeSpan.FromSeconds(4));
        Assert.False(Moving());
        page.Wait(TimeSpan.FromSeconds(1.5));
        Assert.Equal(moves, Moving());
        page.Wait(TimeSpan.FromSeconds(2));
        Assert.False(Moving());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_owl_and_the_form_come_in_unless_motion_is_reduced(bool motion)
    {
        var page = Open(motion: motion);
        var eye = page.All().First(e => e.HasClass("owl-eye")).GetBoundingClientRect();
        var submit = page.ById("submit").GetBoundingClientRect();
        HashSet<Color> eyes = [], buttons = [];
        page.Click("settings");
        page.Click("settings-done");
        for (var i = 0; i < 40; i++)
        {
            // The middle of an eye, and the button.
            eyes.Add(page.Window.Framebuffer!.GetPixel((int)(eye.X + eye.Width / 2), (int)(eye.Y + eye.Height / 2)));
            buttons.Add(page.Window.Framebuffer!.GetPixel((int)submit.X + 40, (int)(submit.Y + submit.Height / 2)));
            page.Wait(TimeSpan.FromMilliseconds(16));
        }

        Assert.Equal(motion, eyes.Count > 1);
        Assert.Equal(motion, buttons.Count > 1);
    }

    Reply Answer(Received request)
    {
        var path = request.Url.AbsolutePath;
        if (path.Contains("/auth-requests", StringComparison.Ordinal) && _answerDevice(request) is { } answer) return answer;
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
        var approved = form.GetValueOrDefault("authRequest") == "r1" && Uri.UnescapeDataString(form["password"]) == _accessCode;
        if (!approved && Uri.UnescapeDataString(form["password"]) != hash)
        {
            return new Reply(400, """{"error":"invalid_grant","message":"invalid_username_or_password"}""");
        }

        if (_wantsTwoStep && !form.ContainsKey("twoFactorToken"))
        {
            return new Reply(400, """{"error":"invalid_grant","TwoFactorProviders":["0"]}""");
        }

        if (_wrongCode is not null) return new Reply(400, _wrongCode);

        var protectedKey = TestAccounts.Saved().ProtectedUserKey;
        return new Reply(200,
            $$"""{"access_token":"ACCESS","refresh_token":"REFRESH","expires_in":3600,"Key":"{{protectedKey}}"}""");
    }
}

using System.Globalization;
using System.Text.Json.Nodes;
using Veylo.Crypto;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.ViewModels;

namespace Veylo.Tests;

/// <summary>The timeout, locking and the PIN, with a saved account and its saved vault. The server answers nothing.</summary>
public sealed class ProtectionPageTests : IDisposable
{
    readonly TemporaryFolder _folder = new();
    readonly StuckSecretStore _secrets = new();
    readonly ManualTime _time = new();
    readonly FakeClipboard _clipboard = new();
    readonly FakeHello _hello = new();
    readonly AccountStore _store;
    readonly FakeServer _server;
    Func<Received, Reply> _answer = _ => new Reply(200, "{}");
    HttpMessageHandler? _web;
    int _freed;
    readonly SavedAccount _account = TestAccounts.Saved();
    PageHost? _page;

    public ProtectionPageTests()
    {
        _server = new(request => _answer(request));
        _store = new AccountStore(_folder.Path, _secrets, new FakeProtector());
        _store.Save(_account);
        using var key = TestCrypto.Key();
        var bank = SampleVault.Login(key, "c2", "Bank", "made-up-bank");
        bank["reprompt"] = 1;
        _store.SaveCache(SampleVault.Payload(key, [SampleVault.Login(key, "c1", "Mail", "made-up-mail"), bank]), _account.Id, TestCrypto.Key());
    }

    public void Dispose()
    {
        _page?.Dispose();
        _folder.Dispose();
    }

    AppModel Model() => new(new AppServices
    {
        Sessions = new SessionServices
        {
            Store = _store,
            MakeClient = (environment, headers) => new VaultClient(environment, "device", null, _server),
            Time = _time,
        },
        Time = _time,
        Settings = new SettingsStore(_folder.Path, new FakeProtector()),
        Clipboard = _clipboard,
        Web = _web ?? _server,
        TwoFactor = new TwoFactorDirectory(Path.Combine(_folder.Path, "2fa.json"), _server, _time),
        Pins = new PinStore(_folder.Path, new FakeProtector()),
        Hello = new HelloStore(_folder.Path, new FakeProtector(), _hello),
        FreeMemory = () => _freed++,
        SystemCulture = CultureInfo.GetCultureInfo("en-US"),
    });

    PageHost Open()
    {
        var app = Model();
        app.Start();
        return _page = new PageHost(app);
    }

    PageHost Unlocked()
    {
        var page = Open();
        Unlock(page);
        return page;
    }

    static void Unlock(PageHost page)
    {
        page.Type("unlock-password", SampleVault.Password);
        page.Click("unlock");
        page.WaitFor(() => page.App.Phase is AppPhase.Vault && page.Rows().Length == 2);
    }

    static void Lock(PageHost page)
    {
        page.Click("lock");
        page.WaitFor(() => page.App.Phase is AppPhase.Locked);
    }

    void Pass(PageHost page, TimeSpan time)
    {
        _time.Advance(time);
        page.Settle();
    }

    [Fact]
    public void The_vault_locks_after_fifteen_minutes_without_activity()
    {
        var page = Unlocked();

        Pass(page, TimeSpan.FromMinutes(15));
        Assert.IsType<AppPhase.Vault>(page.App.Phase);
        Pass(page, TimeSpan.FromSeconds(15));

        Assert.IsType<AppPhase.Locked>(page.App.Phase);
        Assert.Empty(page.App.Sources);
    }

    [Fact]
    public void Memory_is_given_back_twice_after_locking()
    {
        var page = Unlocked();
        Pass(page, TimeSpan.FromMinutes(5));
        Assert.Equal(0, _freed);

        Lock(page);
        Pass(page, AppModel.FreeMemoryAfter[0] - TimeSpan.FromMilliseconds(1));
        Assert.Equal(0, _freed);
        Pass(page, TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, _freed);
        Pass(page, AppModel.FreeMemoryAfter[1] - AppModel.FreeMemoryAfter[0]);
        Assert.Equal(2, _freed);

        // A locked app then rests.
        Pass(page, TimeSpan.FromHours(1));
        Assert.Equal(2, _freed);
    }

    [Fact]
    public void Memory_is_given_back_when_the_app_starts_locked()
    {
        Pass(Open(), AppModel.FreeMemoryAfter[0]);

        Assert.Equal(1, _freed);
    }

    [Fact]
    public void Unlocking_again_leaves_the_memory_alone()
    {
        var page = Unlocked();
        Lock(page);
        Pass(page, AppModel.FreeMemoryAfter[0]);
        Unlock(page);

        Pass(page, TimeSpan.FromMinutes(5));

        Assert.IsType<AppPhase.Vault>(page.App.Phase);
        Assert.Equal(1, _freed);
    }

    [Fact]
    public void Memory_is_given_back_after_a_wrong_password()
    {
        var page = Open();
        Pass(page, AppModel.FreeMemoryAfter[1]);
        _freed = 0;
        page.Type("unlock-password", "wrong");
        page.Click("unlock");
        page.WaitFor(() => page.Text.Contains(page.App.Text.WrongMasterPassword));

        Pass(page, AppModel.FreeMemoryAfter[0]);

        Assert.Equal(1, _freed);
    }

    [Fact]
    public void Activity_puts_the_timeout_off()
    {
        var page = Unlocked();

        Pass(page, TimeSpan.FromMinutes(10));
        page.App.NoteActivity();
        Pass(page, TimeSpan.FromMinutes(10));
        Assert.IsType<AppPhase.Vault>(page.App.Phase);

        Pass(page, TimeSpan.FromMinutes(6));
        Assert.IsType<AppPhase.Locked>(page.App.Phase);
    }

    [Fact]
    public void Never_means_never()
    {
        var page = Unlocked();
        page.App.SetAutoLockMinutes(0);

        Pass(page, TimeSpan.FromDays(3));

        Assert.IsType<AppPhase.Vault>(page.App.Phase);
    }

    [Fact]
    public void An_accounts_own_time_wins_over_the_apps()
    {
        var page = Unlocked();
        page.App.SetAccountTimeouts(_account.Id, 1, null);

        Pass(page, TimeSpan.FromSeconds(75));

        Assert.IsType<AppPhase.Locked>(page.App.Phase);
        Assert.Equal(1, _store.Load(_account.Id)!.AutoLockMinutes);
    }

    [Fact]
    public void Logging_out_on_timeout_removes_the_account()
    {
        var page = Unlocked();
        page.App.SetTimeoutAction(TimeoutAction.LogOut);

        Pass(page, TimeSpan.FromMinutes(16));
        page.WaitFor(() => page.App.Phase is AppPhase.Login);

        Assert.Empty(_store.Accounts());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Logging_out_on_timeout_hides_the_vault_even_when_it_cannot_be_erased(bool neverAnswers)
    {
        var page = Unlocked();
        page.App.SetTimeoutAction(TimeoutAction.LogOut);
        page.Select("Mail");
        _secrets.Removing = neverAnswers
            ? new TaskCompletionSource().Task
            : Task.FromException(new IOException("made up"));

        Pass(page, TimeSpan.FromMinutes(16));
        page.WaitFor(() => page.App.Phase is AppPhase.Locked);

        // The account was not erased, so it is still offered, locked.
        Assert.Empty(page.App.Sources);
        Assert.Empty(page.Rows());
        Assert.DoesNotContain("someone@example.com", page.Text);
        Assert.Single(page.App.LockedAccounts);
    }

    [Fact]
    public void The_settings_of_the_timeout_are_kept()
    {
        var page = Open();
        page.App.SetAutoLockMinutes(5);
        page.App.SetLockOnSleep(false);
        page.App.SetClipboardSeconds(120);
        page.App.SetHideFromCapture(true);

        var saved = new SettingsStore(_folder.Path, new FakeProtector()).Load();

        Assert.Equal((5, false, 120, true),
            (saved.AutoLockMinutes, saved.LockOnSleep, saved.ClipboardSeconds, saved.HideFromCapture));
    }

    [Fact]
    public void Suspending_during_password_unlock_keeps_the_account_locked() => UiThread.Run(async () =>
    {
        await using var app = Model();
        app.Start();
        var opening = app.UnlockAsync(_account.Id, SampleVault.Password);
        await app.SystemSuspendedAsync();

        Assert.False(await opening);
        Assert.Empty(app.Sources);
        Assert.True(await app.UnlockAsync(_account.Id, SampleVault.Password));
    });

    [Fact]
    public void Suspending_during_pin_unlock_discards_the_key() => UiThread.Run(async () =>
    {
        await using var app = Model();
        app.Start();
        using var key = TestCrypto.Key();
        Assert.True(app.Services.Pins!.Enable(_account, "2580", key, persistent: false));
        var opening = app.UnlockWithPinAsync(_account.Id, "2580");
        await app.SystemSuspendedAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => opening);
        Assert.Empty(app.Sources);
        Assert.True(app.IsPinEnabled(_account.Id));
    });

    [Fact]
    public void A_pending_confirmation_cannot_survive_lock() => UiThread.Run(async () =>
    {
        await using var app = Model();
        app.Start();
        Assert.True(await app.UnlockAsync(_account.Id, SampleVault.Password));
        var bank = Assert.Single(app.Sources.Single().Items, item => item.Reprompt);
        var confirming = app.ConfirmAsync(bank, SampleVault.Password);
        await app.LockAsync();

        Assert.False(await confirming);
        Assert.True(app.NeedsConfirmation(bank));
    });

    [Fact]
    public void Locking_empties_a_palette_that_shows_an_item() => UiThread.Run(async () =>
    {
        await using var app = Model();
        app.Start();
        Assert.True(await app.UnlockAsync(_account.Id, SampleVault.Password));
        using var palette = new PaletteViewModel(app) { Query = "mail" };
        Assert.True(palette.OpenActions());
        palette.Run(palette.Entries.First(entry => entry is PaletteEntry.Command { Value.Id: "large-type" }));
        Assert.Equal("made-up-mail", palette.LargeType);

        await app.LockAsync();

        Assert.Equal(("", null, null), (palette.Query, palette.ActionsFor, palette.LargeType));
        Assert.DoesNotContain(palette.Entries, entry => entry is not PaletteEntry.Command);
    });

    [Fact]
    public void Changing_the_wall_clock_does_not_extend_access() => UiThread.Run(async () =>
    {
        await using var app = Model();
        app.Start();
        Assert.True(await app.UnlockAsync(_account.Id, SampleVault.Password));
        var bank = Assert.Single(app.Sources.Single().Items, item => item.Reprompt);
        Assert.True(await app.ConfirmAsync(bank, SampleVault.Password));
        Assert.False(app.NeedsConfirmation(bank));
        _time.AdjustWallClock(TimeSpan.FromHours(-1));
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(app.NeedsConfirmation(bank));
        _time.Advance(TimeSpan.FromMinutes(15));
        await app.ApplyTimeoutsAsync();
        Assert.Empty(app.Sources);
    });

    [Theory]
    [InlineData(0, false)]
    [InlineData(30, false)]
    [InlineData(0, true)]
    public void Lock_clears_only_the_apps_copy_even_without_a_timer(int seconds, bool replaced) => UiThread.Run(async () =>
    {
        await using var app = Model();
        app.Start();
        Assert.True(await app.UnlockAsync(_account.Id, SampleVault.Password));
        app.SetClipboardSeconds(seconds);
        Assert.True(await app.CopyAsync("made-up-mail"));
        if (replaced) _clipboard.CopyElsewhere("shopping list");
        await app.LockAsync();

        Assert.Equal(replaced ? "shopping list" : null, _clipboard.Text);
        Assert.False(app.HasPendingClear);
    });

    [Fact]
    public void A_copy_that_finishes_after_lock_is_cleared_immediately() => UiThread.Run(async () =>
    {
        await using var app = Model();
        app.Start();
        app.SetClipboardSeconds(0);
        app.Services.Clipboard = new DelayedClipboard(_clipboard);
        var copying = app.CopyAsync("made-up-mail");
        await app.LockAsync();
        Assert.False(await copying);
        Assert.Null(_clipboard.Text);
    });

    sealed class DelayedClipboard(FakeClipboard clipboard) : Veylo.Services.IClipboardAccess
    {
        public async Task<bool> WriteSecretAsync(string text)
        {
            await Task.Yield();
            return await clipboard.WriteSecretAsync(text);
        }

        public Task<string?> ReadTextAsync() => clipboard.ReadTextAsync();

        public Task<bool> ClearAsync() => clipboard.ClearAsync();
    }

    [Fact]
    public void Lock_retries_a_busy_clipboard() => UiThread.Run(async () =>
    {
        await using var app = Model();
        app.Start();
        app.SetClipboardSeconds(0);
        Assert.True(await app.CopyAsync("made-up-mail"));
        _clipboard.Busy = true;
        await app.SystemSuspendedAsync();
        Assert.True(app.HasPendingClear);
        _clipboard.Busy = false;
        _time.Advance(TimeSpan.FromSeconds(1));
        await Task.Yield();
        Assert.Null(_clipboard.Text);
    });

    [Fact]
    public void Going_to_sleep_locks_the_vault()
    {
        var page = Unlocked();

        _ = page.App.SystemSuspendedAsync();
        page.WaitFor(() => page.App.Phase is AppPhase.Locked);

        Assert.Empty(page.App.Sources);
    }

    [Fact]
    public void Going_to_sleep_can_leave_the_vault_open()
    {
        var page = Unlocked();
        page.App.SetLockOnSleep(false);

        _ = page.App.SystemSuspendedAsync();
        page.Settle();

        Assert.IsType<AppPhase.Vault>(page.App.Phase);
    }

    [Fact]
    public void Nothing_of_the_vault_is_left_on_the_page_after_a_lock()
    {
        var page = Unlocked();
        page.Select("Mail");
        page.Click(Button(page, "Reveal Password"));
        Assert.Contains("made-up-mail", page.Text);
        page.Select("Bank");
        page.Click(Button(page, "Copy Password"));
        Assert.True(page.Has("dialog"));

        _ = page.App.LockAsync();
        page.WaitFor(() => page.App.Phase is AppPhase.Locked);

        Assert.False(page.Has("dialog"));
        Assert.DoesNotContain("Bank", page.Text);
        Assert.DoesNotContain("Mail", page.Text);
        Assert.DoesNotContain("made-up-mail", page.Text);
    }

    [Fact]
    public async Task A_lock_closes_the_Send_form_and_empties_the_generator_history()
    {
        // A Send can be made only while the server answers.
        await _store.SetRefreshTokenAsync("REFRESH", _account.Id, TestCrypto.Key());
        var saved = System.Text.Encoding.UTF8.GetString(_store.LoadCache(_account.Id, TestCrypto.Key())!);
        _answer = request => new Reply(200, request.Url.AbsolutePath switch
        {
            var path when path.EndsWith("/connect/token", StringComparison.Ordinal) =>
                """{"access_token":"ACCESS","refresh_token":"REFRESH","expires_in":3600}""",
            var path when path.EndsWith("/sync", StringComparison.Ordinal) => saved,
            _ => "{}",
        });
        var page = Unlocked();
        page.WaitFor(() => page.App.Sources[0].CanWrite);
        page.App.RememberGenerated("made-up-generated", GeneratorMode.Password);
        page.Click(page.Entry("Sends"));
        page.Click("new-send");
        page.Type("send-name", "Door");
        page.Type("send-text", "made-up-door-code");

        _ = page.App.LockAsync();
        page.WaitFor(() => page.App.Phase is AppPhase.Locked);

        Assert.False(page.Has("send-editor"));
        Assert.DoesNotContain("made-up-door-code", page.Text);
        Assert.Empty(page.App.Generated);
    }

    [Fact]
    public async Task Opening_Watchtower_on_a_saved_account_asks_neither_the_server_nor_anything_but_the_2FA_list()
    {
        await _store.SetRefreshTokenAsync("REFRESH", _account.Id, TestCrypto.Key());
        var saved = System.Text.Encoding.UTF8.GetString(_store.LoadCache(_account.Id, TestCrypto.Key())!);
        _answer = request => new Reply(200, request.Url.AbsolutePath switch
        {
            var path when path.EndsWith("/connect/token", StringComparison.Ordinal) =>
                """{"access_token":"ACCESS","refresh_token":"REFRESH","expires_in":3600}""",
            var path when path.EndsWith("/sync", StringComparison.Ordinal) => saved,
            _ when request.Url.Host == "api.2fa.directory" => """[["Mail",{"domain":"example.com"}]]""",
            _ => "{}",
        });
        var page = Unlocked();
        page.WaitFor(() => page.App.Sources[0] is { CanWrite: true, IsSyncing: false });
        _server.Requests.Clear();

        page.Click(page.All().First(e => e.Role == AwAUI.UI.Role.TreeItem && e.TextContent.Trim().StartsWith("Watchtower", StringComparison.Ordinal)));
        page.WaitFor(() => page.App.TwoFactorSites.Count == 1);

        Assert.Equal(TwoFactorDirectory.Source, Assert.Single(_server.Requests).Url);
    }

    [Fact]
    public void A_lock_forgets_the_breach_results_and_a_check_still_running()
    {
        var held = new HeldHandler();
        _web = held;
        var page = Unlocked();
        _ = page.App.CheckBreachesAsync();
        held.Answer();
        page.WaitFor(() => page.App.Breaches is not null);
        _ = page.App.CheckBreachesAsync();
        Assert.True(page.App.IsCheckingBreaches);

        _ = page.App.LockAsync();
        page.WaitFor(() => page.App.Phase is AppPhase.Locked);

        Assert.Null(page.App.Breaches);
        Assert.False(page.App.IsCheckingBreaches);
        held.Answer();
        page.Settle();
        Assert.Null(page.App.Breaches);
        Assert.False(page.App.BreachCheckFailed);
    }

    /// <summary>Answers only when told to.</summary>
    sealed class HeldHandler : HttpMessageHandler
    {
        readonly List<TaskCompletionSource<HttpResponseMessage>> _waiting = [];
        bool _open;

        /// <summary>Answers what is waiting; the first call also answers what comes before the next one.</summary>
        public void Answer()
        {
            _open = _waiting.Count == 0;
            foreach (var request in _waiting.ToArray()) request.TrySetResult(Found());
            _waiting.Clear();
        }

        static HttpResponseMessage Found() => new() { Content = new StringContent("0000000000000000000000000000000000A:0") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (_open) return Task.FromResult(Found());
            var waiting = new TaskCompletionSource<HttpResponseMessage>();
            _waiting.Add(waiting);
            return waiting.Task;
        }
    }

    static AwAUI.UI.Element Button(PageHost page, string label) =>
        page.All().First(element => element.GetAttribute("aria-label") == label && element.Tag == "button");

    [Fact]
    public async Task No_view_model_holds_an_item_after_a_lock()
    {
        await using var app = Model();
        app.Start();
        Assert.True(await app.UnlockAsync(_account.Id, SampleVault.Password));
        using var vault = new VaultViewModel(app);
        using var detail = new DetailViewModel(app, vault);
        using var actions = new VaultActions(app, vault);
        var mail = vault.Find(_account.Id, "c1")!;
        vault.Selected = mail;
        vault.SearchText = "Mail";
        detail.ToggleReveal(detail.Fields.First(field => field.Secret));
        actions.OpenEditor(new EditorMode.Edit(mail));
        await actions.ToggleFavoriteAsync(mail);
        actions.AskTrash([mail]);

        await app.LockAsync();

        Assert.Empty(vault.View);
        Assert.Empty(vault.Selection);
        Assert.Null(vault.Find(_account.Id, "c1"));
        Assert.Equal("", vault.SearchText);
        Assert.Null(detail.Item);
        Assert.Empty(detail.Fields);
        Assert.Null(actions.Editor);
        Assert.Null(actions.Dialog);
        Assert.Null(actions.Toast);
        Assert.Null(actions.Error);
        Assert.False(actions.CanUndo);
    }

    [Fact]
    public void A_protected_item_of_a_saved_account_takes_its_master_password()
    {
        var page = Unlocked();
        page.Select("Bank");
        page.Click(Button(page, "Copy Password"));
        Assert.Null(_clipboard.Text);

        page.Type("dialog-password", SampleVault.Password);
        page.Click("dialog-ok");
        page.WaitFor(() => _clipboard.Text == "made-up-bank");
    }

    [Fact]
    public void A_lock_forgets_that_the_master_password_was_given()
    {
        var page = Unlocked();
        page.Select("Bank");
        page.Click(Button(page, "Copy Password"));
        page.Type("dialog-password", SampleVault.Password);
        page.Click("dialog-ok");
        page.WaitFor(() => _clipboard.Text is not null);

        _ = page.App.LockAsync();
        page.WaitFor(() => page.App.Phase is AppPhase.Locked);
        Unlock(page);
        page.Select("Bank");
        page.Click(Button(page, "Copy Password"));

        Assert.True(page.Has("dialog-password"));
    }

    sealed class FakeHello : IHelloCredential
    {
        public bool Available = true;
        public bool Cancel;
        public string? Name;
        public TaskCompletionSource? Pending;
        public Task<bool> AvailableAsync() => Task.FromResult(Available);
        public Task CreateAsync(string name)
        {
            Assert.Null(Name);
            Name = name;
            return Task.CompletedTask;
        }

        public async Task<byte[]> SignAsync(string name, byte[] challenge)
        {
            if (name != Name) throw new InvalidOperationException();
            if (Cancel) throw new OperationCanceledException();
            if (Pending is not null) await Pending.Task;
            return challenge.ToArray();
        }

        public Task DeleteAsync(string name)
        {
            Assert.Equal(Name, name);
            Name = null;
            return Task.CompletedTask;
        }
    }

    void EnableHello(PageHost page)
    {
        page.OpenSettings(SettingsSection.Accounts);
        page.Click("hello-" + _account.Id);
        page.Type("hello-password", SampleVault.Password);
        page.Click("hello-enable");
        page.WaitFor(() => page.App.IsHelloEnabled(_account.Id) && !page.App.HelloBusy);
        page.Click("settings-done");
    }

    [Fact]
    public void Hello_opens_the_saved_vault_after_restart_and_can_be_disabled()
    {
        var first = Unlocked();
        EnableHello(first);
        first.Dispose();
        var page = Open();
        Assert.True(page.Has("unlock-password"));
        page.Click("unlock-hello");
        page.WaitFor(() => page.Rows().Length == 2);
        Assert.Equal(["Bank", "Mail"], page.RowNames());
        page.OpenSettings(SettingsSection.Accounts);
        page.Click("hello-" + _account.Id);
        Assert.False(page.App.IsHelloEnabled(_account.Id));
        Assert.Null(_hello.Name);
        page.Click("settings-done");
        Lock(page);
        Assert.False(page.Has("unlock-hello"));
        Unlock(page);
    }

    [Fact]
    public void Wrong_master_password_and_unavailable_Hello_do_not_enroll()
    {
        var page = Unlocked();
        page.OpenSettings(SettingsSection.Accounts);
        page.Click("hello-" + _account.Id);
        page.Type("hello-password", "incorrect");
        page.Click("hello-enable");
        page.WaitFor(() => page.Has("hello-error"));
        Assert.Contains(page.App.Text.WrongMasterPassword, page.Text);
        Assert.Null(_hello.Name);
        Assert.False(page.App.IsHelloEnabled(_account.Id));
        _hello.Available = false;
        page.Type("hello-password", SampleVault.Password);
        page.Click("hello-enable");
        page.WaitFor(() => !page.App.HelloBusy);
        Assert.Contains(page.App.Text.HelloNotSetUp, page.Text);
        Assert.False(page.Has("hello-password"));
        Assert.Null(_hello.Name);
        Assert.False(page.App.IsHelloEnabled(_account.Id));
    }

    [Fact]
    public void Without_Windows_Hello_the_password_is_not_asked_for()
    {
        var page = Unlocked();
        _hello.Available = false;
        page.OpenSettings(SettingsSection.Accounts);
        page.Click("hello-" + _account.Id);
        Assert.Contains(page.App.Text.HelloNotSetUp, page.Text);
        Assert.False(page.Has("hello-password"));
        // Set up in Windows meanwhile: the same box works on the next click.
        _hello.Available = true;
        page.Click("hello-" + _account.Id);
        Assert.DoesNotContain(page.App.Text.HelloNotSetUp, page.Text);
        page.Type("hello-password", SampleVault.Password);
        page.Click("hello-enable");
        page.WaitFor(() => page.App.IsHelloEnabled(_account.Id) && !page.App.HelloBusy);
    }

    [Fact]
    public void Cancelling_Hello_or_losing_the_credential_leaves_the_password_available()
    {
        var page = Unlocked();
        EnableHello(page);
        Lock(page);
        _hello.Cancel = true;
        page.Click("unlock-hello");
        Assert.Empty(page.App.Sources);
        Assert.True(page.Has("unlock-password"));
        _hello.Cancel = false;
        _hello.Name = null;
        page.Click("unlock-hello");
        Assert.Empty(page.App.Sources);
        Assert.Contains(page.App.Text.HelloFailed, page.Text);
        Unlock(page);
    }

    [Fact]
    public void A_wrong_password_is_no_longer_told_while_Windows_asks()
    {
        var page = Unlocked();
        page.OpenSettings(SettingsSection.Accounts);
        page.Click("hello-" + _account.Id);
        page.Type("hello-password", "incorrect");
        page.Click("hello-enable");
        page.WaitFor(() => page.Has("hello-error") && !page.App.HelloBusy);

        _hello.Pending = new TaskCompletionSource();
        page.Type("hello-password", SampleVault.Password);
        page.Click("hello-enable");
        page.WaitFor(() => _hello.Name is not null);
        Assert.False(page.Has("hello-error"));

        _hello.Pending.SetResult();
        page.WaitFor(() => page.App.IsHelloEnabled(_account.Id) && !page.App.HelloBusy);
    }

    [Fact]
    public void A_lock_during_Hello_setup_discards_the_new_credential()
    {
        var page = Unlocked();
        _hello.Pending = new TaskCompletionSource();
        page.OpenSettings(SettingsSection.Accounts);
        page.Click("hello-" + _account.Id);
        page.Type("hello-password", SampleVault.Password);
        page.Click("hello-enable");
        page.WaitFor(() => _hello.Name is not null);
        _ = page.App.LockAsync();
        _hello.Pending.SetResult();
        page.WaitFor(() => !page.App.HelloBusy);
        Assert.Null(_hello.Name);
        Assert.False(page.App.IsHelloEnabled(_account.Id));
        Assert.IsType<AppPhase.Locked>(page.App.Phase);
    }

    [Fact]
    public void Damaged_Hello_data_allows_password_fallback_and_removal()
    {
        var page = Unlocked();
        EnableHello(page);
        Lock(page);
        File.WriteAllBytes(Path.Combine(_folder.Path, "Accounts", _account.Id, "hello.bin"), [1, 2]);
        page.Click("unlock-hello");
        Assert.Empty(page.App.Sources);
        Assert.Contains(page.App.Text.HelloFailed, page.Text);
        Unlock(page);
        page.OpenSettings(SettingsSection.Accounts);
        page.Click("hello-" + _account.Id);
        Assert.False(page.App.IsHelloEnabled(_account.Id));
    }

    [Fact]
    public void A_late_Hello_result_cannot_undo_a_lock()
    {
        var page = Unlocked();
        EnableHello(page);
        Lock(page);
        _hello.Pending = new TaskCompletionSource();
        page.Click("unlock-hello");
        Assert.True(page.App.HelloBusy);
        _ = page.App.LockAsync();
        _hello.Pending.SetResult();
        page.WaitFor(() => !page.App.HelloBusy);
        Assert.Empty(page.App.Sources);
        Assert.IsType<AppPhase.Locked>(page.App.Phase);
    }

    [Fact]
    public void Logging_out_removes_the_Hello_enrollment()
    {
        var page = Unlocked();
        EnableHello(page);
        _ = page.App.LogOutAsync(_account.Id);
        page.WaitFor(() => page.App.Phase is AppPhase.Login);
        Assert.Null(_hello.Name);
        Assert.False(page.App.IsHelloEnabled(_account.Id));
    }

    void SetPin(PageHost page, string pin, bool keepAfterRestart = false)
    {
        page.OpenSettings(SettingsSection.Accounts);
        page.Click("pin-" + _account.Id);
        page.Type("new-pin", pin);
        page.Type("pin-again", pin);
        if (keepAfterRestart) page.Click("pin-after-restart");
        page.Click("set-pin");
        page.WaitFor(() => !page.Has("new-pin"));
        page.Click("settings-done");
    }

    void EnterPin(PageHost page, string pin, Func<bool> then)
    {
        page.Type("unlock-pin", pin);
        page.Click("unlock");
        page.WaitFor(then);
    }

    [Fact]
    public void A_pin_set_in_settings_opens_the_vault()
    {
        var page = Unlocked();
        SetPin(page, "2580");
        Lock(page);
        Assert.False(page.Has("unlock-password"));

        EnterPin(page, "2580", () => page.App.Phase is AppPhase.Vault && page.Rows().Length == 2);

        Assert.False(File.Exists(Path.Combine(_folder.Path, "Accounts", _account.Id, "pin.json")));
    }

    [Fact]
    public void A_persistent_pin_is_there_after_a_restart()
    {
        var first = Unlocked();
        SetPin(first, "2580", keepAfterRestart: true);
        first.Dispose();

        var page = Open();

        Assert.True(page.Has("unlock-pin"));
        EnterPin(page, "2580", () => page.App.Phase is AppPhase.Vault);
    }

    [Fact]
    public void Wrong_pins_are_counted_and_the_fifth_turns_the_pin_off()
    {
        var page = Unlocked();
        SetPin(page, "2580");
        Lock(page);

        for (var left = 4; left >= 1; left--)
        {
            var message = left == 1 ? "Wrong PIN. 1 try left." : $"Wrong PIN. {left} tries left.";
            EnterPin(page, "0000", () => page.Text.Contains(message, StringComparison.Ordinal));
        }

        EnterPin(page, "0000", () => page.Has("unlock-password"));

        Assert.Contains("Too many wrong PINs", page.Text);
        Assert.False(page.Has("unlock-pin"));
        Assert.False(page.Has("unlock-method"));
    }

    [Fact]
    public void The_master_password_can_be_used_instead_of_the_pin()
    {
        var page = Unlocked();
        SetPin(page, "2580");
        Lock(page);

        page.Click("unlock-method");

        Unlock(page);
    }

    [Fact]
    public void Logging_out_forgets_the_pin()
    {
        var page = Unlocked();
        SetPin(page, "2580");

        _ = page.App.LogOutAsync(_account.Id);
        page.WaitFor(() => page.App.Phase is AppPhase.Login);

        Assert.False(page.App.IsPinEnabled(_account.Id));
    }

    // Two saved accounts on the unlock screen

    SavedAccount AddSecond()
    {
        var second = TestAccounts.Saved("second@example.com") with { AddedAt = _account.AddedAt.AddDays(1) };
        _store.Save(second);
        return second;
    }

    // The first account is open, and the screen asks for the second. Nobody picked it: it is the only one locked.
    PageHost AskingForTheSecond()
    {
        var page = Unlocked();
        page.App.SetAccountTimeouts(_account.Id, 1, null);
        page.Click("unlock-other");
        return page;
    }

    void TheFirstTimesOut(PageHost page)
    {
        Assert.True(page.App.IsUnlocked(_account.Id));
        Pass(page, TimeSpan.FromSeconds(75));
        Assert.Empty(page.App.Sources);
    }

    static void GivePin(PageHost page, SavedAccount account, string pin)
    {
        using var key = TestCrypto.Key();
        Assert.True(page.App.Services.Pins!.Enable(account, pin, key, persistent: false));
    }

    static string? Chosen(PageHost page) => page.ById("unlock-account").TextContent;

    static string? Typed(PageHost page, string box) => page.ById(box).GetAttribute("value");

    static string[] Offered(PageHost page)
    {
        page.Click("unlock-account");
        string[] names = [.. page.All().Where(e => e.Role == AwAUI.UI.Role.Option).Select(e => e.TextContent.Trim().Split(' ')[0])];
        page.Window.TypeKey(AwAUI.Platform.PhysicalKey.Escape);
        page.Settle();
        return names;
    }

    [Fact]
    public void The_unlock_screen_follows_an_account_that_locks_meanwhile()
    {
        var second = AddSecond();
        var page = AskingForTheSecond();
        Assert.Equal([second.Email], Offered(page));
        Assert.True(page.Has("cancel-unlock"));

        TheFirstTimesOut(page);

        Assert.False(page.Has("cancel-unlock"));
        Assert.Contains(second.Email, Chosen(page));
        Assert.Equal([_account.Email, second.Email], Offered(page));
    }

    [Fact]
    public void A_half_typed_password_stays_with_its_account_when_another_one_locks()
    {
        var second = AddSecond();
        var page = AskingForTheSecond();
        page.Type("unlock-password", SampleVault.Password[..7]);

        TheFirstTimesOut(page);
        Assert.Equal(SampleVault.Password[..7], Typed(page, "unlock-password"));

        // Typing goes on where it was.
        page.Window.TypeText(SampleVault.Password[7..]);
        page.Settle();
        page.Click("unlock");
        page.WaitFor(() => page.App.Phase is AppPhase.Vault);

        Assert.Equal(second.Id, Assert.Single(page.App.Sources).Account.Id);
    }

    [Fact]
    public void A_typed_pin_is_not_tried_on_another_account_that_locks_meanwhile()
    {
        var second = AddSecond();
        var page = Unlocked();
        GivePin(page, _account, "2580");
        GivePin(page, second, "1379");
        page.App.SetAccountTimeouts(_account.Id, 1, null);
        page.Click("unlock-other");
        page.Type("unlock-pin", "1379");

        TheFirstTimesOut(page);
        page.Click("unlock");
        page.WaitFor(() => page.App.Phase is AppPhase.Vault || page.Text.Contains("Wrong PIN", StringComparison.Ordinal));

        Assert.DoesNotContain("Wrong PIN", page.Text);
        Assert.Equal(second.Id, Assert.Single(page.App.Sources).Account.Id);

        // The first wrong try of the other one is its first.
        page.Click("unlock-other");
        EnterPin(page, "0000", () => page.Text.Contains("Wrong PIN. 4 tries left.", StringComparison.Ordinal));
    }

    [Fact]
    public void After_a_log_out_in_Settings_the_next_account_starts_with_nothing_typed_told_or_asked()
    {
        var second = AddSecond();
        var page = Open();
        page.Type("unlock-password", "wrong");
        page.Click("unlock");
        page.WaitFor(() => page.Text.Contains(page.App.Text.WrongMasterPassword, StringComparison.Ordinal));
        page.Click("log-out");
        Assert.True(page.Has("confirm-log-out"));

        page.OpenSettings(SettingsSection.Accounts);
        page.Click(Button(page, page.App.Text.LogOutQuestion(_account.Email)));
        page.Click("confirm-log-out");
        page.WaitFor(() => page.App.Accounts.Count == 1);
        page.Click("settings-done");

        Assert.Contains(second.Email, Chosen(page));
        Assert.Equal("", Typed(page, "unlock-password") ?? "");
        Assert.DoesNotContain(page.App.Text.WrongMasterPassword, page.Text);
        Assert.False(page.Has("confirm-log-out"));
    }

    [Fact]
    public void After_a_log_out_on_the_screen_the_pin_box_of_the_next_account_is_empty()
    {
        var second = AddSecond();
        var page = Unlocked();
        GivePin(page, _account, "2580");
        GivePin(page, second, "1379");
        Lock(page);
        page.Type("unlock-pin", "25");

        page.Click("log-out");
        page.Click("confirm-log-out");
        page.WaitFor(() => page.App.Accounts.Count == 1);

        Assert.Contains(second.Email, Chosen(page));
        Assert.Equal("", Typed(page, "unlock-pin") ?? "");
        Assert.False(page.Has("confirm-log-out"));
    }

    [Fact]
    public void An_account_that_was_only_shown_is_not_the_one_the_next_lock_offers()
    {
        var second = AddSecond();
        var page = AskingForTheSecond();
        Assert.Contains(second.Email, Chosen(page));
        page.Click("cancel-unlock");

        Lock(page);

        Assert.Contains(_account.Email, Chosen(page));
    }

    [Fact]
    public void An_account_picked_by_hand_is_the_one_the_next_lock_offers()
    {
        var second = AddSecond();
        var page = Open();
        Assert.Contains(_account.Email, Chosen(page));
        page.Pick("unlock-account", $"{second.Email} · {second.Environment.ApiUrl.Host}");
        page.Type("unlock-password", SampleVault.Password);
        page.Click("unlock");
        page.WaitFor(() => page.App.IsUnlocked(second.Id));

        Lock(page);

        Assert.Contains(second.Email, Chosen(page));
    }

    [Theory]
    [InlineData("cancel-unlock", null)]
    [InlineData("add-account", "cancel-add")]
    public void Nothing_left_on_the_unlock_screen_meets_the_account_the_next_lock_offers(string leave, string? back)
    {
        AddSecond();
        var page = AskingForTheSecond();
        page.Type("unlock-password", "half");
        page.Click("unlock");
        page.WaitFor(() => page.Text.Contains(page.App.Text.WrongMasterPassword, StringComparison.Ordinal));
        page.Click("log-out");

        page.Click(leave);
        if (back is not null) page.Click(back);
        Lock(page);

        Assert.Contains(_account.Email, Chosen(page));
        Assert.Equal("", Typed(page, "unlock-password") ?? "");
        Assert.DoesNotContain(page.App.Text.WrongMasterPassword, page.Text);
        Assert.False(page.Has("confirm-log-out"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_log_out_that_fails_is_told_only_while_its_screen_is_open(bool left)
    {
        var second = AddSecond();
        var page = AskingForTheSecond();
        var removing = new TaskCompletionSource();
        _secrets.Removing = removing.Task;
        page.Click("log-out");
        page.Click("confirm-log-out");
        if (left) page.Click("cancel-unlock");

        removing.SetException(new IOException("made up"));
        page.Settle();
        if (left) Lock(page);

        Assert.Contains(left ? _account.Email : second.Email, Chosen(page));
        Assert.Equal(!left, page.Text.Contains(page.App.Text.SomethingWentWrong, StringComparison.Ordinal));
    }

    [Fact]
    public void Leaving_the_unlock_screen_empties_it_at_once_and_keeps_the_choice_of_the_password() => UiThread.Run(async () =>
    {
        await using var app = Model();
        app.Start();
        using var key = TestCrypto.Key();
        Assert.True(app.Services.Pins!.Enable(_account, "2580", key, persistent: false));
        using var unlock = new UnlockViewModel(app);
        unlock.SwitchMethod();
        await unlock.UnlockAsync();
        Assert.Equal(app.Text.EnterMasterPassword, unlock.Error);
        unlock.Pin = "25";
        unlock.Password = "half";
        unlock.AskToLogOut(true);

        app.Show(new AppPhase.Login());

        Assert.Equal(("", "", "", false), (unlock.Password, unlock.Pin, unlock.Error, unlock.IsConfirmingLogOut));
        app.CancelAddAccount();
        Assert.IsType<AppPhase.Locked>(app.Phase);
        Assert.False(unlock.UsesPin);
    });

    [Fact]
    public void Settings_over_the_unlock_screen_keeps_what_was_typed()
    {
        var page = Open();
        page.Type("unlock-password", "half");

        page.OpenSettings(SettingsSection.Accounts);
        page.App.SetReduceMotion(true);
        page.Settle();
        page.Click("settings-done");

        Assert.Equal("half", Typed(page, "unlock-password"));
    }
}

/// <summary>A secret store whose removals can be made to fail or to never end.</summary>
sealed class StuckSecretStore : ISecretStore
{
    readonly MemorySecretStore _inner = new();

    public Task Removing { get; set; } = Task.CompletedTask;

    public Task<string?> GetAsync(string key, CancellationToken cancel = default) => _inner.GetAsync(key, cancel);

    public Task SetAsync(string key, string value, CancellationToken cancel = default) => _inner.SetAsync(key, value, cancel);

    public async Task RemoveAsync(string key, CancellationToken cancel = default)
    {
        await Removing;
        await _inner.RemoveAsync(key, cancel);
    }
}

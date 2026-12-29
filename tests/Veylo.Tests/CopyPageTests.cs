using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.Services;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

/// <summary>Copying out of the vault, and asking for the master password again, through the real page.</summary>
public sealed class CopyPageTests : IDisposable
{
    const string Master = "made-up master password";

    readonly FakeVaultSource _source = new();
    readonly ManualTime _time = new();
    readonly FakeClipboard _clipboard = new();
    PageHost? _page;

    public void Dispose() => _page?.Dispose();

    PageHost Open(IClipboardAccess? clipboard = null)
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [_source],
            Time = _time,
            Clipboard = clipboard ?? _clipboard,
            CheckMasterPassword = (_, password) => password == Master,
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
        });
        app.Start();
        return _page = new PageHost(app);
    }

    VaultItem Login(string name = "Mail", bool reprompt = false) => _source.Add(new VaultItem
    {
        Id = name.ToLowerInvariant(),
        AccountId = _source.Account.Id,
        Kind = ItemKind.Login,
        Name = name,
        Username = "someone@example.com",
        Password = "made-up-" + name,
        Reprompt = reprompt,
    });

    static Element Button(PageHost page, string label) =>
        page.All().First(element => element.GetAttribute("aria-label") == label && element.Tag == "button");

    void Pass(PageHost page, TimeSpan time)
    {
        _time.Advance(time);
        page.Settle();
    }

    [Fact]
    public void A_copy_is_cleared_after_thirty_seconds()
    {
        Login();
        var page = Open();
        page.Select("Mail");

        page.Click(Button(page, "Copy Password"));

        Assert.Equal("made-up-Mail", _clipboard.Text);
        Assert.True(_clipboard.Concealed);
        Assert.Contains("Copied: Password · clears in 30 s", page.Text);
        Pass(page, TimeSpan.FromSeconds(29));
        Assert.Equal("made-up-Mail", _clipboard.Text);
        Pass(page, TimeSpan.FromSeconds(1));
        Assert.Null(_clipboard.Text);
        Assert.False(page.Has("clear-clipboard"));
    }

    [Fact]
    public void What_was_copied_since_is_left_alone()
    {
        Login();
        var page = Open();
        page.Select("Mail");
        page.Click(Button(page, "Copy Password"));

        _clipboard.CopyElsewhere("a shopping list");
        Pass(page, TimeSpan.FromSeconds(30));

        Assert.Equal("a shopping list", _clipboard.Text);
    }

    [Fact]
    public void The_same_text_written_back_by_another_program_is_still_cleared()
    {
        Login();
        var page = Open();
        page.Select("Mail");
        page.Click(Button(page, "Copy Password"));

        _clipboard.CopyElsewhere("made-up-Mail");
        Pass(page, TimeSpan.FromSeconds(30));

        Assert.Null(_clipboard.Text);
    }

    [Fact]
    public void A_clipboard_that_is_busy_is_cleared_as_soon_as_it_is_free()
    {
        Login();
        var page = Open();
        page.Select("Mail");
        page.Click(Button(page, "Copy Password"));

        _clipboard.Busy = true;
        Pass(page, TimeSpan.FromSeconds(30));
        Pass(page, TimeSpan.FromSeconds(1));
        Assert.Equal("made-up-Mail", _clipboard.Text);
        Assert.True(page.Has("clear-clipboard"));

        _clipboard.Busy = false;
        Pass(page, TimeSpan.FromSeconds(1));
        Assert.Null(_clipboard.Text);
        Assert.False(page.Has("clear-clipboard"));
    }

    [Fact]
    public void A_text_copied_elsewhere_while_the_clipboard_was_busy_is_left_alone()
    {
        Login();
        var page = Open();
        page.Select("Mail");
        page.Click(Button(page, "Copy Password"));

        _clipboard.Busy = true;
        Pass(page, TimeSpan.FromSeconds(30));
        _clipboard.CopyElsewhere("a shopping list");
        _clipboard.Busy = false;
        Pass(page, TimeSpan.FromSeconds(1));

        Assert.Equal("a shopping list", _clipboard.Text);
        Assert.False(page.Has("clear-clipboard"));
    }

    [Fact]
    public void A_copy_that_could_not_be_cleared_in_time_is_cleared_when_the_app_closes()
    {
        Login();
        var page = Open();
        page.Select("Mail");
        page.Click(Button(page, "Copy Password"));

        _clipboard.Busy = true;
        for (var second = 0; second < 90; second++) Pass(page, TimeSpan.FromSeconds(1));
        Assert.False(page.Has("clear-clipboard"));
        _clipboard.Busy = false;
        page.Dispose();
        _page = null;

        Assert.Null(_clipboard.Text);
    }

    [Fact]
    public void A_copy_can_be_cleared_at_once()
    {
        Login();
        var page = Open();
        page.Select("Mail");
        page.Click(Button(page, "Copy User name"));

        page.Click("clear-clipboard");

        Assert.Null(_clipboard.Text);
        Assert.False(page.Has("clear-clipboard"));
    }

    [Fact]
    public void Never_keeps_the_copy()
    {
        Login();
        var page = Open();
        page.App.SetClipboardSeconds(0);
        page.Select("Mail");

        page.Click(Button(page, "Copy Password"));
        Pass(page, TimeSpan.FromHours(1));

        Assert.Equal("made-up-Mail", _clipboard.Text);
        Assert.False(page.Has("clear-clipboard"));
    }

    [Fact]
    public void Closing_the_app_clears_a_copy_still_waiting()
    {
        Login();
        var page = Open();
        page.Select("Mail");
        page.Click(Button(page, "Copy Password"));

        page.Dispose();
        _page = null;

        Assert.Null(_clipboard.Text);
    }

    [Fact]
    public async Task The_platform_clipboard_keeps_a_copy_out_of_clipboard_history()
    {
        Login();
        var page = Open();
        var platform = new PlatformClipboardAccess(page.Window.Clipboard);

        Assert.True(await platform.WriteSecretAsync("made up"));

        Assert.Equal("made up", page.Platform.HeadlessClipboard.Text);
        Assert.Contains(PlatformClipboardAccess.ExcludeFromHistory, page.Platform.HeadlessClipboard.CustomData.Keys);
    }

    [Fact]
    public void Copying_with_the_keyboard_goes_the_same_way()
    {
        Login();
        var page = Open();
        page.Type("vault-search", "Mai");

        page.Window.TypeKey(PhysicalKey.KeyA, KeyModifiers.Control);
        page.Window.TypeKey(PhysicalKey.KeyC, KeyModifiers.Control);
        page.Settle();

        Assert.Equal("Mai", _clipboard.Text);
        Assert.True(_clipboard.Concealed);
        Pass(page, TimeSpan.FromSeconds(30));
        Assert.Null(_clipboard.Text);
    }

    [Fact]
    public void A_protected_item_asks_for_the_master_password_before_a_copy()
    {
        Login("Bank", reprompt: true);
        var page = Open();
        page.Select("Bank");

        page.Click(Button(page, "Copy Password"));

        Assert.Contains("“Bank” asks for your master password.", page.Text);
        Assert.Null(_clipboard.Text);

        page.Type("dialog-password", "a wrong one");
        page.Click("dialog-ok");
        page.WaitFor(() => page.Text.Contains("Wrong master password.", StringComparison.Ordinal));
        Assert.Null(_clipboard.Text);

        page.Type("dialog-password", Master);
        page.Click("dialog-ok");
        page.WaitFor(() => _clipboard.Text == "made-up-Bank");
        Assert.False(page.Has("dialog"));
    }

    [Fact]
    public void The_master_password_covers_an_item_for_a_minute()
    {
        Login("Bank", reprompt: true);
        var page = Open();
        page.Select("Bank");
        page.Click(Button(page, "Copy Password"));
        page.Type("dialog-password", Master);
        page.Click("dialog-ok");
        page.WaitFor(() => _clipboard.Text is not null);

        Pass(page, TimeSpan.FromSeconds(59));
        page.Click(Button(page, "Copy User name"));
        Assert.Equal("someone@example.com", _clipboard.Text);

        Pass(page, TimeSpan.FromSeconds(2));
        page.Click(Button(page, "Copy Password"));
        Assert.True(page.Has("dialog-password"));
    }

    [Theory]
    [InlineData("Reveal Password")]
    [InlineData("edit")]
    [InlineData("clone")]
    public void A_protected_item_asks_before_it_shows_its_secrets(string command)
    {
        Login("Bank", reprompt: true);
        var page = Open();
        page.Select("Bank");

        if (command is "edit") page.Click(command);
        else if (command is "clone") page.Choose("more-actions", "Clone");
        else page.Click(Button(page, command));

        Assert.True(page.Has("dialog-password"));
        Assert.False(page.Has("editor"));
        Assert.DoesNotContain("made-up-Bank", page.Text);
        page.Click("dialog-cancel");
        Assert.False(page.Has("dialog"));
        Assert.DoesNotContain("made-up-Bank", page.Text);
    }

    [Fact]
    public void A_protected_items_attachment_asks_before_it_is_saved()
    {
        _source.Add(new VaultItem
        {
            Id = "bank",
            AccountId = _source.Account.Id,
            Kind = ItemKind.Login,
            Name = "Bank",
            Reprompt = true,
            Attachments = [new VaultAttachment("a1", "codes.txt", 4, "4 bytes", null, null)],
        });
        var page = Open();
        page.Select("Bank");

        page.Click(Button(page, "Save… codes.txt"));

        Assert.True(page.Has("dialog-password"));
    }

    [Fact]
    public void A_saved_attachment_is_marked_as_downloaded()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var folder = new TemporaryFolder();
        var target = new HeadlessStorageProvider(folder.Path).CreateTempFile("tool.exe", "earlier");
        var page = SaveAttachment(target);

        // The mark exists before it is written; the toast comes after it is closed.
        page.WaitFor(() => page.Has("toast"));

        Assert.Equal("made up", File.ReadAllText(target.Path));
        Assert.Contains("ZoneId=3", File.ReadAllText(target.Path + ":Zone.Identifier"));
        Assert.False(page.Has("action-error"));
    }

    [Fact]
    public void An_attachment_is_saved_where_no_mark_can_be_set()
    {
        var target = new HeadlessStorageFile("tool.exe", "earlier");
        var page = SaveAttachment(target);

        page.WaitFor(() => page.Has("toast"));

        Assert.Equal("made up", System.Text.Encoding.UTF8.GetString(target.ReadAllBytes()));
        Assert.False(page.Has("action-error"));
    }

    PageHost SaveAttachment(HeadlessStorageFile target)
    {
        _source.Add(new VaultItem
        {
            Id = "bank",
            AccountId = _source.Account.Id,
            Kind = ItemKind.Login,
            Name = "Bank",
            Attachments = [new VaultAttachment("a1", "tool.exe", 7, "7 bytes", null, null)],
        });
        _source.Files["a1"] = "made up"u8.ToArray();
        var page = Open();
        page.Select("Bank");
        page.Platform.HeadlessStorageProvider.EnqueueSaveFile(target);
        page.Click(Button(page, "Save… tool.exe"));
        return page;
    }

    VaultItem WithHistory(bool reprompt = false) => _source.Add(new VaultItem
    {
        Id = "shop",
        AccountId = _source.Account.Id,
        Kind = ItemKind.Login,
        Name = "Shop",
        Password = "made-up-now",
        Reprompt = reprompt,
        PasswordRevised = new DateTimeOffset(2026, 10, 6, 12, 0, 0, TimeSpan.Zero),
        PasswordHistory =
        [
            new PastPassword("made-up-older", new DateTimeOffset(2025, 1, 2, 12, 0, 0, TimeSpan.Zero)),
            new PastPassword("made-up-newer", new DateTimeOffset(2026, 10, 6, 12, 0, 0, TimeSpan.Zero)),
        ],
    });

    [Fact]
    public void Earlier_passwords_are_listed_newest_first_and_hidden_until_revealed()
    {
        WithHistory();
        Login();
        var page = Open();
        page.Select("Shop");
        Assert.Contains("Password updated", page.Text);
        Assert.False(page.Has("past-passwords"));

        page.Click("password-history");
        Assert.True(page.Has("past-passwords"));
        Assert.DoesNotContain("made-up-", page.Text);

        page.Click(Button(page, "Reveal earlier password 1"));
        Assert.Contains("made-up-newer", page.Text);
        Assert.DoesNotContain("made-up-older", page.Text);

        page.Click(Button(page, "Copy earlier password 2"));
        Assert.Equal("made-up-older", _clipboard.Text);
        Assert.True(_clipboard.Concealed);

        page.Click("reveal-all-past");
        Assert.Contains("made-up-older", page.Text);
        page.Click("reveal-all-past");
        Assert.DoesNotContain("made-up-", page.Text);

        page.Select("Mail");
        Assert.False(page.Has("password-history"));
        page.Select("Shop");
        Assert.False(page.Has("past-passwords"));
    }

    [Fact]
    public void Earlier_passwords_of_a_protected_item_ask_for_the_master_password()
    {
        WithHistory(reprompt: true);
        var page = Open();
        page.Select("Shop");

        page.Click("password-history");

        Assert.True(page.Has("dialog-password"));
        Assert.False(page.Has("past-passwords"));
        page.Type("dialog-password", Master);
        page.Click("dialog-ok");
        page.WaitFor(() => page.Has("past-passwords"));
    }

    [Fact]
    public void An_ordinary_item_asks_nothing()
    {
        Login();
        var page = Open();
        page.Select("Mail");

        page.Click(Button(page, "Reveal Password"));

        Assert.Contains("made-up-Mail", page.Text);
    }
}

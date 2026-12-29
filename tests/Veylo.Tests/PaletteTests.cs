using AwAUI;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.UI;
using Veylo.State;
using Veylo.Tray;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.ViewModels;
using Veylo.Views;

namespace Veylo.Tests;

/// <summary>The palette and the tray panel.</summary>
public sealed class PaletteTests : IDisposable
{
    readonly FakeVaultSource _source = new();
    readonly TemporaryFolder _folder = new();
    readonly FakeClipboard _clipboard = new();
    readonly List<Action<Shell>> _requests = [];
    AppModel? _app;
    PageHost? _page;
    int _shown;

    public PaletteTests()
    {
        Add("GitHub", "alex", "made-up password one", favorite: true, code: true);
        Add("Gitea", "sam", "made-up password two");
        Add("Bank", "alex", "made-up password three", reprompt: true);
    }

    public void Dispose()
    {
        _page?.Dispose();
        _folder.Dispose();
    }

    void Add(string name, string user, string password, bool favorite = false, bool code = false, bool reprompt = false) =>
        _source.Add(new VaultItem
        {
            Id = "id-" + name,
            AccountId = _source.Account.Id,
            Name = name,
            Username = user,
            Password = password,
            Uri = $"https://{name.ToLowerInvariant()}.example.test",
            Uris = [$"https://{name.ToLowerInvariant()}.example.test"],
            Favorite = favorite,
            Totp = code ? Veylo.Crypto.Totp.Parse("JBSWY3DPEHPK3PXP") : null,
            Reprompt = reprompt,
        });

    AppModel Model(string language = "en-US")
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [_source],
            Time = new ManualTime(),
            Settings = new SettingsStore(_folder.Path, new FakeProtector()),
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo(language),
            Clipboard = _clipboard,
        });
        app.Start();
        app.Requested += _requests.Add;
        app.ShowRequested += () => _shown++;
        return _app = app;
    }

    static string[] Names(PaletteViewModel palette) =>
        [.. palette.Entries.OfType<PaletteEntry.Item>().Select(e => e.Value.Name)];

    static string[] CommandIds(PaletteViewModel palette) =>
        [.. palette.Entries.OfType<PaletteEntry.Command>().Select(e => e.Value.Id)];

    [Theory]
    [InlineData("en-US", "thung rac")]
    [InlineData("en-US", "Thùng rác")]
    [InlineData("vi-VN", "trash")]
    public void A_command_is_found_in_both_languages_with_or_without_accents(string language, string query)
    {
        var palette = new PaletteViewModel(Model(language)) { Query = query };

        Assert.Contains("go-trash", CommandIds(palette));
    }

    [Fact]
    public void A_late_exact_match_displaces_the_last_prefix_but_show_all_counts_every_match()
    {
        for (var i = 9; i >= 1; i--) Add($"Mail {i}", "alex", "sample");
        Add("Mail", "alex", "sample");
        var app = Model();
        using var palette = new PaletteViewModel(app) { Query = "mail" };

        Assert.Equal(["Mail", "Mail 1", "Mail 2", "Mail 3", "Mail 4", "Mail 5", "Mail 6"], Names(palette));
        var more = Assert.Single(palette.Entries.OfType<PaletteEntry.Command>(), e => e.Value.Id == "show-all");
        Assert.Equal(app.Text.ShowAllResults(10), more.Value.Title(app.Text));
    }

    [Fact]
    public void A_quoted_folder_name_narrows_the_palette_like_the_vault_search()
    {
        _source.Folders = [new Grouping("w", "Home Office")];
        _source.Entries[0] = _source.Entries[0] with { FolderId = "w", FolderName = "Home Office" };
        using var palette = new PaletteViewModel(Model()) { Query = "#\"Home Office\" git" };
        Assert.Equal(["GitHub"], Names(palette));
    }

    [Theory]
    [InlineData("@alex #work login: mail")]
    [InlineData("@alex #work login:")]
    [InlineData("@alex #work login: mlbx")]
    public void Show_all_keeps_the_account_folder_kind_and_matching_rules(string query)
    {
        var other = new FakeVaultSource("two", "sam@example.test");
        _source.Folders = [new Grouping("f", "Work") { AccountId = _source.Account.Id }];
        for (var i = 0; i < 9; i++)
        {
            _source.Add(new VaultItem
            {
                AccountId = _source.Account.Id, Id = $"mail-{i}", Name = $"Mailbox {i}",
                FolderId = "f", FolderName = "Work", Kind = ItemKind.Login,
            });
        }
        var last = _source.Entries[^1];
        _source.Add(last with { Id = "note", Kind = ItemKind.Note });
        _source.Add(last with { Id = "home", FolderId = null, FolderName = null });
        other.Add(last with { Id = "elsewhere", AccountId = other.Account.Id });
        var app = new AppModel(new AppServices
        {
            DemoSources = [_source, other], Time = new FixedTimeProvider(),
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("vi-VN"),
        });
        app.Start();
        var page = Open(app);
        using var palette = new PaletteViewModel(app) { Query = query };
        var more = Assert.Single(palette.Entries.OfType<PaletteEntry.Command>(), e => e.Value.Id == "show-all");
        Assert.Equal(app.Text.ShowAllResults(9), more.Value.Title(app.Text));
        palette.Run(more);
        page.Settle();
        Assert.Equal(Enumerable.Range(0, 9).Select(i => $"Mailbox {i}"), page.RowNames().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Nothing_typed_lists_recent_items_then_favorites()
    {
        var app = Model();
        app.NoteUsed("id-Gitea");

        var palette = new PaletteViewModel(app);

        Assert.Equal(["Gitea", "GitHub"], Names(palette));
        Assert.Contains("new-Login", CommandIds(palette));
    }

    [Fact]
    public void From_another_program_Enter_copies_the_password_and_returns_there()
    {
        var app = Model();
        var palette = new PaletteViewModel(app, fromOtherApp: true) { Query = "github" };
        bool? returned = null;
        palette.Closed += returnFocus => returned = returnFocus;

        palette.Run();

        Assert.Equal("made-up password one", _clipboard.Text);
        Assert.True(returned);
        Assert.Equal("", palette.Query);
        Assert.Equal(["id-GitHub"], app.RecentItems);
    }

    [Fact]
    public void In_the_app_Enter_shows_the_item_in_the_vault()
    {
        var palette = new PaletteViewModel(Model()) { Query = "github" };

        palette.Run();

        Assert.Null(_clipboard.Text);
        Assert.Equal(1, _shown);
        Assert.Single(_requests);
    }

    [Theory]
    [InlineData(KeyModifiers.Control, "made-up password one")]
    [InlineData(KeyModifiers.Control | KeyModifiers.Shift, "alex")]
    public void Keys_choose_what_is_copied(KeyModifiers modifiers, string copied)
    {
        var palette = new PaletteViewModel(Model()) { Query = "github" };

        palette.Run(modifiers: modifiers);

        Assert.Equal(copied, _clipboard.Text);
    }

    [Fact]
    public void An_item_that_asks_for_the_master_password_is_not_copied_from_the_palette()
    {
        var palette = new PaletteViewModel(Model(), fromOtherApp: true) { Query = "bank" };

        palette.Run();

        Assert.Null(_clipboard.Text);
        Assert.Equal(1, _shown);
        Assert.Single(_requests);
    }

    [Fact]
    public void Only_ids_of_recent_items_are_saved_and_at_most_twelve()
    {
        var app = Model();

        for (var i = 0; i < 20; i++) app.NoteUsed("id-" + i);
        app.NoteUsed("id-GitHub");
        new PaletteViewModel(app, fromOtherApp: true) { Query = "github" }.Run();

        Assert.Equal(12, app.RecentItems.Count);
        Assert.Equal("id-GitHub", app.RecentItems[0]);
        var file = File.ReadAllBytes(Directory.GetFiles(_folder.Path, "*.json").Single());
        var saved = System.Text.Encoding.UTF8.GetString(new FakeProtector().Unprotect(file["VeyloSealed1\n".Length..])!);
        Assert.Contains("id-GitHub", saved);
        Assert.DoesNotContain("made-up password", saved);
        Assert.DoesNotContain("alex", saved);
    }

    [Fact]
    public void A_new_password_can_be_asked_for_by_length()
    {
        var palette = new PaletteViewModel(Model()) { Query = "gen 24" };

        var generated = Assert.IsType<PaletteEntry.Generated>(palette.Entries[0]);
        Assert.Equal(24, generated.Value.Length);
        palette.Run();

        Assert.Equal(generated.Value, _clipboard.Text);
    }

    [Fact]
    public void A_name_nothing_has_offers_a_new_login()
    {
        var palette = new PaletteViewModel(Model()) { Query = "www.newsite.test" };

        var command = Assert.IsType<PaletteEntry.Command>(palette.Entries.Last());

        Assert.Equal("New login “newsite.test”", command.Value.Title(_app!.Text));
    }

    [Fact]
    public void The_keyboard_alone_chooses_runs_and_closes()
    {
        var app = Model();
        var palette = new PaletteViewModel(app);
        List<bool> closed = [];
        palette.Closed += closed.Add;
        var page = _page = new PageHost(app, new PaletteView { App = app, Palette = palette, T = app.Text });

        page.Type("palette-search", "git");
        Assert.Equal(["GitHub", "Gitea"], Names(palette).Order(StringComparer.Ordinal));
        var first = palette.Highlighted;
        page.Window.TypeKey(PhysicalKey.ArrowDown);
        page.Settle();
        Assert.NotEqual(first, palette.Highlighted);

        page.Window.TypeKey(PhysicalKey.Tab);
        page.Settle();
        Assert.NotNull(palette.ActionsFor);
        Assert.Contains("Copy Password", page.Text);

        page.Window.TypeKey(PhysicalKey.Escape);
        page.Settle();
        Assert.Null(palette.ActionsFor);
        Assert.Empty(closed);

        page.Window.TypeKey(PhysicalKey.Enter, KeyModifiers.Control);
        page.Settle();
        Assert.StartsWith("made-up password", _clipboard.Text);
        Assert.Equal([true], closed);
    }

    [Fact]
    public void Ctrl_O_connects_to_a_server_and_does_nothing_for_another_item()
    {
        _source.Add(new VaultItem
        {
            Id = "id-server",
            AccountId = _source.Account.Id,
            Kind = ItemKind.Login,
            Name = "Server",
            Uri = "ssh://root@web-1",
            Uris = ["ssh://root@web-1"],
        });
        var app = Model();
        var palette = new PaletteViewModel(app) { Query = "gitea" };
        List<bool> closed = [];
        palette.Closed += closed.Add;
        var page = _page = new PageHost(app, new PaletteView { App = app, Palette = palette, T = app.Text });

        page.Type("palette-search", "gitea");
        page.Window.TypeKey(PhysicalKey.KeyO, KeyModifiers.Control);
        page.Settle();
        Assert.Empty(closed);
        Assert.Empty(_requests);

        palette.Query = "server";
        page.Settle();
        page.Window.TypeKey(PhysicalKey.KeyO, KeyModifiers.Control);
        page.Settle();
        Assert.Single(closed);
        Assert.Single(_requests);
    }

    [Fact]
    public void Large_type_shows_each_character_and_escape_leaves_it()
    {
        var app = Model();
        var palette = new PaletteViewModel(app) { Query = "gitea" };
        var page = _page = new PageHost(app, new PaletteView { App = app, Palette = palette, T = app.Text });
        Assert.True(palette.OpenActions());
        var large = palette.Entries.OfType<PaletteEntry.Command>().Single(e => e.Value.Id == "large-type");

        palette.Run(large);
        page.Settle();

        Assert.True(page.Has("large-type"));
        Assert.Contains(page.All(), e => e.GetAttribute("aria-label") == "Character 1: m");
        palette.Back();
        page.Settle();
        Assert.False(page.Has("large-type"));
    }

    [Fact]
    public void The_tray_panel_copies_from_favorites_and_codes()
    {
        var app = Model();
        var tray = new TrayViewModel(app);
        var closed = 0;
        tray.Closed += () => closed++;
        var page = _page = new PageHost(app, new TrayPanelView { App = app, Tray = tray, T = app.Text, OpenPalette = () => { } });

        Assert.Equal(["GitHub"], tray.Items.Select(i => i.Name));
        tray.CopyPassword(tray.Items[0]);
        Assert.Equal("made-up password one", _clipboard.Text);

        page.Click("tray-codes");
        tray.CopyCode(tray.Items[0]);
        Assert.Matches("^[0-9]{6}$", _clipboard.Text);
        Assert.Equal(2, closed);
    }

    [Fact]
    public void The_tray_panel_shows_the_logins_of_the_open_page_first()
    {
        var app = Model();
        var tray = new TrayViewModel(app);
        var page = _page = new PageHost(app, new TrayPanelView { App = app, Tray = tray, T = app.Text, OpenPalette = () => { } });
        Assert.False(page.Has("tray-page"));

        tray.ShowOpenPage(new Uri("https://gitea.example.test/user/login"));
        page.Settle();

        Assert.Equal(TrayTab.Page, tray.Tab);
        Assert.Equal("Logins for gitea.example.test", page.ById("tray-page").TextContent.Trim());
        // The items' hosts share the base domain, so all three match.
        Assert.Equal(3, tray.Items.Count);

        page.Click("tray-favorites");
        Assert.Equal(["GitHub"], tray.Items.Select(i => i.Name));
        page.Click("tray-page");
        page.Click(page.All().First(e => e.GetAttribute("aria-label") == "Copy Password: Gitea"));

        Assert.Equal("made-up password two", _clipboard.Text);
        Assert.Null(tray.Site);
    }

    [Fact]
    public void A_page_without_a_login_changes_nothing_in_the_tray_panel()
    {
        var tray = new TrayViewModel(Model());

        tray.ShowOpenPage(new Uri("https://www.elsewhere.test/"));

        Assert.Null(tray.Site);
        Assert.Equal(TrayTab.Favorites, tray.Tab);
    }

    [Fact]
    public void A_page_read_late_does_not_take_over_a_picked_list()
    {
        var tray = new TrayViewModel(Model());
        tray.Show(TrayTab.Codes);

        tray.ShowOpenPage(new Uri("https://gitea.example.test/"));

        Assert.Equal(TrayTab.Codes, tray.Tab);
        Assert.Equal("gitea.example.test", tray.Site);
    }

    PageHost Open(AppModel app) => _page = new PageHost(app);

    [Theory]
    [InlineData("new send", "new-send")]
    [InlineData("go to sends", "go-sends")]
    public void Sends_have_their_commands(string query, string id)
    {
        var palette = new PaletteViewModel(Model()) { Query = query };

        Assert.Contains(id, CommandIds(palette));
    }

    [Fact]
    public void New_Send_from_the_palette_opens_the_form()
    {
        var app = Model();
        var page = Open(app);
        var palette = new PaletteViewModel(app) { Query = "new send" };

        palette.Entries.OfType<PaletteEntry.Command>().First(e => e.Value.Id == "new-send").Value.Run();
        page.Settle();

        Assert.True(page.Has("send-editor"));
    }

    [Fact]
    public void Tray_countdown_mounted_without_a_synchronization_context_tracks_wall_clock_boundaries()
    {
        var app = Model();
        var clock = Assert.IsType<ManualTime>(app.Services.Time);
        var code = _source.Entries.Single(item => item.Name == "GitHub").Totp!;
        var tray = new TrayViewModel(app);
        var page = _page = new PageHost(app, new TrayPanelView { App = app, Tray = tray, T = app.Text, OpenPalette = () => { } });
        var now = clock.GetUtcNow();
        clock.AdjustWallClock(TimeSpan.FromSeconds(code.SecondsRemaining(now)) - TimeSpan.FromMilliseconds(now.Millisecond + 250));
        // Mount like a desktop render, with only the window dispatcher available.
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            tray.Show(TrayTab.Codes);
            page.Host.Root.RunUntilIdle();
            Assert.Contains("1 s", page.ById("tray-panel").TextContent);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        var before = code.DisplayCode(clock.GetUtcNow());
        Assert.Contains(before, page.ById("tray-panel").TextContent);
        clock.Advance(TimeSpan.FromMilliseconds(250));
        page.Settle();
        Assert.DoesNotContain(before, page.ById("tray-panel").TextContent);
        Assert.Contains(code.DisplayCode(clock.GetUtcNow()), page.ById("tray-panel").TextContent);
        Assert.Contains("30 s", page.ById("tray-panel").TextContent);
        clock.Advance(TimeSpan.FromSeconds(1));
        page.Settle();
        Assert.Contains("29 s", page.ById("tray-panel").TextContent);
    }

    [Fact]
    public void Only_visible_codes_need_a_timer_and_they_share_it()
    {
        Add("Second", "alex", "sample", code: true);
        var app = Model();
        var clock = Assert.IsType<ManualTime>(app.Services.Time);
        var page = Open(app);
        var idle = clock.TimerCount;
        page.Select("Gitea");
        Assert.Equal(idle, clock.TimerCount);

        page.Select("GitHub");
        Assert.Equal(idle + 1, clock.TimerCount);
        var code = _source.Entries.Single(item => item.Name == "GitHub").Totp!;
        Assert.Contains(code.DisplayCode(clock.GetUtcNow()), page.ById("detail").TextContent);
        clock.Advance(TimeSpan.FromSeconds(code.Period));
        page.Settle();
        Assert.Contains(code.DisplayCode(clock.GetUtcNow()), page.ById("detail").TextContent);

        page.Click(page.Entry("One-time codes"));
        Assert.Equal(2, page.All().Count(e => e.HasClass("code-value")));
        Assert.Equal(idle + 1, clock.TimerCount);
        clock.Advance(TimeSpan.FromSeconds(code.Period + 1));
        page.Settle();
        Assert.All(page.All().Where(e => e.HasClass("code-value")),
            row => Assert.Equal(code.DisplayCode(clock.GetUtcNow()), row.TextContent));
        Assert.All(page.All().Where(e => e.HasClass("code-seconds")),
            row => Assert.Equal($"{code.SecondsRemaining(clock.GetUtcNow())} s", row.TextContent));
        page.Click(page.Entry("All items"));
        page.Select("Gitea");
        Assert.Equal(idle, clock.TimerCount);
    }

    [Fact]
    public void The_codes_page_lists_the_items_with_a_one_time_code()
    {
        var page = Open(Model());

        page.Click(page.Entry("One-time codes"));

        Assert.True(page.Has("codes"));
        Assert.Contains("GitHub", page.ById("codes").TextContent);
        Assert.DoesNotContain("Gitea", page.ById("codes").TextContent);
        Assert.Matches("[0-9]{3} [0-9]{3}", page.ById("codes").TextContent);
    }

    [Fact]
    public void The_palette_opens_on_the_screen_in_use()
    {
        var screens = new HeadlessScreens();
        screens.SetScreens(
            new Screen("LEFT", new Rect(-1920, 0, 1920, 1080), new Rect(-1920, 0, 1920, 1040), 1, false),
            new Screen("MAIN", new Rect(0, 0, 1920, 1080), new Rect(0, 0, 1920, 1040), 1, true));

        Assert.Equal("LEFT", QuickAccess.PaletteScreen(screens, "LEFT")?.Name);
        Assert.Equal("MAIN", QuickAccess.PaletteScreen(screens, "MAIN")?.Name);
        // Unplugged since, or not known.
        Assert.Equal("MAIN", QuickAccess.PaletteScreen(screens, "GONE")?.Name);
        Assert.Equal("MAIN", QuickAccess.PaletteScreen(screens, null)?.Name);
    }

    [Fact]
    public void The_palette_has_a_button_and_Ctrl_K()
    {
        var app = Model();
        var asked = 0;
        app.PaletteRequested += () => asked++;
        var page = Open(app);

        page.Click("palette-button");
        page.Window.TypeKey(PhysicalKey.KeyK, KeyModifiers.Control);
        page.Settle();

        Assert.Equal(2, asked);
    }

    [Fact]
    public void A_shortcut_is_changed_by_pressing_it_and_can_be_turned_off()
    {
        var app = Model();
        var page = Open(app);
        page.OpenSettings(SettingsSection.Shortcuts);
        Assert.Equal("Ctrl+Shift+Space", app.HotKey(HotKeyAction.Palette));

        page.Click("hotkey-Show");
        page.Window.TypeKey(PhysicalKey.KeyV, KeyModifiers.Control | KeyModifiers.Alt);
        page.Settle();
        page.Click("hotkey-off-Palette");

        Assert.Equal("Ctrl+Alt+V", app.HotKey(HotKeyAction.Show));
        Assert.Equal("", app.HotKey(HotKeyAction.Palette));
    }

    [Fact]
    public void A_shortcut_another_program_has_is_said_in_settings()
    {
        var app = Model();
        var page = Open(app);
        page.OpenSettings(SettingsSection.Shortcuts);

        app.ReportHotKeys(new HashSet<HotKeyAction> { HotKeyAction.Palette });
        page.Settle();

        Assert.Contains("another program uses it", page.Text);
    }

    [Fact]
    public void A_request_from_the_palette_reaches_the_main_window()
    {
        var app = Model();
        var page = Open(app);
        var palette = new PaletteViewModel(app) { Query = "new login" };

        palette.Run(palette.Entries.OfType<PaletteEntry.Command>().Single(e => e.Value.Id == "new-Login"));
        page.Settle();

        Assert.True(page.Has("editor-username"));
    }

    [Fact]
    public void A_scanned_link_fills_the_code_and_the_empty_name_and_user()
    {
        var app = Model();
        var editor = new EditorViewModel(app, new EditorMode.Create(ItemKind.Login), _source.Account.Id);
        const string Link = "otpauth://totp/Example:alex?secret=JBSWY3DPEHPK3PXP";

        editor.UseScanned(Link);

        Assert.Equal((Link, "Example", "alex"), (editor.Totp, editor.Name, editor.Username));
    }

    [Fact]
    public void The_logins_of_the_open_page_come_first()
    {
        var palette = new PaletteViewModel(Model(), fromOtherApp: true);

        palette.ShowOpenPage(new Uri("https://gitea.example.test/user/login"));

        Assert.Equal("Logins for gitea.example.test", palette.Sections[0].Title);
        // The items' own hosts share the base domain, so all three match; none is listed twice.
        Assert.Equal(3, Names(palette).Length);
        Assert.Equal(3, Names(palette).Distinct().Count());
        palette.Reset();
        Assert.DoesNotContain(palette.Sections, s => s.Title.StartsWith("Logins for", StringComparison.Ordinal));
    }

    [Fact]
    public void The_logins_of_the_open_page_follow_what_is_typed_the_page_and_the_vault()
    {
        using var palette = new PaletteViewModel(Model(), fromOtherApp: true);
        string[] OnPage() =>
        [
            .. palette.Sections.Where(s => s.Title.StartsWith("Logins for", StringComparison.Ordinal))
                .SelectMany(s => s.Entries).OfType<PaletteEntry.Item>().Select(e => e.Value.Name).Order(StringComparer.Ordinal),
        ];
        var gitea = new Uri("https://gitea.example.test/user/login");
        palette.ShowOpenPage(gitea);
        Assert.Equal(["Bank", "GitHub", "Gitea"], OnPage());

        palette.Query = "git";
        Assert.Equal(["GitHub", "Gitea"], OnPage());
        palette.Query = "bank";
        Assert.Equal(["Bank"], OnPage());
        palette.Query = "";
        Assert.Equal(["Bank", "GitHub", "Gitea"], OnPage());

        palette.ShowOpenPage(new Uri("https://www.elsewhere.test/"));
        Assert.Empty(OnPage());

        palette.ShowOpenPage(gitea);
        _source.Entries.RemoveAll(item => item.Name == "Bank");
        _source.Change();
        palette.ShowOpenPage(gitea);
        Assert.Equal(["GitHub", "Gitea"], OnPage());
    }

    [Theory]
    [InlineData("git")]
    [InlineData("generate 24")]
    [InlineData("> lock")]
    public void A_sync_leaves_what_is_typed_and_the_highlighted_row(string query)
    {
        using var palette = new PaletteViewModel(Model(), fromOtherApp: true);
        palette.ShowOpenPage(new Uri("https://gitea.example.test/user/login"));
        palette.Query = query;
        palette.Move(1);
        var (rows, selected, sections) = (palette.Entries, palette.Selected, palette.Sections.Select(s => s.Title).ToList());

        // It says so when it starts and when it ends.
        _source.Change();
        _source.Change();

        Assert.Equal(query, palette.Query);
        Assert.Equal(selected, palette.Selected);
        Assert.Equal(sections, palette.Sections.Select(s => s.Title));
        Assert.Equal(
            rows.Select(row => row is PaletteEntry.Command command ? command.Value.Id : (object)row),
            palette.Entries.Select(row => row is PaletteEntry.Command command ? command.Value.Id : (object)row));
    }

    [Fact]
    public void The_highlighted_item_stays_it_when_a_sync_moves_it()
    {
        using var palette = new PaletteViewModel(Model()) { Query = "git" };
        palette.Highlight(palette.Entries.ToList().FindIndex(e => e is PaletteEntry.Item { Value.Name: "Gitea" }));

        Add("Git", "alex", "made-up password four");
        var gitea = _source.Entries.FindIndex(item => item.Name == "Gitea");
        _source.Entries[gitea] = _source.Entries[gitea] with { Password = "made-up password five" };
        _source.Change();

        Assert.Contains("Git", Names(palette));
        Assert.Equal("made-up password five", Assert.IsType<PaletteEntry.Item>(palette.Highlighted).Value.Password);

        _source.Entries.RemoveAt(gitea);
        _source.Change();
        Assert.Equal("git", palette.Query);
        Assert.Equal(0, palette.Selected);
    }

    [Fact]
    public void The_actions_of_an_item_follow_a_sync_and_close_when_it_is_gone()
    {
        using var palette = new PaletteViewModel(Model()) { Query = "gitea" };
        Assert.True(palette.OpenActions());
        palette.Run(palette.Entries.First(e => e is PaletteEntry.Command { Value.Id: "large-type" }));
        _source.Change();
        Assert.Equal("made-up password two", palette.LargeType);

        var gitea = _source.Entries.FindIndex(item => item.Name == "Gitea");
        _source.Entries[gitea] = _source.Entries[gitea] with { Password = "made-up password five" };
        _source.Change();
        Assert.Null(palette.LargeType);
        Assert.Equal("made-up password five", palette.ActionsFor?.Password);

        _source.Entries.RemoveAt(gitea);
        _source.Change();
        Assert.Null(palette.ActionsFor);
        Assert.Equal("gitea", palette.Query);
        Assert.Empty(Names(palette));
    }

    [Fact]
    public void Matching_the_open_page_is_off_until_turned_on()
    {
        var app = Model();
        Assert.False(app.MatchOpenPage);

        app.SetMatchOpenPage(true);

        Assert.True(new SettingsStore(_folder.Path, new FakeProtector()).Load().MatchOpenPage);
    }

    [Fact]
    public void A_new_login_made_over_a_browser_is_for_its_page()
    {
        var app = Model();
        var page = Open(app);
        var palette = new PaletteViewModel(app, fromOtherApp: true);
        palette.ShowOpenPage(new Uri("https://www.newsite.test/join"));
        palette.Query = "> new login";

        palette.Run(palette.Entries.OfType<PaletteEntry.Command>().Single(e => e.Value.Id == "new-Login"));
        page.Settle();

        Assert.Equal("newsite.test", ((AwAUI.UI.InputElement)page.ById("editor-name")).Value);
        Assert.Equal("https://www.newsite.test/join", ((AwAUI.UI.InputElement)page.ById("editor-website-1")).Value);
    }

    [Fact]
    public void A_read_only_vault_offers_nothing_that_changes_it()
    {
        _source.CanWrite = false;
        var palette = new PaletteViewModel(Model()) { Query = "github" };
        var commands = palette.Commands().Select(c => c.Id).ToList();

        Assert.DoesNotContain(commands, id => id.StartsWith("new-", StringComparison.Ordinal));
        Assert.Contains("copy-new-password", commands);
        palette.OpenActions();
        var actions = palette.Entries.OfType<PaletteEntry.Command>().Select(e => e.Value.Id).ToList();
        Assert.Contains("show-item", actions);
        Assert.DoesNotContain("edit", actions);
        Assert.DoesNotContain("favorite", actions);
        Assert.DoesNotContain("trash", actions);
    }
}


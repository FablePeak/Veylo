using AwAUI.Platform;
using AwAUI.UI;
using AwAUI.UI.Accessibility;
using Veylo.Services;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.ViewModels;

namespace Veylo.Tests;

/// <summary>The pages of Settings, Help, the list of keys, and that every control of a page has a name.</summary>
public sealed class SettingsPageTests : IDisposable
{
    readonly TemporaryFolder _folder = new();
    readonly FakeStartAtLogin _login = new();
    PageHost? _page;

    public void Dispose()
    {
        _page?.Dispose();
        _folder.Dispose();
    }

    PageHost Page(string language = "en-US", bool demo = true, IStartAtLogin? login = null, bool motion = false)
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = demo ? [new SampleVaultSource(new ManualTime())] : [],
            Sessions = demo ? null : new()
            {
                Store = new AccountStore(_folder.Path, new MemorySecretStore(), new FakeProtector()),
                MakeClient = (_, _) => throw new InvalidOperationException("These tests make no request."),
            },
            Time = new ManualTime(),
            Settings = new SettingsStore(_folder.Path, new FakeProtector()),
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo(language),
            Clipboard = new FakeClipboard(),
            StartAtLogin = login ?? _login,
        });
        app.Start();
        return _page = new PageHost(app, motion: motion);
    }

    AppSettings Saved() => new SettingsStore(_folder.Path, new FakeProtector()).Load();

    [Theory]
    [InlineData(SettingsSection.General, "language")]
    [InlineData(SettingsSection.Accounts, null)]
    [InlineData(SettingsSection.Security, "lock-after")]
    [InlineData(SettingsSection.Shortcuts, "hotkey-Palette")]
    [InlineData(SettingsSection.Browser, null)]
    [InlineData(SettingsSection.About, "about-version")]
    public void Every_page_of_settings_shows_its_own_controls(SettingsSection section, string? id)
    {
        var page = Page();
        page.OpenSettings(section);

        if (id is not null) Assert.True(page.Has(id), id);
        // The demo has nothing to show on these, and says so instead of being empty.
        else Assert.Contains(section == SettingsSection.Browser ? "cannot be connected" : "no account", page.Text);
        Assert.Equal(section == SettingsSection.General, page.Has("language"));
        Assert.Equal(section == SettingsSection.Security, page.Has("lock-after"));

        page.Click("settings-done");
        Assert.True(page.Has("settings"));
    }

    [Fact]
    public void A_click_on_the_name_of_a_setting_turns_it_on_and_off()
    {
        var page = Page();
        page.OpenSettings(SettingsSection.General);
        var line = page.All().Single(e => e.HasClass("switch") && PageHost.Descendants(e).Any(child => child.Id == "keep-in-tray"));
        var name = PageHost.Descendants(line).First(e => e.HasClass("setting-text"));
        var before = page.App.KeepInTray;

        page.Click(name);
        Assert.Equal(!before, page.App.KeepInTray);
        page.Click(name);
        Assert.Equal(before, page.App.KeepInTray);
        page.Click("keep-in-tray");
        Assert.Equal(!before, page.App.KeepInTray);
    }

    [Fact]
    public void Each_page_of_settings_is_listed_once()
    {
        var page = Page();
        page.OpenSettings(SettingsSection.General);

        Assert.Equal(
            ["tab-General", "tab-Accounts", "tab-Security", "tab-Shortcuts", "tab-Browser", "tab-About"],
            page.All().Where(e => e.Id?.StartsWith("tab-", StringComparison.Ordinal) == true).Select(e => e.Id));
    }

    [Fact]
    public void Motion_is_reduced_when_the_app_is_told_to()
    {
        var page = Page(motion: true);
        page.OpenSettings(SettingsSection.General);
        bool Reduced() => page.Host.Pipeline.StyleEngine.Environment.Media.PrefersReducedMotion;
        Assert.False(Reduced());

        page.Click("reduce-motion");
        Assert.True(Reduced());
        Assert.True(Saved().ReduceMotion);

        page.Click("reduce-motion");
        Assert.False(Reduced());
    }

    [Fact]
    public void The_window_is_light_or_dark_as_chosen_or_as_the_system_is()
    {
        var page = Page();
        string? Shown() => page.Host.Root.RootElement.GetAttribute("data-theme");
        page.Click("theme");
        Assert.Equal("dark", Shown());
        Assert.Equal(ColorTheme.Dark, Saved().Theme);
        Assert.Equal("Switch to light mode", page.ById("theme").GetAttribute("aria-label"));

        page.OpenSettings(SettingsSection.General);
        page.Click("theme-Light");
        Assert.Equal("light", Shown());
        Assert.Equal(ColorTheme.Light, Saved().Theme);

        page.Click("theme-System");
        Assert.Null(Shown());
        Assert.False(page.App.IsDark);
        page.App.SetSystemDark(true);
        Assert.True(page.App.IsDark);
    }

    [Theory]
    [InlineData("settings-import", "import-dialog", "import-cancel")]
    [InlineData("settings-export", "export-dialog", "export-cancel")]
    public void Import_and_export_open_over_the_settings_and_leave_them_open(string button, string dialog, string cancel)
    {
        var page = Page();
        page.OpenSettings(SettingsSection.General);
        page.Click(button);
        Assert.True(page.Has(dialog));
        Assert.True(page.Has("settings-page"));

        page.Click(cancel);
        Assert.False(page.Has(dialog));
        Assert.True(page.Has("settings-page"));
    }

    [Fact]
    public void Reduce_transparency_covers_the_page_behind_a_dialog()
    {
        var page = Page();
        page.OpenSettings(SettingsSection.General);
        Assert.DoesNotContain(page.All(), e => e.HasClass("opaque"));

        page.Click("reduce-transparency");

        Assert.Contains(page.All(), e => e.HasClass("root") && e.HasClass("opaque"));
        Assert.True(Saved().ReduceTransparency);
    }

    [Fact]
    public void Starting_at_sign_in_is_turned_on_and_off()
    {
        var page = Page();
        page.OpenSettings(SettingsSection.General);

        page.Click("open-at-login");
        Assert.True(_login.IsOn);

        page.Click("open-at-login");
        Assert.False(_login.IsOn);
    }

    [Fact]
    public void A_refused_start_at_sign_in_is_said()
    {
        _login.Refuses = true;
        var page = Page();
        page.OpenSettings(SettingsSection.General);

        page.Click("open-at-login");

        Assert.False(_login.IsOn);
        Assert.Contains("Windows did not allow the change.", page.Text);
    }

    [Fact]
    public void F1_opens_help_and_the_topics_can_be_searched()
    {
        var page = Page();
        page.Click("settings");
        page.Click("settings-done");

        page.ById("palette-button").Focus();
        page.Window.TypeKey(PhysicalKey.F1);
        page.Settle();
        Assert.True(page.Has("help-page"));
        Assert.Contains("Ctrl+Shift+Space opens it from any program", page.Text);

        page.Type("help-filter", "watchtower");
        Assert.Contains("breached passwords", page.Text);
        Assert.DoesNotContain("Lock and unlock", page.Text);

        page.Click("help-back");
        Assert.True(page.Has("about-version"));
    }

    [Fact]
    public void The_list_of_keys_has_the_chosen_ones_and_can_be_searched()
    {
        var page = Page();
        page.App.SetHotKey(HotKeyAction.Lock, "Ctrl+Alt+L");
        page.ById("palette-button").Focus();

        page.Window.TypeKey(PhysicalKey.Slash, KeyModifiers.Control | KeyModifiers.Shift);
        page.Settle();

        Assert.True(page.Has("keys-page"));
        Assert.Contains("Ctrl+Alt+L", page.Text);
        page.Type("keys-filter", "user name");
        Assert.Contains("Ctrl+Shift+C", page.Text);
        Assert.DoesNotContain("Ctrl+Alt+L", page.Text);

        page.Click("keys-back");
        Assert.True(page.Has("hotkey-Palette"));
    }

    [Fact]
    public void Ctrl_F_goes_to_the_search_box()
    {
        var page = Page();
        page.ById("palette-button").Focus();

        page.Window.TypeKey(PhysicalKey.KeyF, KeyModifiers.Control);
        page.Window.TypeText("made");
        page.Settle();

        Assert.Equal("made", Assert.Single(page.All(), e => e is { Tag: "input" } && InSearch(e)).GetAttribute("value"));
        static bool InSearch(Element? e) => e is not null && (e.Id == "vault-search" || InSearch(e.Parent));
    }

    [Fact]
    public void Ctrl_A_selects_every_item_of_the_list()
    {
        var page = Page();
        page.Select(PageHost.Descendants(page.Rows()[0]).First(e => e.HasClass("aw-datagrid-cell")).TextContent.Trim());

        page.Window.TypeKey(PhysicalKey.KeyA, KeyModifiers.Control);
        page.Settle();

        var all = new SampleVaultSource(new ManualTime()).Items.Count(item => !item.IsDeleted && !item.IsArchived);
        Assert.Contains($"{all} selected", page.Text);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("vi-VN")]
    public void Every_control_of_every_page_has_a_name(string language)
    {
        var page = Page(language);
        List<string> nameless = [];
        var controls = 0;
        void Check(string where) => controls += Walk(page.Host.Root.Accessibility.Root, where, nameless);

        page.Settle();
        Check("vault");
        page.Select(page.Rows().Select(row => PageHost.Descendants(row).First(e => e.HasClass("aw-datagrid-cell"))).First().TextContent.Trim());
        Check("an item");
        foreach (var section in new[]
        {
            SettingsSection.General, SettingsSection.Accounts, SettingsSection.Security, SettingsSection.Shortcuts,
            SettingsSection.About,
        })
        {
            page.OpenSettings(section);
            Check(section.ToString());
            page.Click("settings-done");
        }

        page.OpenSettings(SettingsSection.About);
        page.Click("about-help");
        Check("help");
        page.Click("help-shortcuts");
        Check("keys");
        page.Click("keys-back");
        page.Click("settings-done");

        page.OpenSettings(SettingsSection.General);
        page.Click("settings-import");
        Check("import");
        page.Click("import-cancel");
        page.Click("settings-export");
        Check("export");
        page.Click("export-cancel");

        Assert.Empty(nameless);
        Assert.True(controls > 60, $"only {controls} controls were looked at");
    }

    [Fact]
    public void Every_control_of_the_editor_and_of_the_other_pages_of_the_sidebar_has_a_name()
    {
        var page = Page();
        List<string> nameless = [];
        var controls = 0;
        void Check(string where) => controls += Walk(page.Host.Root.Accessibility.Root, where, nameless);

        foreach (var kind in new[] { "Login", "Card", "Identity", "Secure note", "SSH key" })
        {
            page.Choose("new-item", kind);
            Check("new " + kind);
            page.Click("editor-cancel");
        }

        foreach (var entry in new[] { "One-time codes", "Sends", "Generator", "Watchtower" })
        {
            page.Click(page.All().First(e => e.Role == Role.TreeItem && e.TextContent.Trim().StartsWith(entry, StringComparison.Ordinal)));
            Check(entry);
        }

        page.Click(page.Entry("Sends"));
        page.Click("new-send");
        Check("new send");

        Assert.Empty(nameless);
        Assert.True(controls > 150, $"only {controls} controls were looked at");
    }

    [Fact]
    public void Every_control_of_the_sign_in_screen_has_a_name()
    {
        var page = Page(demo: false);
        List<string> nameless = [];

        var controls = Walk(page.Host.Root.Accessibility.Root, "sign in", nameless);

        Assert.Empty(nameless);
        Assert.True(controls > 4, $"only {controls} controls were looked at");
    }

    [Fact]
    public void Masked_fields_do_not_tell_assistive_technology_what_is_in_them()
    {
        var page = Page();
        page.Choose("new-item", "Login");
        page.Type("editor-password", "made-up-secret");
        var field = Nodes(page.Host.Root.Accessibility.Root).Single(node => node.Text?.Value == new string('\u2022', 14));

        Assert.True(field.State.HasFlag(AccessibilityState.Password));
        Assert.DoesNotContain(Nodes(page.Host.Root.Accessibility.Root), node =>
            Tells(node.Name) || Tells(node.Value) || Tells(node.Description) || Tells(node.Text?.Value) || Tells(node.Text?.SelectedText)
            || Tells(node.TextPattern?.Value));

        static bool Tells(string? text) => text?.Contains("made-up", StringComparison.Ordinal) == true;

        static IEnumerable<AccessibilityNode> Nodes(AccessibilityNode node) => node.Children.SelectMany(Nodes).Prepend(node);
    }

    static readonly string[] Controls =
        ["button", "checkbox", "combobox", "textbox", "searchbox", "menuitem", "treeitem", "link", "slider", "switch", "radio", "tab", "spinbutton"];

    // How many controls there are under a node, noting the ones without a name.
    static int Walk(AccessibilityNode node, string where, List<string> nameless)
    {
        var count = 0;
        if (Controls.Contains(node.Role.ToString(), StringComparer.OrdinalIgnoreCase))
        {
            count = 1;
            // AwAUI names a number box on the group around it, and gives no way to name the box itself.
            var name = node.Role.ToString().Equals("spinbutton", StringComparison.OrdinalIgnoreCase) ? node.Parent?.Name : node.Name;
            if (string.IsNullOrWhiteSpace(name)) nameless.Add($"{where}: {node.Role} {node.Element?.Id} {node.Element?.TextContent}");
        }

        return count + node.Children.Sum(child => Walk(child, where, nameless));
    }

    sealed class FakeStartAtLogin : IStartAtLogin
    {
        public bool IsOn { get; private set; }

        public bool Refuses { get; set; }

        public bool Set(bool on)
        {
            if (Refuses) return false;
            IsOn = on;
            return true;
        }
    }
}

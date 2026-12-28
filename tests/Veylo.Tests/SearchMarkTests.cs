using AwAUI.Platform;
using AwAUI.UI;
using Veylo.Search;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.ViewModels;
using Veylo.Views;

namespace Veylo.Tests;

/// <summary>What a search marks in the texts it found: the places themselves, and the page and the palette that show them.</summary>
public sealed class SearchMarkTests : IDisposable
{
    readonly FakeVaultSource _source = new();
    readonly TemporaryFolder _folder = new();
    PageHost? _page;

    public SearchMarkTests()
    {
        Add("GitHub", "alexchen", ["https://github.com"], folder: "Work");
        Add("Gitea", "sam", ["https://code.example.test", "https://hidden.test/gate"]);
        Add("Đăng nhập ngân hàng", "alex", ["https://bank.example.test"]);
        Add("Router", null, []);
        _source.Folders = [new Grouping("Work", "Work")];
    }

    public void Dispose()
    {
        _page?.Dispose();
        _folder.Dispose();
    }

    static VaultItem Item(string name, string? user, string[] sites) => new()
    {
        Id = name,
        AccountId = "one",
        Name = name,
        Username = user,
        Uri = sites.FirstOrDefault(),
        Uris = sites,
        Host = sites.Length == 0 ? null : new Uri(sites[0]).Host,
        Password = "github-secret",
    };

    void Add(string name, string? user, string[] sites, string? folder = null) => _source.Add(
        Item(name, user, sites) with { AccountId = _source.Account.Id, FolderId = folder, FolderName = folder });

    AppModel Model()
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [_source],
            Time = new ManualTime(),
            Settings = new SettingsStore(_folder.Path, new FakeProtector()),
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
        });
        app.Start();
        return app;
    }

    static string[] Parts(string text, IReadOnlyList<TextMark> marks) => [.. marks.Select(mark => text[mark.Start..mark.End])];

    static string[] Marked(ISearchMatch? search, VaultItem item, SearchField field = SearchField.Name) =>
        search is null ? [] : Parts(field.Of(item), search.Marks(item, field));

    /// <summary>The marked parts of every text on the page, in the order of the page.</summary>
    static string[] Marked(IEnumerable<Element> elements) =>
    [
        .. elements.OfType<TextElement>().SelectMany(text =>
            (text.HighlightSpans ?? []).Select(span => text.TextContent[span.Start..span.End])),
    ];

    static string[] Marked(PageHost page, string row) =>
        Marked(PageHost.Descendants(page.Rows().Single(r => r.TextContent.Contains(row, StringComparison.Ordinal))));

    /// <summary>Replaces what is in the field, as selecting it all and typing does.</summary>
    static void Search(PageHost page, string id, string text)
    {
        page.ById(id).Focus();
        page.Window.TypeKey(PhysicalKey.KeyA, KeyModifiers.Control);
        page.Window.TypeKey(PhysicalKey.Backspace);
        page.Settle();
        Assert.Equal("", ((InputElement)page.ById(id)).Value);
        page.Type(id, text);
    }

    // ---- the places ----

    [Theory]
    [InlineData("GitHub", "HUB", "Hub")]
    [InlineData("GitHub", "hub git", "GitHub")]
    [InlineData("Đăng nhập ngân hàng", "dang", "Đăng")]
    [InlineData("Đăng nhập ngân hàng", "hang ngan", "ngân|hàng")]
    [InlineData("Đăng nhập ngân hàng", "Ngân", "ngân")]
    [InlineData("Đăng nhập", "ang nh", "ăng|nh")]
    [InlineData("banana", "ana", "anana")]
    [InlineData("🔑 Khóa 🔑", "khoa", "Khóa")]
    [InlineData("GitHub", "lab", "")]
    [InlineData("GitHub", "  ", "")]
    public void Every_word_is_marked_where_it_stands_in_the_text_as_shown(string name, string query, string parts) =>
        Assert.Equal(
            parts.Split('|', StringSplitOptions.RemoveEmptyEntries), Marked(WordMatch.Of(query), Item(name, null, [])));

    [Fact]
    public void An_accent_that_is_a_character_of_its_own_belongs_to_its_letter()
    {
        var name = "Ngân hàng ế".Normalize(System.Text.NormalizationForm.FormD);
        Assert.Equal(["Ngân".Normalize(System.Text.NormalizationForm.FormD)], Marked(WordMatch.Of("ngan"), Item(name, null, [])));
        Assert.Equal(["ế".Normalize(System.Text.NormalizationForm.FormD)], Marked(WordMatch.Of("e"), Item(name, null, [])));
    }

    [Fact]
    public void A_text_that_cannot_be_decomposed_is_still_marked()
    {
        Assert.Equal(["b"], Marked(WordMatch.Of("b"), Item("é\ud800b", null, [])));
    }

    [Theory]
    [InlineData("GitHub")]
    [InlineData("Đăng nhập ngân hàng Ế ự")]
    [InlineData("각 İ ß ﬁ 🔑")]
    [InlineData("a\u0323\u0302b")]
    public void Every_letter_of_the_searched_form_is_found_in_the_text(string name)
    {
        List<int> origins = [];
        var folded = TextFold.Fold(name, origins);

        Assert.Equal(TextFold.Fold(name), folded);
        Assert.True(origins.Count == folded.Length || (origins.Count == 0 && folded.Length == name.Length));
        Assert.Equal(origins.Order(), origins);
        foreach (var letter in folded.Where(c => c != ' '))
        {
            var marks = TextMark.Find(name, [letter.ToString()]);
            Assert.NotEmpty(marks);
            Assert.All(marks, mark => Assert.InRange(mark.End, mark.Start + 1, name.Length));
        }
    }

    [Fact]
    public void A_match_in_a_website_that_is_not_shown_marks_nothing()
    {
        var item = Item("Gitea", "sam", ["https://code.example.test", "https://hidden.test/gate"]);
        var search = WordMatch.Of("hidden");

        Assert.True(search!.Matches(item));
        foreach (var field in Enum.GetValues<SearchField>()) Assert.Empty(search.Marks(item, field));
    }

    [Theory]
    [InlineData("git", "Git", "", "git")]
    [InlineData("chen alex", "", "alexchen", "")]
    [InlineData("hub alex", "Hub", "alex", "hub")]
    [InlineData("gthb", "G|tH|b", "", "")]
    [InlineData("nothing", "", "", "")]
    [InlineData("", "", "", "")]
    public void The_palette_marks_what_gave_the_item_its_place(string query, string name, string user, string host)
    {
        var item = Item("GitHub", "alexchen", ["https://github.com"]);
        var search = new PaletteRank.Matcher(query);

        Assert.Equal(name.Split('|', StringSplitOptions.RemoveEmptyEntries), Marked(search, item));
        Assert.Equal(user.Split('|', StringSplitOptions.RemoveEmptyEntries), Marked(search, item, SearchField.Username));
        Assert.Equal(host.Split('|', StringSplitOptions.RemoveEmptyEntries), Marked(search, item, SearchField.Host));
    }

    // ---- the page ----

    [Fact]
    public void Typing_marks_the_columns_and_clearing_the_field_takes_the_marks_away()
    {
        var page = _page = new PageHost(Model());
        Assert.Empty(Marked(page.All()));

        Search(page, "vault-search", "git");
        Assert.Equal(["Git", "git"], Marked(page, "GitHub"));
        Assert.Equal(["Git"], Marked(page, "Gitea"));

        // The same row stays in the list: its marks still follow the text.
        Search(page, "vault-search", "gith");
        Assert.Equal(["GitH", "gith"], Marked(page, "GitHub"));
        Search(page, "vault-search", "alexc github");
        Assert.Equal(["GitHub", "alexc", "github"], Marked(page, "GitHub"));

        Search(page, "vault-search", "ngan");
        Assert.Equal(["ngân"], Marked(page.All()));

        Search(page, "vault-search", "");
        Assert.Equal(4, page.Rows().Count());
        Assert.Empty(Marked(page.All()));
    }

    [Fact]
    public void A_filter_is_no_text_to_mark()
    {
        var page = _page = new PageHost(Model());

        Search(page, "vault-search", "folder:work ");
        Assert.Equal(["GitHub"], page.RowNames());
        Assert.Empty(Marked(page.All()));

        Search(page, "vault-search", "hub");
        Assert.Equal(["Hub", "hub"], Marked(page.All()));
    }

    [Fact]
    public void Nothing_is_marked_for_a_match_that_the_list_does_not_show()
    {
        var page = _page = new PageHost(Model());

        Search(page, "vault-search", "hidden");

        Assert.Equal(["Gitea"], page.RowNames());
        Assert.Empty(Marked(page.All()));
    }

    [Fact]
    public void The_marks_have_the_colors_of_the_theme()
    {
        var app = Model();
        var page = _page = new PageHost(app);
        app.SetTheme(ColorTheme.Light);
        Search(page, "vault-search", "gitea");
        page.Settle();
        var light = Span();

        app.SetTheme(ColorTheme.Dark);
        page.Settle();
        var dark = Span();

        Assert.NotEqual(light.Background, dark.Background);
        Assert.True(Contrast(light) >= 7, $"light {Contrast(light)}");
        Assert.True(Contrast(dark) >= 4.5, $"dark {Contrast(dark)}");

        TextHighlightSpan Span() => Assert.Single(page.All().OfType<TextElement>().SelectMany(text => text.HighlightSpans ?? []));

        static double Contrast(TextHighlightSpan span)
        {
            var (a, b) = (Luminance(span.Background!.Value), Luminance(span.Foreground!.Value));
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }

        static double Luminance(AwAUI.Color color) => 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

        static double Linear(double part) => part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
    }

    [Fact]
    public void The_results_of_the_palette_keep_its_marks_in_the_list()
    {
        var app = Model();
        var page = _page = new PageHost(app);

        app.Request(shell => shell.Vault.ShowPaletteResults(PaletteQuery.Parse("gthb", [], [])));
        page.Settle();
        Assert.Equal(["GitHub"], page.RowNames());
        Assert.Equal(["G", "tH", "b"], Marked(page.All()));

        Search(page, "vault-search", "github");
        Assert.Equal(["GitHub", "github"], Marked(page.All()));
    }

    // ---- the Sends ----

    [Fact]
    public void The_list_of_Sends_marks_the_name_and_nothing_for_a_match_in_the_text()
    {
        _source.AddSend("Mã cửa công ty", "one", "made-up-door-code");
        _source.AddSend("Company door", "two", "hello");
        var app = Model();
        app.SetTheme(ColorTheme.Light);
        var page = _page = new PageHost(app);
        page.Click(page.Entry("Sends"));

        Search(page, "sends-search", "cong cua");
        Assert.Equal(["cửa", "công"], Marked(page.All()));

        Search(page, "sends-search", "door");
        Assert.Contains("Mã cửa công ty", page.Text);
        Assert.Equal(["door"], Marked(page.All()));

        // The page of the Sends is not made again for a theme by itself.
        var light = Color();
        app.SetTheme(ColorTheme.Dark);
        page.Settle();
        Assert.NotEqual(light, Color());

        page.Window.TypeKey(PhysicalKey.KeyA, KeyModifiers.Control);
        page.Window.TypeKey(PhysicalKey.Backspace);
        page.Settle();
        Assert.Empty(Marked(page.All()));

        AwAUI.Color? Color() =>
            Assert.Single(page.All().OfType<TextElement>().SelectMany(text => text.HighlightSpans ?? [])).Background;
    }

    // ---- the palette ----

    [Fact]
    public void The_palette_marks_names_user_names_and_commands_but_no_kind_and_no_action()
    {
        var app = Model();
        using var palette = new PaletteViewModel(app);
        var page = _page = new PageHost(app, new PaletteView { App = app, Palette = palette, T = app.Text });
        Assert.Empty(Marked(page.All()));

        Search(page, "palette-search", "alex");
        Assert.Equal(["alex", "alex"], Marked(page.All()));

        // Without a user name the row says "Login", which nobody searched in.
        Search(page, "palette-search", "o");
        Assert.DoesNotContain(PageHost.Descendants(page.ById("p-row-0")).OfType<TextElement>(), text =>
            text.TextContent == VaultViewModel.KindName(ItemKind.Login, app.Text) && text.HighlightSpans is { Count: > 0 });
        Search(page, "palette-search", "trash");
        Assert.Contains("Trash", Marked(page.All()));

        Search(page, "palette-search", "gith");
        Assert.Equal(["GitH"], Marked(page.All()));
        palette.OpenActions();
        page.Settle();
        Assert.NotEmpty(palette.Entries);
        Assert.Empty(Marked(page.All()));
    }

    [Fact]
    public void A_password_and_an_offer_of_the_palette_are_not_marked()
    {
        var app = Model();
        using var palette = new PaletteViewModel(app);
        var page = _page = new PageHost(app, new PaletteView { App = app, Palette = palette, T = app.Text });

        Search(page, "palette-search", "zzqq");
        Assert.Contains(palette.Entries, entry => entry is PaletteEntry.Command { Value.Id: "create-typed" });
        Assert.Empty(Marked(page.All()));

        Search(page, "palette-search", "password");
        var made = Assert.Single(palette.Entries.OfType<PaletteEntry.Generated>());
        Assert.DoesNotContain(page.All().OfType<TextElement>(), text =>
            text.TextContent == made.Value && text.HighlightSpans is { Count: > 0 });
    }
}

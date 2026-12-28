using AwAUI.Platform;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

/// <summary>The search field and its filters, through the real page.</summary>
public sealed class SearchPageTests : IDisposable
{
    readonly FakeVaultSource _source = new();
    readonly TemporaryFolder _folder = new();
    PageHost? _page;

    public SearchPageTests()
    {
        Add("GitHub", "alexchen", "https://github.com", folder: "Work");
        Add("Gitea", "sam", "https://git.example.test", folder: "Work/Servers", favorite: true);
        Add("Đăng nhập ngân hàng", "alex", "https://bank.example.test");
        _source.Folders = [new Grouping("f1", "Work"), new Grouping("f2", "Work/Servers")];
    }

    public void Dispose()
    {
        _page?.Dispose();
        _folder.Dispose();
    }

    void Add(string name, string user, string uri, string? folder = null, bool favorite = false) => _source.Add(new VaultItem
    {
        Id = name,
        AccountId = _source.Account.Id,
        Name = name,
        Username = user,
        Uri = uri,
        Uris = [uri],
        Password = "a long made-up password 1!",
        FolderId = folder,
        FolderName = folder,
        Favorite = favorite,
    });

    AppModel Model() => new(new AppServices
    {
        DemoSources = [_source],
        Time = new ManualTime(),
        Settings = new SettingsStore(_folder.Path, new FakeProtector()),
        SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
    });

    PageHost Open()
    {
        var app = Model();
        app.Start();
        return _page = new PageHost(app);
    }

    static string SearchBox(PageHost page) => ((AwAUI.UI.InputElement)page.ById("vault-search")).Value;

    static string[] Names(PageHost page) => [.. page.RowNames().Order(StringComparer.Ordinal)];

    [Theory]
    [InlineData("git alex", "GitHub")]
    [InlineData("example sam", "Gitea")]
    [InlineData("dang nhap", "Đăng nhập ngân hàng")]
    [InlineData("NGAN hang", "Đăng nhập ngân hàng")]
    public void Every_word_has_to_be_found_without_case_or_accents(string query, string found)
    {
        var page = Open();

        page.Type("vault-search", query);

        Assert.Equal([found], Names(page));
    }

    [Fact]
    public void A_finished_token_becomes_a_chip_and_leaves_the_text()
    {
        var page = Open();

        page.Type("vault-search", "git is:fav ");

        Assert.Equal(["Gitea"], Names(page));
        var chip = Assert.Single(PageHost.Descendants(page.ById("filter-chips")), e => e.HasClass("chip"));
        Assert.Equal("Favorites", chip.TextContent.Trim());
        Assert.Equal("Remove filter Favorites", chip.GetAttribute("aria-label"));
        Assert.True(page.App.Filters.Favorites);
        Assert.Equal("git ", SearchBox(page));
    }

    [Fact]
    public void A_folder_token_takes_the_folder_it_names_with_its_subfolders()
    {
        var page = Open();

        page.Type("vault-search", "#work ");

        Assert.Equal("Work", page.App.Filters.Folder);
        Assert.Equal(["GitHub", "Gitea"], Names(page));
    }

    [Fact]
    public void A_folder_that_does_not_exist_stays_search_text()
    {
        var page = Open();

        page.Type("vault-search", "#hashtag ");

        Assert.True(page.App.Filters.IsEmpty);
        Assert.Equal("#hashtag ", SearchBox(page));
        Assert.Empty(page.Rows());
    }

    [Fact]
    public void The_filters_stay_for_the_next_start()
    {
        var first = Open();
        first.Type("vault-search", "folder:servers ");
        first.Dispose();

        var page = Open();

        Assert.Equal("Work/Servers", page.App.Filters.Folder);
        Assert.Equal(["Gitea"], Names(page));
        page.Click("clear-filters");
        Assert.Equal(3, page.Rows().Length);
    }

    [Fact]
    public void Backspace_takes_off_the_last_filter_and_escape_the_rest()
    {
        var page = Open();
        page.Type("vault-search", "is:fav ");
        page.Type("vault-search", "type:login ");
        Assert.Equal(2, page.App.Filters.Count);

        page.Window.TypeKey(PhysicalKey.Backspace);
        page.Settle();
        Assert.Equal(1, page.App.Filters.Count);

        page.Window.TypeKey(PhysicalKey.Escape);
        page.Settle();
        Assert.True(page.App.Filters.IsEmpty);
    }

    [Fact]
    public void Dismissing_suggestions_only_applies_to_the_current_edit()
    {
        var page = Open();
        page.Type("vault-search", "is:f");
        Assert.True(page.Has("search-suggestions"));
        page.Window.TypeKey(PhysicalKey.Escape);
        page.Settle();
        Assert.False(page.Has("search-suggestions"));
        Assert.Equal("is:f", SearchBox(page));
        page.Window.TypeKey(PhysicalKey.Escape);
        page.Settle();
        Assert.Empty(SearchBox(page));

        page.Type("vault-search", "is:f");
        Assert.True(page.Has("search-suggestions"));
        page.Window.TypeKey(PhysicalKey.Enter);
        page.Settle();
        Assert.Equal(["Gitea"], Names(page));
    }

    [Theory]
    [InlineData("folder:\"Home Office\" ")]
    [InlineData("#\"Home Office\" ")]
    public void Quoted_folder_filters_accept_spaces_in_both_forms(string query)
    {
        _source.Folders = [new Grouping("home", "Home Office")];
        Add("Desktop", "test", "https://desk.example.test", folder: "Home Office");
        var page = Open();
        page.Type("vault-search", query);
        Assert.Equal("Home Office", page.App.Filters.Folder);
        Assert.Equal(["Desktop"], Names(page));
    }

    [Theory]
    [InlineData("folder:Đá ")]
    [InlineData("folder:Đá")]
    public void A_folder_spelled_exactly_wins_over_a_name_with_different_accents(string query)
    {
        _source.Folders = [new Grouping("a", "Da"), new Grouping("b", "Đá")];
        Add("Skin", "test", "https://one.example.test", folder: "Da");
        Add("Stone", "test", "https://two.example.test", folder: "Đá");
        var page = Open();
        page.Type("vault-search", query);
        if (!query.EndsWith(' '))
        {
            page.Window.TypeKey(PhysicalKey.Enter);
            page.Settle();
        }

        Assert.Equal("Đá", page.App.Filters.Folder);
        Assert.Equal(["Stone"], Names(page));

        page.Type("vault-search", "#đá");
        page.Window.TypeKey(PhysicalKey.Enter);
        page.Settle();
        Assert.Equal("Đá", page.App.Filters.Folder);
        Assert.Equal(["Stone"], Names(page));
    }

    [Fact]
    public void A_half_typed_token_offers_filters()
    {
        var page = Open();

        page.Type("vault-search", "has:o");

        Assert.Contains("Has a one-time code   has:otp", page.Text);
        Assert.Equal(0, page.App.Filters.Count);
        page.Window.TypeKey(PhysicalKey.Enter);
        page.Settle();
        Assert.True(page.App.Filters.HasCode);
        Assert.Equal("", SearchBox(page));
    }

    [Fact]
    public void The_arrows_pick_a_suggestion_and_Tab_takes_it()
    {
        var page = Open();
        page.Type("vault-search", "type:");
        var second = page.All().Where(e => e.HasClass("suggestion")).Select(e => e.TextContent.Trim()).ElementAt(1);

        page.Window.TypeKey(PhysicalKey.ArrowDown);
        page.Settle();
        page.Window.TypeKey(PhysicalKey.Tab);
        page.Settle();

        Assert.Single(page.App.Filters.Tokens);
        Assert.EndsWith(page.App.Filters.Tokens[0].Text, second, StringComparison.Ordinal);
    }
}

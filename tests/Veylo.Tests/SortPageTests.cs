using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.Tests;

/// <summary>Sorting the list by its headings, in the order of the app's language.</summary>
public sealed class SortPageTests : IDisposable
{
    readonly FakeVaultSource _vault = new();
    readonly AppModel _app;
    PageHost? _opened;

    public SortPageTests()
    {
        // In Vietnamese "đ" is a letter after "d" and "â" one after "a"; "an" stays before "Bình" whatever its case.
        Add("Đan", "dung", "alpha.keep.example", "Du lịch", new(2026, 2, 5), favorite: true);
        Add("Dũng", "Đào", "charlie.example", "Cơ quan", new(2025, 11, 30), favorite: true);
        Add("an", "zoe", "delta.keep.example", "Đồ dùng", new(2026, 1, 2), favorite: true);
        Add("Bình", "amy", "bravo.keep.example", "du lịch", new(2026, 3, 10));
        Add("Ân", "Bob", "echo.example", null, new(2025, 12, 15));
        _app = new AppModel(new AppServices
        {
            Time = new FixedTimeProvider(),
            DemoSources = [_vault],
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("vi-VN"),
        });
        _app.Start();
    }

    PageHost _page => _opened ??= new PageHost(_app);

    public void Dispose() => _page.Dispose();

    void Add(string name, string user, string host, string? folder, DateOnly changed, bool favorite = false) =>
        _vault.Add(new VaultItem
        {
            Id = name,
            AccountId = _vault.Account.Id,
            Name = name,
            Username = user,
            Host = host,
            FolderName = folder,
            Favorite = favorite,
            Revised = new DateTimeOffset(changed, new TimeOnly(12, 0), TimeSpan.Zero),
        });

    static readonly string[] ByName = ["an", "Ân", "Bình", "Dũng", "Đan"];

    // Equal folders, whatever their case, stay in the order of the names, up and down.
    static readonly string[] ByFolder = ["Ân", "Dũng", "Bình", "Đan", "an"];
    static readonly string[] ByFolderDown = ["an", "Bình", "Đan", "Dũng", "Ân"];

    [Fact]
    public void Every_heading_sorts_up_and_down_in_the_order_of_the_language()
    {
        var text = _app.Text;
        Assert.Equal(ByName, Shown());

        Check(text.ColumnName, ByName, [.. ByName.Reverse()]);
        Check(text.ColumnUserName, ["Bình", "Ân", "Đan", "Dũng", "an"], ["an", "Dũng", "Đan", "Ân", "Bình"]);
        Check(text.ColumnWebsite, ["Đan", "Bình", "Dũng", "an", "Ân"], ["Ân", "an", "Dũng", "Bình", "Đan"]);
        Check(text.ColumnFolder, ByFolder, ByFolderDown);

        void Check(string heading, string[] up, string[] down)
        {
            Sort(heading);
            Assert.Equal(up, Shown());
            Sort(heading);
            Assert.Equal(down, Shown());
            Sort(heading);
            Assert.Equal(ByName, Shown());
        }
    }

    [Fact]
    public void Changed_sorts_by_date_and_not_by_its_text()
    {
        // As text, 02/01/2026 would come first and 30/11/2025 last.
        string[] up = ["Dũng", "Ân", "an", "Đan", "Bình"];

        Sort(_app.Text.ColumnChanged);
        Assert.Equal(up, Shown());

        Sort(_app.Text.ColumnChanged);
        Assert.Equal([.. up.Reverse()], Shown());
    }

    [Fact]
    public void The_order_and_the_selection_stay_after_a_search_another_list_and_a_sync()
    {
        Sort(_app.Text.ColumnFolder);
        Sort(_app.Text.ColumnFolder);
        _page.Select("Đan");

        _page.Type("vault-search", "keep");
        Assert.Equal(["an", "Bình", "Đan"], Shown());
        AssertSelected("Đan");
        _page.Window.TypeKey(PhysicalKey.Escape, KeyModifiers.None);
        _page.Settle();
        Assert.Equal(ByFolderDown, Shown());

        Choose(_app.Text.Favorites);
        Assert.Equal(["an", "Đan", "Dũng"], Shown());
        AssertSelected("Đan");
        Choose(_app.Text.AllItems);
        Assert.Equal(ByFolderDown, Shown());
        AssertSelected("Đan");

        // A sync gives new objects; one of them now has another folder.
        for (var i = 0; i < _vault.Entries.Count; i++)
        {
            var item = _vault.Entries[i];
            _vault.Entries[i] = item with { FolderName = item.Name == "Ân" ? "Vườn" : item.FolderName };
        }

        _vault.Change();
        _page.Settle();

        Assert.Equal(["Ân", "an", "Bình", "Đan", "Dũng"], Shown());
        AssertSelected("Đan");

        void Choose(string entry) =>
            _page.Click(_page.Entry(entry));
    }

    [Fact]
    public void Combining_search_and_filters_keeps_the_sort_and_drops_a_hidden_selection()
    {
        Sort(_app.Text.ColumnWebsite);
        Sort(_app.Text.ColumnWebsite);
        _page.Select("Bình");
        _page.Type("vault-search", "keep type:login is:favorite ");
        Assert.Equal(["an", "Đan"], Shown());
        Assert.False(_page.Has("record-name"));
        Assert.DoesNotContain(_page.Rows(), row => row.GetAttribute("data-selected") == "true");

        _page.Click("clear-filters");
        Assert.Equal(["an", "Bình", "Đan"], Shown());
        _page.Click("clear-search");
        Assert.Equal(["Ân", "an", "Dũng", "Bình", "Đan"], Shown());
        Assert.False(_page.Has("record-name"));
    }

    [Fact]
    public void Every_name_has_the_whole_cell_so_that_a_row_used_again_cuts_none()
    {
        Sort(_app.Text.ColumnWebsite);

        var widths = _page.Rows()
            .Select(row => PageHost.Descendants(row).First(e => e.HasClass("name")).GetBoundingClientRect().Width);
        Assert.Single(widths.Distinct());
    }

    [Fact]
    public void A_column_that_is_left_out_no_longer_sorts_the_list()
    {
        Sort(_app.Text.ColumnFolder);
        Assert.Equal(ByFolder, Shown());

        Resize(1000);
        Assert.Equal(ByName, Shown());

        Resize(1240);
        Assert.Equal(ByName, Shown());
        Assert.Equal(_app.Text.ColumnFolder, Heading(_app.Text.ColumnFolder).TextContent);
        Assert.Null(Heading(_app.Text.ColumnFolder).GetAttribute("data-sorted"));

        void Resize(int width)
        {
            _page.Window.Resize(new Size(width, 820), 1.0);
            _page.Settle();
        }
    }

    Element Heading(string title) =>
        _page.All().Single(e => e.HasClass("aw-datagrid-column-header")
            && e.Children.OfType<Element>().First().TextContent == title);

    void Sort(string title) => _page.Click(Heading(title));

    // The rows as they stand on the screen: the grid reuses them in another order.
    string[] Shown() =>
        [.. _page.Rows().OrderBy(row => row.GetBoundingClientRect().Y)
            .Select(row => PageHost.Descendants(row).First(e => e.HasClass("name")).TextContent)];

    void AssertSelected(string name)
    {
        Assert.Equal(name, _page.ById("record-name").TextContent);
        var selected = _page.Rows().Single(row => row.GetAttribute("data-selected") == "true");
        Assert.StartsWith(name, selected.TextContent);
    }
}

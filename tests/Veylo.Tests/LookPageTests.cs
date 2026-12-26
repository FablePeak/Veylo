using System.Collections.Specialized;
using AwAUI;
using AwAUI.Controls.DataGrid;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.State;
using Veylo.Vault;
using Veylo.ViewModels;
using Veylo.Views;

namespace Veylo.Tests;

/// <summary>
/// The controls of the look: icon buttons, the More menu, the Settings navigation, the type icons, the columns of a narrow
/// list, long headings and the shape of the pointer.
/// </summary>
public sealed class LookPageTests : IDisposable
{
    readonly FakeVaultSource _vault = new();
    readonly AppModel _app;
    PageHost? _opened;

    public LookPageTests()
    {
        _vault.Add("Mail", "1", "mail-secret");
        _vault.Add(_vault.Add("Visa", "2") with { Id = "3", Name = "Travel card", Kind = ItemKind.Card });
        _app = new AppModel(new AppServices
        {
            Time = new FixedTimeProvider(),
            DemoSources = [_vault],
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
        });
        _app.Start();
    }

    PageHost _page => _opened ??= new PageHost(_app);

    public void Dispose() => _page.Dispose();

    [Fact]
    public void The_More_menu_runs_its_commands()
    {
        _page.Select("Mail");

        _page.Choose("more-actions", _app.Text.Clone);
        Assert.True(_page.Has("editor"));
        _page.Click("editor-cancel");

        _page.Choose("more-actions", _app.Text.MoveToTrash);
        Assert.True(_page.Has("dialog"));
        Assert.True(_page.ById("dialog-ok").HasClass("danger-fill"));
        _page.Click("dialog-cancel");

        _page.Choose("more-actions", _app.Text.Archive);
        Assert.DoesNotContain("Mail", _page.RowNames());
    }

    [Fact]
    public void Every_icon_button_has_a_name()
    {
        List<string> nameless = [];
        var seen = 0;
        void Check(string where)
        {
            foreach (var button in _page.All().Where(element => element.HasClass("icon-button")))
            {
                seen++;
                if (string.IsNullOrWhiteSpace(button.GetAttribute("aria-label"))) nameless.Add($"{where}: {button.Id}");
            }
        }

        _page.Select("Mail");
        Check("record");
        _page.OpenSettings(SettingsSection.Shortcuts);
        Check("shortcuts");

        Assert.Empty(nameless);
        Assert.True(seen > 8, $"only {seen} icon buttons were looked at");
    }

    [Fact]
    public void The_Settings_navigation_shows_one_page_and_marks_it()
    {
        _page.OpenSettings(SettingsSection.Security);

        Assert.True(_page.Has("lock-after"));
        Assert.Equal(["tab-Security"], Chosen());

        _page.Click("tab-General");

        Assert.False(_page.Has("lock-after"));
        Assert.True(_page.Has("language"));
        Assert.Equal(["tab-General"], Chosen());

        _page.Click("settings-done");

        Assert.False(_page.Has("settings-page"));
        Assert.Contains("Mail", _page.RowNames());

        string[] Chosen() =>
            [.. _page.All().Where(element => element.HasClass("nav") && element.HasClass("on")).Select(element => element.Id!)];
    }

    [Fact]
    public void Without_website_icons_a_login_has_a_letter_and_the_others_the_icon_of_their_type()
    {
        Assert.Equal("M", PageHost.Descendants(Tile("Mail")).Single().GetAttribute("data-letter"));
        Assert.Empty(Icons("Mail"));
        Assert.Equal(Veylo.Views.Icons.Document(IconName.CreditCard, false), Assert.Single(Icons("Travel card")).Document);

        Element Tile(string name) => PageHost.Descendants(_page.Cell(name)).Single(e => e.HasClass("tile"));
        IEnumerable<SvgElement> Icons(string name) => PageHost.Descendants(_page.Cell(name)).OfType<SvgElement>();
    }

    [Fact]
    public void A_narrow_list_leaves_out_the_folder_and_then_the_website_and_keeps_the_selection_and_the_order()
    {
        _vault.Entries[0] = _vault.Entries[0] with { Revised = new DateTimeOffset(2026, 3, 2, 12, 0, 0, TimeSpan.Zero) };
        _vault.Entries[1] = _vault.Entries[1] with { Revised = new DateTimeOffset(2026, 2, 2, 12, 0, 0, TimeSpan.Zero) };
        _vault.Entries[2] = _vault.Entries[2] with { Revised = new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero) };
        var text = _app.Text;
        string[] all = [text.ColumnName, text.ColumnUserName, text.ColumnWebsite, text.ColumnFolder, text.ColumnChanged];
        Assert.Equal(all, Headings());
        Assert.Equal(["Mail", "Travel card", "Visa"], Shown());
        _page.Click(Columns().Last());
        _page.Select("Mail");
        var grid = (DataGrid)_page.All().First(element => element.HasClass("aw-datagrid")).Owner!;
        var changes = 0;
        ((INotifyCollectionChanged)grid.Columns).CollectionChanged += (_, _) => changes++;

        Resize(1230);
        Resize(1220);
        Assert.Equal(0, changes);

        Resize(1000);
        Assert.Equal([text.ColumnName, text.ColumnUserName, text.ColumnWebsite, text.ColumnChanged], Headings());
        Resize(864);
        Assert.Equal([text.ColumnName, text.ColumnUserName, text.ColumnChanged], Headings());
        Assert.Equal(2, changes);
        AssertKept();

        Resize(1240);
        Assert.Equal(all, Headings());
        Assert.Equal(3, changes);
        AssertKept();

        void Resize(int width)
        {
            _page.Window.Resize(new Size(width, 820), 1.0);
            _page.Settle();
        }

        void AssertKept()
        {
            Assert.Equal(["Travel card", "Visa", "Mail"], Shown());
            Assert.Equal("Mail", _page.ById("record-name").TextContent);
            var selected = _page.Rows().Single(row => row.GetAttribute("data-selected") == "true");
            Assert.StartsWith("Mail", selected.TextContent);
        }

        Element[] Columns() => [.. _page.All().Where(element => element.HasClass("aw-datagrid-column-header"))];

        string[] Headings() => [.. Columns().Select(column => column.Children.OfType<Element>().First().TextContent)];

        // The rows as they stand on the screen: the grid reuses them in another order.
        string[] Shown() =>
            [.. _page.Rows().OrderBy(row => row.GetBoundingClientRect().Y)
                .Select(row => PageHost.Descendants(row).First(element => element.HasClass("name")).TextContent)];
    }

    [Fact]
    public void A_long_name_is_whole_in_the_tooltip_of_its_heading()
    {
        const string Long = "A made up entry with a name that is far too long for the two lines a heading has room for";
        _vault.Add(Long, "9");
        _vault.AddSend(Long, "send-1");

        _page.Select(Long);
        AssertTooltip("record-name");

        _page.Click(_page.Entry(_app.Text.Sends));
        _page.Click(_page.All().Single(e => e.Tag == "button" && e.GetAttribute("aria-label") == Long));
        AssertTooltip("send-title");

        void AssertTooltip(string id)
        {
            Assert.Equal(Long, _page.ById(id).TextContent);
            Over(_page.ById(id));
            _page.WaitFor(() => _page.All().Any(e => e.HasClass("aw-tooltip") && e.TextContent == Long));
            _page.Pointer(RawPointerEventType.Move, new Point(2, 2), PointerButtons.None, PointerButtons.None);
        }
    }

    [Fact]
    public void The_pointer_is_a_hand_over_what_a_click_acts_on()
    {
        _page.Select("Mail");

        Assert.Equal(CursorShape.Hand, Over(_page.ById("sync")));
        Assert.Equal(CursorShape.Hand, Over(PageHost.Descendants(_page.Cell("Mail")).First(e => e.HasClass("name"))));
        var folder = _page.Entry(_app.Text.Favorites);
        Assert.Equal(CursorShape.Hand, Over(folder.Children.OfType<Element>().First()));
        Assert.Equal(CursorShape.IBeam, Over(_page.ById("vault-search")));

        _page.Click(PageHost.Descendants(_page.ById("more-actions")).First(e => e.Tag == "button"));
        Assert.Equal(CursorShape.Hand, Over(_page.All().First(e => e.Role == Role.MenuItem)));
        _page.Window.TypeKey(PhysicalKey.Escape, KeyModifiers.None);
        _page.Settle();

        _page.Click(_page.Entry(_app.Text.Sends));
        _page.Click("new-send");
        Assert.True(_page.IsDisabled("send-save"));
        Assert.Equal(CursorShape.Arrow, Over(_page.ById("send-save")));
        Assert.Equal(CursorShape.IBeam, Over(_page.ById("send-name")));
    }

    /// <summary>Moves the pointer onto an element and says which shape it takes there.</summary>
    CursorShape Over(Element element)
    {
        var box = element.GetBoundingClientRect();
        var middle = new Point((float)(box.X + box.Width / 2), (float)(box.Y + box.Height / 2));
        _page.Pointer(RawPointerEventType.Move, middle, PointerButtons.None, PointerButtons.None);
        return _page.Window.Cursor;
    }
}

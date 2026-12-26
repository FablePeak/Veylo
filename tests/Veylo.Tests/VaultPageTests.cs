using Veylo.State;
using Veylo.Vault;

namespace Veylo.Tests;

public sealed class VaultPageTests : IDisposable
{
    readonly FakeVaultSource _vault = new()
    {
        Folders = [new Grouping("w", "Work"), new Grouping("ws", "Work/Servers")],
    };

    readonly AppModel _app;
    PageHost? _opened;

    public VaultPageTests()
    {
        _vault.Add("Mail", "1", "mail-secret");
        _vault.Add("Bank", "2");
        _vault.Add(_vault.Add("Server", "3") with { Id = "4", Name = "Old portal", IsDeleted = true });
        _app = new AppModel(new AppServices
        {
            Time = new FixedTimeProvider(),
            DemoSources = [_vault],
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
        });
        _app.Start();
    }

    // Opened in the test, not in the constructor: xUnit sets its own synchronization context in between.
    PageHost _page => _opened ??= new PageHost(_app);

    public void Dispose() => _page.Dispose();

    [Fact]
    public void The_list_shows_active_items_by_name()
    {
        Assert.Equal(["Bank", "Mail", "Server"], _page.RowNames());
        Assert.Contains("3 of 3 items", _page.Text);
        Assert.Contains("Select an item", _page.Text);
    }

    [Fact]
    public void Typing_in_the_search_box_filters_the_list()
    {
        _page.Type("vault-search", "ma");

        Assert.Equal(["Mail"], _page.RowNames());
    }

    [Fact]
    public void Clicking_a_cell_selects_the_item_and_reveal_shows_its_password()
    {
        _page.Select("Mail");

        Assert.Contains("Password", _page.ById("detail").TextContent);
        Assert.DoesNotContain("mail-secret", _page.Text);

        _page.Click(DetailButton("Reveal"));

        Assert.Contains("mail-secret", _page.ById("detail").TextContent);

        _page.Click(DetailButton("Hide"));

        Assert.DoesNotContain("mail-secret", _page.Text);
    }

    [Fact]
    public void Another_item_starts_masked_again()
    {
        _page.Select("Mail");
        _page.Click(DetailButton("Reveal"));
        _page.Select("Bank");
        _page.Select("Mail");

        Assert.DoesNotContain("mail-secret", _page.Text);
    }

    [Fact]
    public void A_sync_keeps_the_selected_item_by_its_id()
    {
        _page.Select("Mail");

        _vault.Entries[0] = _vault.Entries[0] with { Name = "Mail (new)" };
        _vault.Change();
        _page.Settle();

        Assert.Contains("Mail (new)", _page.ById("detail").TextContent);

        _vault.Entries.RemoveAt(0);
        _vault.Change();
        _page.Settle();

        Assert.Contains("Select an item", _page.ById("detail").TextContent);
    }

    [Fact]
    public void A_filtered_out_item_does_not_stay_selected()
    {
        _page.Select("Mail");

        _page.Type("vault-search", "bank");

        Assert.Contains("Select an item", _page.ById("detail").TextContent);
    }

    [Fact]
    public void The_trash_is_in_the_sidebar()
    {
        _page.Click(Sidebar("Trash"));

        Assert.Equal(["Old portal"], _page.RowNames());
    }

    [Fact]
    public void The_selected_row_is_marked()
    {
        _page.Select("Mail");

        var marked = _page.Rows().Where(row => row.GetAttribute("aria-selected") == "true");
        Assert.Contains("Mail", Assert.Single(marked).TextContent);
    }

    [Fact]
    public void A_row_that_was_filtered_away_is_not_marked_when_it_returns()
    {
        _page.Select("Mail");
        _page.Click(Sidebar("Favorites"));
        Assert.Empty(_page.Rows());
        _page.Click(Sidebar("All items"));

        Assert.Equal(3, _page.Rows().Length);
        Assert.DoesNotContain(_page.Rows(), row => row.GetAttribute("aria-selected") == "true");
        Assert.Contains("Select an item", _page.ById("detail").TextContent);
    }

    [Fact]
    public void A_thousand_items_draw_only_the_rows_in_view()
    {
        Assert.Equal(3, _page.RowNames().Count());
        for (var i = 0; i < 1_000; i++) _vault.Add($"Item {i:0000}", "bulk-" + i);
        _vault.Change();
        _page.Settle();

        Assert.Contains("1,003 of 1,003 items", _page.Text);
        Assert.InRange(_page.Rows().Length, 1, 60);
    }

    AwAUI.UI.Element Sidebar(string text) => _page.All().First(e => e.TextContent.Trim() == text);

    // The buttons of a field are icons: their names say what they do to which field.
    AwAUI.UI.Element DetailButton(string verb) =>
        PageHost.Descendants(_page.ById("detail")).First(e => e.GetAttribute("aria-label") == verb + " Password" && e.Tag == "button");
}

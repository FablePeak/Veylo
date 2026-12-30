using AwAUI.Platform;
using AwAUI.UI;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

/// <summary>The item list by keyboard: it is one stop for Tab, and the arrows move inside it.</summary>
public sealed class ListKeyboardTests : IDisposable
{
    readonly FakeVaultSource _source = new();
    readonly TemporaryFolder _folder = new();
    PageHost _page = null!;

    public ListKeyboardTests()
    {
        foreach (var name in (string[])["Alpha", "Beta", "Gamma"])
        {
            _source.Add(new VaultItem
            {
                Id = name,
                AccountId = _source.Account.Id,
                Name = name,
                Username = "alex",
                Password = "a long made-up password 1!",
            });
        }
    }

    AppModel Model() => new(new AppServices
    {
        DemoSources = [_source],
        Time = new ManualTime(),
        Settings = new SettingsStore(_folder.Path, new FakeProtector()),
        SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
    });

    public void Dispose()
    {
        _page.Dispose();
        _folder.Dispose();
    }

    void OpenWithAlphaSelected()
    {
        var app = Model();
        app.Start();
        _page = new PageHost(app);
        _page.Select("Alpha");
        Assert.True(InList(Focused));
    }

    Element Focused => _page.All().Single(e => e.IsFocused);

    string SelectedName => PageHost.Descendants(_page.Rows().Single(row => row.GetAttribute("aria-selected") == "true"))
        .First(e => e.HasClass("aw-datagrid-cell")).TextContent.Trim();

    static bool InList(Element element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (e.HasClass("grid-area")) return true;
        }

        return false;
    }

    void Press(PhysicalKey key, KeyModifiers modifiers = KeyModifiers.None)
    {
        _page.Window.TypeKey(key, modifiers);
        _page.Settle();
    }

    [Fact]
    public void Tab_leaves_the_list_for_the_details()
    {
        OpenWithAlphaSelected();

        Press(PhysicalKey.Tab);

        Assert.False(InList(Focused));
        Assert.Equal("Alpha", SelectedName);
    }

    [Fact]
    public void Shift_and_Tab_leave_the_list_backwards_and_Tab_comes_back()
    {
        OpenWithAlphaSelected();

        Press(PhysicalKey.Tab, KeyModifiers.Shift);
        Assert.False(InList(Focused));

        Press(PhysicalKey.Tab);
        Assert.True(InList(Focused));
        Assert.Equal("Alpha", SelectedName);
    }

    [Fact]
    public void The_arrows_still_move_inside_the_list()
    {
        OpenWithAlphaSelected();

        Press(PhysicalKey.ArrowDown);

        Assert.True(InList(Focused));
        Assert.Equal("Beta", SelectedName);
    }

    [Fact]
    public void A_screen_reader_is_told_which_row_the_arrows_went_to()
    {
        OpenWithAlphaSelected();
        Assert.Equal("Alpha, alex", ActiveRow.GetAttribute("aria-label"));

        Press(PhysicalKey.ArrowDown);
        Assert.Equal("Beta, alex", ActiveRow.GetAttribute("aria-label"));
    }

    /// <summary>The row that the focused list names as its active one.</summary>
    Element ActiveRow
    {
        get
        {
            var id = Assert.IsType<string>(_page.All().Single(e => e.HasClass("aw-datagrid")).GetAttribute("aria-activedescendant"));
            return _page.Rows().Single(row => row.Id == id);
        }
    }
}

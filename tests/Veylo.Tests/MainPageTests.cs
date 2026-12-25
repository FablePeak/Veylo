using AwAUI;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.Text.Testing;
using AwAUI.Themes.Fluent;
using AwAUI.UI;
using Veylo.ViewModels;

namespace Veylo.Tests;

/// <summary>Drives the real page through pointer and text input in a window with no screen.</summary>
public sealed class MainPageTests : IDisposable
{
    readonly FakeVaultSource _source = new();
    readonly VaultViewModel _vm;
    readonly HeadlessPlatform _platform = new();
    readonly HeadlessWindow _window;
    readonly UIHost _host;

    public MainPageTests()
    {
        _vm = new VaultViewModel(_source, new FixedTimeProvider());
        _window = (HeadlessWindow)_platform.CreateWindow(new WindowOptions { Size = new Size(1240, 820) });
        _host = new UIHost(_window, new SoftwareRenderBackend(), new TestTextEngine(), _platform.Dispatcher);
        _host.UseFluentTheme();
        _host.Mount(new MainPage { ViewModel = _vm });
        Settle();
    }

    public void Dispose()
    {
        _host.Dispose();
        _vm.Dispose();
    }

    [Fact]
    public void Loads_on_mount_and_shows_every_row()
    {
        Assert.Equal(["Mail", "Bank", "Payroll", "Forum", "VPN"], RowTitles());
        Assert.Contains("5 of 5 entries · 3 with issues", _host.Root.RootElement.TextContent);
    }

    [Fact]
    public void Typing_in_the_search_box_filters_the_grid()
    {
        ById("vault-search").Focus();
        _window.TypeText("alex");
        Settle();

        Assert.Equal("alex", _vm.SearchText);
        Assert.Equal(["Mail", "Payroll"], RowTitles());

        Click(ById("vault-clear"));

        Assert.Equal(5, RowTitles().Length);
    }

    [Fact]
    public void The_issues_check_box_filters_the_grid()
    {
        Click(ById("vault-issues-only"));

        Assert.True(_vm.IssuesOnly);
        Assert.Equal(["Bank", "Payroll", "Forum"], RowTitles());
    }

    [Fact]
    public void Selecting_a_row_enables_the_button_that_runs_the_command()
    {
        Assert.True(ById("vault-rotate").IsDisabled);

        Click(Descendants(Row("Payroll")).First(e => e.HasClass("aw-datagrid-cell")));

        Assert.Equal(3, _vm.SelectedEntry?.Id);
        Assert.False(ById("vault-rotate").IsDisabled);
        Assert.Contains("Selected: Payroll", _host.Root.RootElement.TextContent);

        Click(ById("vault-rotate"));

        Assert.Equal(3, Assert.Single(_source.Saved).Id);
        Assert.Contains("2026-06-15", Row("Payroll").TextContent);
    }

    [Fact]
    public void The_reload_button_picks_up_new_entries()
    {
        _source.Entries.Add(_source.Entries[0] with { Id = 6, Title = "Wiki" });

        Click(ById("vault-reload"));

        Assert.Equal(6, RowTitles().Length);
    }

    [Fact]
    public void Clicking_a_typed_column_header_sorts_by_its_value()
    {
        var header = All().First(e => e.HasClass("aw-datagrid-column-header") && e.TextContent.StartsWith("Age"));

        Click(header);

        // Ages are 10, 20, 500, 30, 40 days: numeric order, not text order.
        Assert.Equal(["Mail", "Bank", "Forum", "VPN", "Payroll"], RowTitles());
    }

    void Settle()
    {
        _platform.RunFrame();
        _host.Root.RunUntilIdle();
        _platform.RunFrame();
    }

    void Click(Element element)
    {
        _host.Root.Input.Click(element);
        Settle();
    }

    IEnumerable<Element> All() => Descendants(_host.Root.RootElement);

    static IEnumerable<Element> Descendants(Element element) =>
        element.Children.SelectMany(child => Descendants(child).Prepend(child));

    Element ById(string id) => All().Single(e => e.Id == id);

    Element[] Rows() => [.. All().Where(e => e.HasClass("aw-datagrid-row"))];

    string[] RowTitles() =>
        [.. Rows().Select(row => Descendants(row).First(e => e.HasClass("aw-datagrid-cell")).TextContent)];

    Element Row(string title) =>
        Rows().Single(row => Descendants(row).First(e => e.HasClass("aw-datagrid-cell")).TextContent == title);
}

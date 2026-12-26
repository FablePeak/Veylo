using AwAUI.UI;
using Veylo.State;
using Veylo.Vault;
using Veylo.ViewModels;
using Veylo.Views;

namespace Veylo.Tests;

/// <summary>The controls of the look: icon buttons, the More menu, the Settings navigation and the type icons.</summary>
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
    public void Without_website_icons_the_name_shows_the_type_of_the_item()
    {
        Assert.Equal(Veylo.Views.Icons.Document(IconName.KeyRound, false), Icon("Mail"));
        Assert.Equal(Veylo.Views.Icons.Document(IconName.CreditCard, false), Icon("Travel card"));

        object Icon(string name) => PageHost.Descendants(_page.Cell(name)).OfType<SvgElement>().Single().Document!;
    }
}

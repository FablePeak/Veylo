using System.ComponentModel;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.ViewModels;

namespace Veylo.Tests;

/// <summary>What the list works out again when a vault says that something changed, and what it leaves alone.</summary>
public sealed class VaultReloadTests : IDisposable
{
    readonly ManualTime _time = new();
    readonly FakeVaultSource _source = new();
    readonly FakeVaultSource _other = new("two", "sam@example.com");
    readonly AppModel _app;
    readonly VaultViewModel _vault;
    int _resets;

    public VaultReloadTests()
    {
        _source.Add("Shop", "1");
        _source.Add("Mail", "2");
        _source.Folders = [new Grouping("a", "Work") { AccountId = _source.Account.Id }];
        _other.Add("Bank", "3");

        _app = new AppModel(new AppServices { Time = _time, DemoSources = [_source, _other] });
        _app.Start();
        _app.SetLanguage("en");
        _vault = new VaultViewModel(_app);
        _vault.View.CollectionChanged += (_, _) => _resets++;
    }

    public void Dispose()
    {
        _vault.Dispose();
        _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    string Names => string.Join(", ", _vault.View.Cast<VaultItem>().Select(item => item.Name));

    [Fact]
    public void A_sync_that_finds_nothing_new_leaves_the_list_alone_and_shows_its_state()
    {
        _vault.Selected = _vault.Find(_source.Account.Id, "2");
        var (selection, sidebar, report, revision) =
            (_vault.Selection, _vault.Sidebar(_app.Text), _vault.Report, _vault.Revision);
        List<string?> raised = [];
        ((INotifyPropertyChanged)_vault).PropertyChanged += (_, args) => raised.Add(args.PropertyName);

        _source.Change();
        _other.Change();

        Assert.Equal(0, _resets);
        Assert.Same(selection, _vault.Selection);
        Assert.Same(sidebar, _vault.Sidebar(_app.Text));
        Assert.Same(report, _vault.Report);
        Assert.Equal(revision + 2, _vault.Revision);
        Assert.Equal([nameof(_vault.Revision), nameof(_vault.Revision)], raised);
    }

    [Theory]
    [InlineData("added", "Bank, Cloud, Mail, Shop")]
    [InlineData("changed", "Bank, Post, Shop")]
    [InlineData("removed", "Bank, Shop")]
    [InlineData("swapped", "Bank, Cloud, Shop")]
    public void A_sync_that_finds_another_item_makes_the_list_again(string change, string names)
    {
        Assert.Equal("Bank, Mail, Shop", Names);
        switch (change)
        {
            case "added":
                _source.Add("Cloud", "4");
                break;
            case "changed":
                _source.Entries[1] = _source.Entries[1] with { Name = "Post" };
                break;
            case "removed":
                _source.Entries.RemoveAt(1);
                break;
            case "swapped":
                _source.Entries.RemoveAt(1);
                _source.Add("Cloud", "4");
                break;
        }

        _source.Change();

        Assert.Equal(names, Names);
        Assert.Equal(1, _resets);
        Assert.Equal(_vault.View.Count, _vault.CountOf(new VaultFilter.AllItems()));
    }

    [Fact]
    public void Folders_and_organizations_that_changed_show_in_the_sidebar()
    {
        Assert.Equal(["Work"], _vault.FolderNames);

        _source.Folders = [_source.Folders[0] with { Name = "Job" }];
        _source.Change();
        Assert.Equal(["Job"], _vault.FolderNames);
        Assert.DoesNotContain(_vault.Sidebar(_app.Text), entry => entry.Key is "collections");

        _other.Organizations = [new Grouping("org", "Family")];
        _other.Change();
        var collections = Assert.Single(_vault.Sidebar(_app.Text), entry => entry.Key is "collections");
        Assert.Equal("Family", Assert.Single(collections.Children!).Header);
    }

    [Fact]
    public void Watchtower_looks_again_on_another_day_because_passwords_grow_old_on_their_own()
    {
        _source.Entries[0] = _source.Entries[0] with
        {
            Password = "made-up password",
            PasswordRevised = _time.GetUtcNow().AddYears(-Watchtower.OldPasswordYears).AddHours(2),
        };
        _source.Change();
        var report = _vault.Report;
        Assert.Empty(report.Items(WatchtowerIssue.OldPassword));

        _time.AdjustWallClock(TimeSpan.FromHours(1));
        _source.Change();
        Assert.Same(report, _vault.Report);

        _time.AdjustWallClock(TimeSpan.FromDays(1));
        _source.Change();
        Assert.Equal("Shop", Assert.Single(_vault.Report.Items(WatchtowerIssue.OldPassword)).Name);
    }

    [Fact]
    public void Another_language_sorts_the_list_its_own_way_at_the_next_sync()
    {
        _source.Add("Ăn", "4");
        _source.Add("Az", "5");
        _source.Change();
        Assert.Equal("Ăn, Az, Bank, Mail, Shop", Names);

        _app.SetLanguage("vi");
        _source.Change();

        // Ă is a letter of its own there, after every word with A.
        Assert.Equal("Az, Ăn, Bank, Mail, Shop", Names);
    }

    [Fact]
    public void An_account_that_is_not_open_does_not_narrow_the_list_for_long()
    {
        _vault.AccountId = "closed";
        Assert.Equal("", Names);

        _source.Change();

        Assert.Null(_vault.AccountId);
        Assert.Equal("Bank, Mail, Shop", Names);
        Assert.Equal(3, _vault.TotalCount);
    }
}

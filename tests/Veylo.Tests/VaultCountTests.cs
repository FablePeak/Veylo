using Veylo.State;
using Veylo.Vault;
using Veylo.ViewModels;

namespace Veylo.Tests;

/// <summary>The total beside the count of the rows shown.</summary>
public sealed class VaultCountTests : IDisposable
{
    readonly FakeVaultSource _source = new();
    readonly FakeVaultSource _other = new("two", "sam@example.com");
    readonly AppModel _app;
    readonly VaultViewModel _vault;

    public VaultCountTests()
    {
        _source.Add("Mail", "1");
        _source.Add("Shop", "2");
        Add("3", "Old mail", deleted: true);
        Add("4", "Old shop", deleted: true, archived: true);
        Add("5", "Kept shop", archived: true);

        _app = new AppModel(new AppServices { Time = new FixedTimeProvider(), DemoSources = [_source, _other] });
        _app.Start();
        _vault = new VaultViewModel(_app);
    }

    public void Dispose()
    {
        _vault.Dispose();
        _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    void Add(string id, string name, bool deleted = false, bool archived = false, FakeVaultSource? to = null) =>
        (to ?? _source).Add(new VaultItem
        {
            Id = id,
            AccountId = (to ?? _source).Account.Id,
            Name = name,
            IsDeleted = deleted,
            Archived = archived ? new FixedTimeProvider().GetUtcNow() : null,
        });

    (int Shown, int Total) Count => (_vault.View.Count, _vault.TotalCount);

    [Fact]
    public void Reload_refreshes_the_search_once_and_drops_a_selection_that_no_longer_matches()
    {
        _vault.SearchText = "mail";
        _vault.Selected = _vault.Find(_source.Account.Id, "1");
        Assert.Equal((1, 2), Count);
        var changes = 0;
        _vault.View.CollectionChanged += (_, _) => changes++;
        _source.Entries[0] = _source.Entries[0] with { Name = "Bank", Username = "alex" };
        _source.Add("Mailbox", "6");
        _source.Change();

        Assert.Equal(1, changes);
        Assert.Equal((1, 3), Count);
        Assert.Null(_vault.Selected);
        Assert.Equal("Mailbox", Assert.Single(_vault.View.Cast<VaultItem>()).Name);
    }

    [Fact]
    public void Folder_suggestions_follow_the_account_and_changes_to_its_folders()
    {
        _source.Folders = [new Grouping("a", "Work") { AccountId = _source.Account.Id }];
        _other.Folders = [new Grouping("b", "Home") { AccountId = _other.Account.Id }];
        _source.Change();
        _vault.SearchText = "folder:";
        Assert.Equal(2, _vault.Suggestions.Count);
        _vault.AccountId = _other.Account.Id;
        Assert.Equal(new SearchToken.Folder("Home"), Assert.Single(_vault.Suggestions));
        _other.Folders = [];
        _other.Change();
        Assert.Empty(_vault.Suggestions);
    }

    [Fact]
    public void All_items_counts_what_is_neither_archived_nor_in_the_trash() => Assert.Equal((2, 2), Count);

    [Fact]
    public void The_trash_counts_every_deleted_item()
    {
        _vault.Filter = new VaultFilter.Trash();

        Assert.Equal((2, 2), Count);
    }

    [Fact]
    public void The_archive_counts_the_archived_items_that_are_not_deleted()
    {
        _vault.Filter = new VaultFilter.Archive();

        Assert.Equal((1, 1), Count);
    }

    [Fact]
    public void A_search_in_the_trash_narrows_what_is_shown_and_not_the_total()
    {
        _vault.Filter = new VaultFilter.Trash();
        _vault.SearchText = "shop";

        Assert.Equal((1, 2), Count);
    }

    [Theory]
    [InlineData("all", 2, 3)]
    [InlineData("trash", 2, 3)]
    [InlineData("archive", 1, 2)]
    public void A_chosen_account_counts_only_its_own_items(string list, int first, int both)
    {
        Add("6", "Other mail", to: _other);
        Add("7", "Other old", deleted: true, to: _other);
        Add("8", "Other kept", archived: true, to: _other);
        _other.Change();
        _vault.Filter = list switch
        {
            "trash" => new VaultFilter.Trash(),
            "archive" => new VaultFilter.Archive(),
            _ => new VaultFilter.AllItems(),
        };
        Assert.Equal((both, both), Count);

        _vault.AccountId = _source.Account.Id;

        Assert.Equal((first, first), Count);

        _vault.AccountId = _other.Account.Id;

        Assert.Equal((1, 1), Count);
    }

    [Fact]
    public void A_vault_put_on_in_the_search_narrows_what_is_shown_and_not_the_total()
    {
        _source.Add(new VaultItem { Id = "6", AccountId = _source.Account.Id, Name = "Shared", OrganizationId = "org" });
        _source.Change();

        _app.SetFilters(_app.Filters, "org");

        Assert.Equal((1, 3), Count);
    }
}

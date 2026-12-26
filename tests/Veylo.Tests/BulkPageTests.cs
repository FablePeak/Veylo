using AwAUI.UI;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.Tests;

/// <summary>Commands on several items at once. In every test part of the command fails and the rest goes through.</summary>
public sealed class BulkPageTests : IDisposable
{
    const string Refused = "You can't change this here.";

    readonly FakeVaultSource _one = new("one", "alex@example.com");
    readonly FakeVaultSource _two = new("two", "sam@example.com");
    PageHost? _page;

    public void Dispose() => _page?.Dispose();

    PageHost Page()
    {
        var app = new AppModel(new AppServices { DemoSources = [_one, _two], Time = new FixedTimeProvider() });
        app.Start();
        return _page = new PageHost(app);
    }

    static VaultItem Item(
        FakeVaultSource source, string name, bool deleted = false, bool archived = false) => source.Add(new VaultItem
        {
            Id = name.ToLowerInvariant(),
            AccountId = source.Account.Id,
            Kind = ItemKind.Login,
            Name = name,
            IsDeleted = deleted,
            Archived = archived ? DateTimeOffset.UnixEpoch : null,
        });

    static Element TreeItem(PageHost page, string text) =>
        page.All().First(e => e.Role == Role.TreeItem && e.TextContent.Trim() == text);

    void TheSecondAccountRefuses() =>
        _two.WriteFailure = new Sessions.SessionException(Sessions.SessionError.NotAllowed);

    [Fact]
    public void Moving_to_trash_keeps_going_past_an_account_that_fails()
    {
        Item(_one, "Alpha");
        Item(_one, "Bravo");
        Item(_two, "Charlie");
        var page = Page();
        page.Select("Alpha", "Bravo", "Charlie");
        TheSecondAccountRefuses();

        page.Click("bulk-trash");
        page.Click("dialog-ok");

        Assert.Equal(["trash alpha,bravo"], _one.Calls);
        Assert.Equal(["Charlie"], page.RowNames());
        Assert.Contains("1 item couldn't be changed: " + Refused, page.Text);
        Assert.Contains("Moved 2 items to Trash", page.Text);

        page.Click("undo");
        Assert.Equal(["trash alpha,bravo", "restore alpha,bravo"], _one.Calls);
        Assert.Equal(["Alpha", "Bravo", "Charlie"], page.RowNames());
    }

    [Fact]
    public void Restoring_keeps_going_past_an_account_that_fails()
    {
        Item(_one, "Alpha", deleted: true);
        Item(_two, "Bravo", deleted: true);
        var page = Page();
        page.Click(TreeItem(page, "Trash"));
        page.Select("Alpha", "Bravo");
        TheSecondAccountRefuses();

        page.Click("bulk-restore");

        Assert.Equal(["restore alpha"], _one.Calls);
        Assert.Equal(["Bravo"], page.RowNames());
        Assert.Contains("1 item couldn't be changed", page.Text);
        Assert.Contains("Restored 1 item", page.Text);
    }

    [Fact]
    public void Deleting_forever_asks_first_and_keeps_going_past_an_account_that_fails()
    {
        Item(_one, "Alpha", deleted: true);
        Item(_two, "Bravo", deleted: true);
        var page = Page();
        page.Click(TreeItem(page, "Trash"));
        page.Select("Alpha", "Bravo");
        TheSecondAccountRefuses();

        page.Click("bulk-delete");
        Assert.Contains("Delete 2 items forever?", page.Text);
        Assert.Empty(_one.Calls);
        page.Click("dialog-ok");

        Assert.Equal(["delete alpha"], _one.Calls);
        Assert.Equal(["Bravo"], page.RowNames());
        Assert.Contains("Deleted 1 item permanently", page.Text);
        Assert.Contains("1 item couldn't be changed", page.Text);
    }

    [Fact]
    public void Archiving_keeps_going_past_an_account_that_fails_and_undo_brings_back_what_moved()
    {
        Item(_one, "Alpha");
        Item(_two, "Bravo");
        var page = Page();
        page.Select("Alpha", "Bravo");
        _two.WriteFailure = new ApiException(new ApiError.Http(404, null));

        page.Click("bulk-archive");

        Assert.Equal(["archive alpha"], _one.Calls);
        Assert.Contains("This server doesn't support archiving yet.", page.Text);
        Assert.Equal(["Bravo"], page.RowNames());
        page.Click("undo");
        Assert.Equal(["archive alpha", "unarchive alpha"], _one.Calls);
    }

    [Fact]
    public void Unarchiving_goes_item_by_item_past_one_that_fails()
    {
        Item(_one, "Alpha", archived: true);
        Item(_one, "Bravo", archived: true);
        _one.FailingIds.Add("alpha");
        var page = Page();
        page.Click(TreeItem(page, "Archive"));
        page.Select("Alpha", "Bravo");

        page.Click("bulk-unarchive");

        Assert.Equal(["unarchive bravo"], _one.Calls);
        Assert.Equal(["Alpha"], page.RowNames());
        Assert.Contains("1 item couldn't be changed: " + Refused, page.Text);
        Assert.Contains("Moved 1 item out of the archive", page.Text);
    }

    [Fact]
    public void Moving_to_a_folder_keeps_going_past_an_account_that_fails_and_undo_puts_them_back()
    {
        _one.Folders = [new Grouping("work-one", "Work") { AccountId = "one" }];
        _two.Folders = [new Grouping("work-two", "Work") { AccountId = "two" }];
        Item(_one, "Alpha");
        Item(_two, "Bravo");
        var page = Page();
        page.Select("Alpha", "Bravo");
        TheSecondAccountRefuses();

        page.Choose("bulk-move", "Work");

        Assert.Equal(["move work-one alpha"], _one.Calls);
        Assert.Contains("1 item couldn't be changed", page.Text);
        Assert.Contains("Moved 1 item", page.Text);
        page.Click("undo");
        Assert.Equal(["move work-one alpha", "move none alpha"], _one.Calls);
    }

    [Fact]
    public void Moving_into_an_organization_goes_item_by_item_past_one_that_fails()
    {
        _one.Organizations =
        [
            new Grouping("org", "Example Ltd")
            {
                AccountId = "one",
                Children = [new Grouping("shared", "Shared") { AccountId = "one", CanWrite = true }],
            },
        ];
        Item(_one, "Alpha");
        Item(_one, "Bravo");
        _one.FailingIds.Add("alpha");
        var page = Page();
        page.Select("Alpha", "Bravo");

        page.Click("bulk-share");
        Assert.Contains("Moving is one way", page.Text);
        page.Click("dialog-ok");

        Assert.Equal(["share bravo org shared"], _one.Calls);
        Assert.Contains("1 item couldn't be changed: " + Refused, page.Text);
        Assert.Contains("Moved 1 item to Example Ltd", page.Text);
    }

    [Fact]
    public void Undo_that_fails_says_so()
    {
        Item(_one, "Alpha");
        Item(_one, "Bravo");
        var page = Page();
        page.Select("Alpha", "Bravo");
        page.Click("bulk-trash");
        page.Click("dialog-ok");
        _one.WriteFailure = new ApiException(new ApiError.Http(500, null));

        page.Click("undo");

        Assert.Contains("2 items couldn't be changed", page.Text);
        Assert.Empty(page.RowNames());
    }

    [Fact]
    public void Clearing_the_selection_brings_the_detail_back()
    {
        Item(_one, "Alpha");
        Item(_one, "Bravo");
        Item(_one, "Charlie");
        var page = Page();
        page.Select("Alpha", "Bravo");
        Assert.Contains("2 selected", page.Text);
        page.Click(page.Cell("Charlie"), AwAUI.Platform.KeyModifiers.Control);
        Assert.Contains("3 selected", page.Text);

        page.Click("bulk-clear");

        Assert.False(page.Has("selection"));
        Assert.Contains("Select an item", page.Text);
        Assert.DoesNotContain(page.Rows(), row => row.GetAttribute("data-selected") == "true");
    }
}

using AwAUI.Platform;
using AwAUI.UI;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.Tests;

/// <summary>Making, changing and deleting items and folders through the page.</summary>
public sealed class EditingPageTests : IDisposable
{
    const string Conflict = "The client copy of this cipher is out of date. Resync the client and try again.";

    readonly FakeVaultSource _source = new();
    PageHost? _page;

    public void Dispose() => _page?.Dispose();

    PageHost Page()
    {
        var app = new AppModel(new AppServices { DemoSources = [_source], Time = new FixedTimeProvider() });
        app.Start();
        return _page = new PageHost(app);
    }

    VaultItem Login(string name = "Mail", string id = "mail") => _source.Add(new VaultItem
    {
        Id = id,
        AccountId = _source.Account.Id,
        Kind = ItemKind.Login,
        Name = name,
        Username = "alex",
        Password = "made-up-password",
        Uris = ["https://mail.example.com/"],
    });

    [Fact]
    public void The_editor_does_not_rate_a_watchtower_weak_password_as_fair()
    {
        var page = Page();
        page.Choose("new-item", "Login");
        page.Type("editor-password", "  sample  ");
        Assert.Contains("Weak", page.ById("editor-strength").TextContent);
        page.Type("editor-password", "longer-Example-2026");
        Assert.Contains("Very strong", page.ById("editor-strength").TextContent);
    }

    [Fact]
    public void Creating_a_login_saves_what_was_typed()
    {
        var page = Page();

        page.Choose("new-item", "Login");
        Assert.True(page.IsDisabled("editor-save"));
        page.Type("editor-name", "Forum");
        page.Type("editor-username", "alex");
        page.Type("editor-password", "made-up-forum-password");
        page.Type("editor-website-1", "https://forum.example.com/login");
        page.Click("editor-save");

        var (kind, edit, organization, _) = Assert.Single(_source.Created);
        Assert.Equal((CipherKind.Login, null), (kind, organization));
        Assert.Equal(
            new CipherEdit
            {
                Name = "Forum",
                Notes = "",
                Folder = new FolderChoice(null),
                Reprompt = false,
                Favorite = false,
                Username = "alex",
                Password = "made-up-forum-password",
                Totp = "",
                Uris = ["https://forum.example.com/login"],
                UriMatches = new Dictionary<string, UriMatch>(),
            },
            edit);
        Assert.False(page.Has("editor"));
        Assert.Contains("Item created", page.Text);
        Assert.Contains("Forum", page.RowNames());
    }

    [Theory]
    [InlineData("Card", CipherKind.Card)]
    [InlineData("Identity", CipherKind.Identity)]
    [InlineData("Secure note", CipherKind.SecureNote)]
    [InlineData("SSH key", CipherKind.SshKey)]
    [InlineData("Bank account", CipherKind.BankAccount)]
    [InlineData("Driver's license", CipherKind.DriversLicense)]
    [InlineData("Passport", CipherKind.Passport)]
    public void Every_kind_of_item_can_be_created(string entry, CipherKind kind)
    {
        var page = Page();

        page.Choose("new-item", entry);
        page.Type("editor-name", "Something");
        page.Click("editor-save");

        Assert.Equal(kind, Assert.Single(_source.Created).Kind);
    }

    [Fact]
    public void Editing_sends_only_what_changed()
    {
        Login();
        var page = Page();
        page.Select("Mail");

        page.Click("edit");
        page.Type("editor-username", ".work");
        page.Click("editor-save");

        var (id, edit) = Assert.Single(_source.Updated);
        Assert.Equal("mail", id);
        Assert.Equal(new CipherEdit { Username = "alex.work" }, edit);
        Assert.Contains("Item saved", page.Text);
    }

    [Fact]
    public void Saving_without_a_change_sends_nothing()
    {
        Login();
        var page = Page();
        page.Select("Mail");

        page.Click("edit");
        page.Click("editor-save");

        Assert.Empty(_source.Updated);
        Assert.False(page.Has("editor"));
    }

    [Fact]
    public void Cancelling_with_changes_asks_first()
    {
        Login();
        var page = Page();
        page.Select("Mail");
        page.Click("edit");
        page.Type("editor-name", " (old)");

        page.Click("editor-cancel");
        Assert.Contains("Discard your changes?", page.Text);
        page.Click("dialog-cancel");
        Assert.True(page.Has("editor"));
        Assert.False(page.Has("dialog"));

        page.Click("editor-cancel");
        page.Click("dialog-ok");
        Assert.False(page.Has("editor"));
        Assert.Empty(_source.Updated);
        Assert.Equal(["Mail"], page.RowNames());
    }

    [Fact]
    public void Cancelling_without_changes_closes_at_once()
    {
        var page = Page();
        page.Choose("new-item", "Login");

        page.Click("editor-cancel");

        Assert.False(page.Has("editor"));
        Assert.False(page.Has("dialog"));
    }

    [Fact]
    public void Deleting_moves_to_trash_first_and_then_asks_again()
    {
        Login();
        var page = Page();
        page.Select("Mail");

        page.Choose("more-actions", "Move to Trash");
        Assert.Contains("Move 1 item to Trash?", page.Text);
        page.Click("dialog-ok");
        Assert.Equal(["trash mail"], _source.Calls);
        Assert.Empty(page.RowNames());

        page.Click(page.Entry("Trash"));
        page.Select("Mail");
        page.Click("delete-forever");
        Assert.Contains("This can't be undone.", page.Text);
        Assert.Equal(["trash mail"], _source.Calls);
        page.Click("dialog-ok");

        Assert.Equal(["trash mail", "delete mail"], _source.Calls);
        Assert.Empty(_source.Entries);
    }

    [Fact]
    public void Undo_brings_a_trashed_item_back()
    {
        Login();
        var page = Page();
        page.Select("Mail");
        page.Choose("more-actions", "Move to Trash");
        page.Click("dialog-ok");

        page.Click("undo");

        Assert.Equal(["trash mail", "restore mail"], _source.Calls);
        Assert.Equal(["Mail"], page.RowNames());
    }

    [Fact]
    public void A_change_made_elsewhere_is_reported_and_never_overwritten()
    {
        Login();
        _source.WriteFailure = new ApiException(new ApiError.Http(400, Conflict));
        var page = Page();
        page.Select("Mail");
        page.Click("edit");
        page.Type("editor-name", " 2");

        page.Click("editor-save");

        Assert.Contains("changed somewhere else", page.Text);
        Assert.True(page.Has("editor"));
        Assert.Empty(_source.Updated);
        var before = _source.Refreshes;
        page.Click("editor-reload");
        Assert.Equal(before + 1, _source.Refreshes);
        Assert.False(page.Has("editor"));
    }

    [Fact]
    public void Offline_the_write_buttons_are_off_and_say_why()
    {
        Login();
        var page = Page();
        page.Select("Mail");

        _source.CanWrite = false;
        _source.Problem = Sessions.SyncProblem.Offline;
        _source.Change();
        page.Settle();

        Assert.True(page.IsDisabled("new-item"));
        Assert.True(page.IsDisabled("new-folder"));
        Assert.True(page.IsDisabled("edit"));
        Assert.True(page.IsDisabled("more-actions"));
        Assert.Contains("changes need a connection to your server", page.Text);
    }

    [Fact]
    public void A_favorite_is_toggled_from_the_detail()
    {
        Login();
        var page = Page();
        page.Select("Mail");

        page.Click("favorite");

        Assert.Equal(new CipherEdit { Favorite = true }, Assert.Single(_source.Updated).Edit);
        Assert.Contains("Added to favorites", page.Text);
    }

    [Fact]
    public void Cloning_makes_a_new_item_with_the_same_contents()
    {
        Login();
        var page = Page();
        page.Select("Mail");

        page.Choose("more-actions", "Clone");
        page.Click("editor-save");

        var edit = Assert.Single(_source.Created).Edit;
        Assert.Equal(("Mail - Clone", "alex", "made-up-password"), (edit.Name, edit.Username, edit.Password));
        Assert.Equal(["https://mail.example.com/"], edit.Uris!);
        Assert.Empty(_source.Updated);
    }

    [Fact]
    public void Folders_are_made_renamed_and_deleted()
    {
        _source.Folders = [new Grouping("w", "Work") { AccountId = "one" }, new Grouping("s", "Work/Servers") { AccountId = "one" }];
        var page = Page();

        page.Click("new-folder");
        page.Type("dialog-name", "Home");
        page.Click("dialog-ok");
        Assert.Contains("create-folder Home", _source.Calls);

        DesignPageTests.Unfold(page, "Work");
        Assert.NotNull(Folder(page, "Servers"));
        page.Click(page.Entry("Work"));
        page.Click("rename-folder");
        page.Type("dialog-name", "s");
        page.Click("dialog-ok");
        Assert.Contains("rename-folders s=Works/Servers,w=Works", _source.Calls);
        Assert.NotNull(Folder(page, "Servers")); // still open under its new name

        page.Click("delete-folder");
        Assert.Contains("Only this level is deleted", page.Text);
        page.Click("dialog-ok");
        Assert.Contains("rename-folders s=Servers", _source.Calls);
        Assert.Contains("delete-folder w", _source.Calls);
        Assert.DoesNotContain("delete-folder s", _source.Calls);
        Assert.Equal(["Home", "Servers"], _source.Folders.Select(folder => folder.Name).Order());
    }

    [Theory]
    [InlineData("new-folder", null, "dialog")]
    [InlineData("new-item", "Login", "editor")]
    public void What_opens_over_the_page_takes_no_room_in_it(string button, string? entry, string opened)
    {
        var page = Page();
        var grid = page.All().Single(e => e.HasClass("aw-datagrid"));
        var before = grid.GetBoundingClientRect();

        if (entry is null) page.Click(button);
        else page.Choose(button, entry);

        Assert.Equal(before, grid.GetBoundingClientRect());
        var top = page.ById(opened);
        while (top.Parent is { } parent) top = parent;
        var scroll = top.ScrollController;
        Assert.True(scroll is null || scroll.ContentSize == scroll.ViewportSize, "The window scrolls.");
    }

    [Fact]
    public void Dragging_rows_onto_a_folder_moves_all_that_are_selected()
    {
        _source.Folders = [new Grouping("w", "Work") { AccountId = "one" }];
        Login("Mail", "mail");
        Login("Shop", "shop");
        var page = Page();
        page.Select("Mail", "Shop");

        page.Drag(page.Cell("Mail"), Folder(page, "Work"));

        Assert.Contains("2 selected", page.ById("drag-ghost").TextContent);
        Assert.Equal("Work", Marked(page));
        Assert.Empty(_source.Calls);

        page.LetGo(Folder(page, "Work"));

        Assert.Equal(["move w mail,shop"], _source.Calls);
        Assert.Contains("Moved 2 items", page.Text);
        Assert.False(page.Has("drag-ghost"));
        Assert.Null(Marked(page));
    }

    static Element Folder(PageHost page, string name) =>
        page.All().Single(e => e.HasClass("drop-row") && e.TextContent.StartsWith(name, StringComparison.Ordinal));

    /// <summary>The folder that shows it would take the rows.</summary>
    static string? Marked(PageHost page) =>
        page.All().SingleOrDefault(e => e.HasClass("over"))?.TextContent.TrimEnd('0', '1', ' ');

    [Fact]
    public void The_mark_and_the_name_follow_the_pointer_and_Escape_ends_the_drag()
    {
        _source.Folders = [new Grouping("w", "Work") { AccountId = "one" }, new Grouping("h", "Home") { AccountId = "one" }];
        Login("Mail", "mail");
        Login("Shop", "shop");
        var page = Page();

        page.Drag(page.Cell("Mail"), Folder(page, "Work"));
        Assert.Contains("Mail", page.ById("drag-ghost").TextContent);
        Assert.Equal("Work", Marked(page));
        var before = page.ById("drag-ghost").VisualOverride;
        page.MoveTo(Folder(page, "Home"));
        Assert.Equal("Home", Marked(page));
        Assert.NotEqual(before.TranslateY, page.ById("drag-ghost").VisualOverride.TranslateY);
        page.MoveTo(page.Cell("Shop"));
        Assert.Null(Marked(page));

        page.MoveTo(Folder(page, "Home"));
        page.Window.TypeKey(PhysicalKey.Escape);
        page.Settle();
        Assert.False(page.Has("drag-ghost"));
        Assert.Null(Marked(page));
        page.LetGo(Folder(page, "Home"));
        Assert.Empty(_source.Calls);
    }

    [Fact]
    public void The_pressed_row_is_dragged_and_not_another_one_that_is_selected()
    {
        _source.Folders = [new Grouping("w", "Work") { AccountId = "one" }];
        Login("Mail", "mail");
        Login("Shop", "shop");
        var page = Page();
        page.Select("Mail");

        page.Drag(page.Cell("Shop"), Folder(page, "Work"));
        Assert.Contains("Shop", page.ById("drag-ghost").TextContent);
        page.LetGo(Folder(page, "Work"));

        Assert.Equal(["move w shop"], _source.Calls);
    }

    [Fact]
    public void Rows_let_go_beside_the_folders_stay_where_they_are()
    {
        _source.Folders = [new Grouping("w", "Work") { AccountId = "one" }];
        Login("Mail", "mail");
        Login("Shop", "shop");
        var page = Page();

        page.Drag(page.Cell("Mail"), page.Cell("Shop"));
        Assert.True(page.Has("drag-ghost"));
        page.LetGo(page.Cell("Shop"));

        Assert.False(page.Has("drag-ghost"));
        Assert.Empty(_source.Calls);
    }

    [Fact]
    public void The_head_of_the_list_does_not_drag_the_selected_row()
    {
        _source.Folders = [new Grouping("w", "Work") { AccountId = "one" }];
        Login("Mail", "mail");
        var page = Page();
        page.Select("Mail");

        page.Drag(page.All().First(e => e.HasClass("aw-datagrid-column-header")), Folder(page, "Work"));

        Assert.False(page.Has("drag-ghost"));
        page.LetGo(Folder(page, "Work"));
        Assert.Empty(_source.Calls);
    }
}

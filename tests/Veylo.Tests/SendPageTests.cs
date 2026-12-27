using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.Tests;

/// <summary>Sends, and sharing an item by link, through the real page.</summary>
public sealed class SendPageTests : IDisposable
{
    const string Master = "made-up master password";

    readonly FakeVaultSource _source = new();
    readonly FakeClipboard _clipboard = new();
    PageHost? _page;

    static readonly DateTimeOffset Now = new FixedTimeProvider().GetUtcNow();

    public void Dispose() => _page?.Dispose();

    PageHost Page()
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [_source],
            Time = new FixedTimeProvider(),
            Clipboard = _clipboard,
            CheckMasterPassword = (_, password) => password == Master,
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
        });
        app.Start();
        return _page = new PageHost(app);
    }

    PageHost Sends()
    {
        var page = Page();
        page.Click(page.Entry("Sends"));
        return page;
    }

    static Element Row(PageHost page, string name) =>
        page.All().Single(e => e.Tag == "button" && e.GetAttribute("aria-label") == name);

    static void Replace(PageHost page, string id, string text)
    {
        page.ById(id).Focus();
        page.Window.TypeKey(PhysicalKey.KeyA, KeyModifiers.Control);
        page.Type(id, text);
    }

    VaultItem Login(bool reprompt = false) => _source.Add(new VaultItem
    {
        Id = "mail",
        AccountId = _source.Account.Id,
        Kind = ItemKind.Login,
        Name = "Mail",
        Username = "alex",
        Password = "made-up-password",
        TotpSecret = "made-up-totp-secret",
        Uris = ["https://mail.example.com/"],
        Reprompt = reprompt,
    });

    [Fact]
    public void Creating_a_text_send_saves_what_was_typed_and_shows_its_link()
    {
        var page = Sends();
        page.Click("new-send");
        Assert.True(page.IsDisabled("send-save"));
        page.Type("send-name", "Door");
        page.Type("send-text", "made-up-door-code");

        page.Click("send-save");

        var (changed, draft, _) = Assert.Single(_source.SendWrites);
        Assert.Null(changed);
        Assert.Equal(
            new SendDraft("Door", new SendContent.TextSend("made-up-door-code", false), Now.AddDays(7)), draft);
        Assert.False(page.Has("send-editor"));
        Assert.Equal("https://send.example/#send-1-access", page.ById("send-link").TextContent);

        page.Click("send-copy-link");
        Assert.Equal("https://send.example/#send-1-access", _clipboard.Text);
        Assert.True(_clipboard.Concealed);

        page.Click("dialog-cancel");
        Assert.False(page.Has("dialog"));
        Assert.Equal("Door", page.ById("send-title").TextContent);
    }

    [Fact]
    public void Creating_a_second_send_selects_the_link_just_created()
    {
        _source.AddSend("First", "first");
        var page = Sends();
        page.Click(Row(page, "First"));
        page.Click("new-send");
        page.Type("send-name", "Second");
        page.Type("send-text", "second message");
        page.Click("send-save");
        var link = page.ById("send-link").TextContent;
        Assert.Equal(_source.SendLink(_source.SendList[^1])!.AbsoluteUri, link);
        page.Click("dialog-cancel");

        Assert.Equal("Second", page.ById("send-title").TextContent);
        Assert.Equal(link, page.ById("send-detail-link").TextContent);
        page.Click("send-detail-copy-link");
        Assert.Equal(link, _clipboard.Text);
        Assert.True(_clipboard.Concealed);
    }

    [Fact]
    public void The_options_reach_the_send_and_the_passphrase_is_shown_only_once_and_masked()
    {
        var page = Sends();
        page.Click("new-send");
        page.Type("send-name", "Door");
        page.Type("send-text", "made-up-door-code");
        page.Type("send-password", "made-up-passphrase");
        page.Click("send-hide-text");
        page.Click("send-limit-views");
        page.Click("send-expires");
        page.Click("send-hide-email");
        page.Type("send-notes", "for the plumber");

        page.Click("send-save");

        var draft = Assert.Single(_source.SendWrites).Draft;
        Assert.Equal("made-up-passphrase", draft.Password);
        Assert.Equal(new SendContent.TextSend("made-up-door-code", true), draft.Content);
        Assert.Equal((1, true, "for the plumber"), (draft.MaxAccessCount, draft.HideEmail, draft.Notes));
        Assert.Equal(Now.AddDays(1), draft.ExpirationDate);
        Assert.DoesNotContain("made-up-passphrase", page.Text);
        page.Click("send-reveal");
        Assert.Equal("made-up-passphrase", page.ById("send-passphrase").TextContent);
        page.Click("dialog-cancel");
        Assert.DoesNotContain("made-up-passphrase", page.Text);
    }

    [Fact]
    public void A_file_send_takes_the_chosen_file_and_its_name()
    {
        var page = Sends();
        page.Click("new-send");
        page.Click(page.ById("send-kind-file"));
        Assert.True(page.IsDisabled("send-save"));
        page.Platform.HeadlessStorageProvider.EnqueueOpenFile(new HeadlessStorageFile("map.txt", "left of the door"));

        page.Click("send-choose-file");
        page.WaitFor(() => !page.IsDisabled("send-save"));
        page.Click("send-save");

        var draft = Assert.Single(_source.SendWrites).Draft;
        var file = Assert.IsType<SendContent.FileSend>(draft.Content);
        Assert.Equal(("map.txt", "map.txt", "left of the door"),
            (draft.Name, file.Name, System.Text.Encoding.UTF8.GetString(file.Contents)));
    }

    static string Name(PageHost page) => ((AwAUI.UI.InputElement)page.ById("send-name")).Value;

    [Fact]
    public void A_picture_to_send_is_shown_can_be_replaced_and_taken_away()
    {
        var page = Sends();
        page.Click("new-send");
        page.Click(page.ById("send-kind-file"));
        Assert.False(page.Has("send-remove-file"));

        Pick("one.bmp", DesignPageTests.Bmp(40, 20, _ => (255, 0, 0)));
        page.WaitFor(() => page.All().Any(e => e is AwAUI.UI.ImageElement && e.Parent is AwAUI.UI.Element { } tile && tile.HasClass("file")));
        Assert.Equal("one.bmp", Name(page));

        // The name that came from the file goes along with the next one.
        Pick("two.txt", "made up"u8.ToArray());
        page.WaitFor(() => page.ById("send-file-name").TextContent == "two.txt");
        Assert.Equal("two.txt", Name(page));
        Assert.DoesNotContain(page.All(), e => e is AwAUI.UI.ImageElement && e.Parent is AwAUI.UI.Element { } tile && tile.HasClass("file"));

        page.Click("send-remove-file");
        Assert.False(page.Has("send-file-name"));
        Assert.Equal("", Name(page));
        Assert.True(page.IsDisabled("send-save"));

        // One the user wrote stays.
        page.Type("send-name", "Holiday");
        Pick("three.txt", "made up"u8.ToArray());
        page.WaitFor(() => page.Has("send-file-name"));
        page.Click("send-remove-file");
        Assert.Equal("Holiday", Name(page));

        void Pick(string name, byte[] contents)
        {
            page.Platform.HeadlessStorageProvider.EnqueueOpenFile(new HeadlessStorageFile(name, contents));
            page.Click("send-choose-file");
        }
    }

    [Fact]
    public void Editing_keeps_the_send_and_leaves_a_blank_password_alone()
    {
        _source.AddSend("Old", "s1");
        _source.SendList[0] = _source.SendList[0] with { HasPassword = true, AuthType = SendAuthType.Password };
        var page = Sends();
        page.Click(Row(page, "Old"));

        page.Click("send-edit");
        Replace(page, "send-name", "New");
        page.Click("send-disabled");
        page.Click("send-save");

        var (changed, draft, removePassword) = Assert.Single(_source.SendWrites);
        Assert.Equal("s1", changed!.Id);
        Assert.Equal(("New", null, true, false), (draft.Name, draft.Password, draft.Disabled, removePassword));
        Assert.Equal(changed.DeletionDate, draft.DeletionDate);
        Assert.False(page.Has("dialog"));
        Assert.Contains("Send updated — the link is the same", page.Text);
        Assert.Equal("New", page.ById("send-title").TextContent);
    }

    [Fact]
    public void Removing_the_password_is_asked_for_by_name()
    {
        _source.AddSend("Old", "s1");
        _source.SendList[0] = _source.SendList[0] with { HasPassword = true, AuthType = SendAuthType.Password };
        var page = Sends();
        page.Click(Row(page, "Old"));
        page.Click("send-edit");

        page.Click("send-remove-password");
        Assert.True(page.IsDisabled("send-password"));
        page.Click("send-save");

        Assert.True(Assert.Single(_source.SendWrites).RemovePassword);
    }

    [Fact]
    public void Deleting_asks_first_and_names_the_send()
    {
        _source.AddSend("Old", "s1");
        var page = Sends();
        page.Click(Row(page, "Old"));

        page.Click("send-delete");
        Assert.Contains("Delete “Old”?", page.Text);
        Assert.Empty(_source.Calls);
        page.Click("dialog-ok");

        Assert.Equal("delete-send s1", Assert.Single(_source.Calls));
        Assert.True(page.Has("sends-empty"));
        Assert.Contains("Deleted “Old”", page.Text);
    }

    [Fact]
    public void A_save_that_fails_keeps_the_form_and_says_why()
    {
        var page = Sends();
        page.Click("new-send");
        page.Type("send-name", "Door");
        page.Type("send-text", "made-up-door-code");
        _source.WriteFailure = new ApiException(new ApiError.Http(400, "Premium required."));

        page.Click("send-save");

        Assert.True(page.Has("send-editor"));
        Assert.Contains("Premium required.", page.ById("send-problem").TextContent);
        Assert.False(page.IsDisabled("send-save"));
    }

    [Fact]
    public void A_delete_that_fails_keeps_the_send_and_says_so()
    {
        _source.AddSend("Old", "s1");
        var page = Sends();
        page.Click(Row(page, "Old"));
        _source.WriteFailure = new ApiException(new ApiError.Http(500, "Out of order."));

        page.Click("send-delete");
        page.Click("dialog-ok");

        Assert.True(page.Has("action-error"));
        Assert.Contains("Out of order.", page.ById("action-error").TextContent);
        Assert.Single(_source.SendList);
        Assert.Equal("Old", page.ById("send-title").TextContent);
    }

    [Fact]
    public void Sharing_an_item_fills_a_hidden_text_send_without_the_one_time_code()
    {
        Login();
        var page = Page();
        page.Select("Mail");

        page.Click("share-link");
        page.Click("send-save");

        var draft = Assert.Single(_source.SendWrites).Draft;
        Assert.Equal("Mail", draft.Name);
        var text = Assert.IsType<SendContent.TextSend>(draft.Content);
        Assert.True(text.Hidden);
        Assert.Equal("User name: alex\nPassword: made-up-password\nWebsite: https://mail.example.com/", text.Value);
    }

    [Fact]
    public void Sharing_a_protected_item_asks_for_the_master_password_first()
    {
        Login(reprompt: true);
        var page = Page();
        page.Select("Mail");

        page.Click("share-link");
        Assert.False(page.Has("send-editor"));
        page.Type("dialog-password", "wrong");
        page.Click("dialog-ok");
        page.WaitFor(() => page.Text.Contains(page.App.Text.WrongMasterPassword));
        Assert.False(page.Has("send-editor"));
        page.Type("dialog-password", Master);
        page.Click("dialog-ok");

        page.WaitFor(() => page.Has("send-editor"));
    }

    [Fact]
    public void A_download_with_a_password_asks_for_it_and_writes_the_chosen_file()
    {
        _source.AddSend("Map", "s1", text: null);
        _source.SendList[0] = _source.SendList[0] with
        {
            Kind = SendKind.File, FileName = "map.txt", FileId = "f1", HasPassword = true, AuthType = SendAuthType.Password,
        };
        _source.Files["s1"] = "left of the door"u8.ToArray();
        var target = new HeadlessStorageFile("saved.txt", "");
        var page = Sends();
        page.Click(Row(page, "Map"));

        page.Click("send-download");
        Assert.Empty(_source.SendDownloads);
        page.Platform.HeadlessStorageProvider.EnqueueSaveFile(target);
        page.Type("send-download-password", "made-up-passphrase");
        page.Click("dialog-ok");
        page.WaitFor(() => page.Text.Contains("map.txt") && _source.SendDownloads.Count == 1);

        Assert.Equal(("s1", "made-up-passphrase"), Assert.Single(_source.SendDownloads));
        page.WaitFor(() => target.ReadAllBytes().Length > 0);
        Assert.Equal("left of the door", System.Text.Encoding.UTF8.GetString(target.ReadAllBytes()));
    }

    [Fact]
    public void A_cancelled_choice_of_file_does_not_use_up_a_view()
    {
        _source.AddSend("Map", "s1", text: null);
        _source.SendList[0] = _source.SendList[0] with { Kind = SendKind.File, FileName = "map.txt", FileId = "f1" };
        var page = Sends();
        page.Click(Row(page, "Map"));

        // Nothing is queued, so the dialog comes back cancelled.
        page.Click("send-download");
        page.Settle();

        Assert.Empty(_source.SendDownloads);
    }

    [Fact]
    public void Searching_away_a_revealed_send_clears_its_details_and_actions()
    {
        _source.AddSend("Old", "one", "sample hidden text");
        _source.SendList[0] = _source.SendList[0] with { HideText = true };
        _source.AddSend("Đường về", "two");
        var page = Sends();
        page.Click(Row(page, "Old"));
        page.Click("send-detail-reveal");
        Assert.Contains("sample hidden text", page.Text);

        page.Type("sends-search", "duong ve");
        Assert.NotNull(Row(page, "Đường về"));
        Assert.False(page.Has("send-detail"));
        Assert.DoesNotContain("sample hidden text", page.Text);
        Assert.False(page.Has("send-delete"));
        Replace(page, "sends-search", "Old");
        Assert.False(page.Has("send-detail"));
        page.Click(Row(page, "Old"));
        Assert.DoesNotContain("sample hidden text", page.Text);
    }

    [Fact]
    public void Only_open_sends_appear_in_still_open_and_filtered_details_stay_closed()
    {
        _source.AddSend("Open", "a");
        _source.AddSend("Disabled", "b");
        _source.AddSend("Used", "c");
        _source.AddSend("Expired", "d");
        _source.AddSend("Due", "e");
        _source.SendList[1] = _source.SendList[1] with { Disabled = true };
        _source.SendList[2] = _source.SendList[2] with { AccessCount = 2, MaxAccessCount = 2 };
        _source.SendList[3] = _source.SendList[3] with { ExpirationDate = Now };
        _source.SendList[4] = _source.SendList[4] with { DeletionDate = Now.AddMinutes(-1) };
        var page = Sends();
        page.Click(Row(page, "Used"));
        page.Pick("send-filter", "Still open");
        Assert.Equal(["Open"], Names());
        Assert.False(page.Has("send-detail"));
        page.Pick("send-filter", "Expired");
        Assert.Equal(["Due", "Expired", "Used"], Names());
        Assert.False(page.Has("send-detail"));

        string[] Names() => [.. page.All().Where(e => e.HasClass("send-name")).Select(e => e.TextContent).Order(StringComparer.Ordinal)];
    }

    [Fact]
    public void A_file_due_for_deletion_cannot_be_downloaded_even_before_the_next_sync()
    {
        _source.AddSend("Map", "s1", text: null);
        _source.SendList[0] = _source.SendList[0] with
        {
            Kind = SendKind.File, FileId = "file", FileName = "map.txt", DeletionDate = Now,
        };
        var page = Sends();
        page.Click(Row(page, "Map"));
        Assert.True(page.IsDisabled("send-download"));
        Assert.Empty(_source.SendDownloads);
    }

    [Fact]
    public void A_sync_that_uses_the_last_view_while_confirming_stops_the_download()
    {
        _source.AddSend("Map", "s1", text: null);
        _source.SendList[0] = _source.SendList[0] with
        {
            Kind = SendKind.File, FileId = "file", FileName = "map.txt", MaxAccessCount = 1,
        };
        _source.Files["s1"] = "sample"u8.ToArray();
        var page = Sends();
        page.Click(Row(page, "Map"));
        page.Click("send-download");
        Assert.True(page.Has("dialog"));
        _source.SendList[0] = _source.SendList[0] with { AccessCount = 1 };
        _source.Change();
        page.Settle();
        var target = new HeadlessStorageFile("saved.txt", "existing");
        page.Platform.HeadlessStorageProvider.EnqueueSaveFile(target);
        page.Click("dialog-ok");
        page.WaitFor(() => page.Has("action-error") || _source.SendDownloads.Count != 0);
        Assert.Empty(_source.SendDownloads);
        Assert.Equal("existing", System.Text.Encoding.UTF8.GetString(target.ReadAllBytes()));
    }

    [Fact]
    public void Changing_the_order_keeps_selection_and_cancelled_deletion_keeps_the_send()
    {
        _source.AddSend("Beta", "b");
        _source.AddSend("Alpha", "a");
        _source.SendList[0] = _source.SendList[0] with { AccessCount = 3, DeletionDate = Now.AddDays(1) };
        var page = Sends();
        page.Click(Row(page, "Beta"));
        Check("Name A–Z", "Alpha", "Beta");
        Check("Name Z–A", "Beta", "Alpha");
        Check("Fewest views", "Alpha", "Beta");
        Check("Most views", "Beta", "Alpha");
        Check("Deletes latest", "Alpha", "Beta");
        Check("Deletes soonest", "Beta", "Alpha");
        page.Click("send-delete");
        page.Click("dialog-cancel");
        Assert.Empty(_source.Calls);
        Assert.Equal("Beta", page.ById("send-title").TextContent);

        void Check(string order, string first, string second)
        {
            page.Pick("send-sort", order);
            Assert.True(Row(page, first).GetBoundingClientRect().Y < Row(page, second).GetBoundingClientRect().Y, order);
            Assert.Equal("Beta", page.ById("send-title").TextContent);
        }
    }

    [Fact]
    public void Search_and_filters_narrow_the_list()
    {
        _source.AddSend("Door code", "s1");
        _source.AddSend("Wi-Fi", "s2");
        var page = Sends();

        page.Type("sends-search", "door");

        Assert.NotNull(Row(page, "Door code"));
        Assert.DoesNotContain(page.All(), e => e.GetAttribute("aria-label") == "Wi-Fi");
    }
}

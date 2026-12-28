using System.Text;
using Veylo.Crypto;
using Veylo.State;
using Veylo.Vault;
using Veylo.ViewModels;

namespace Veylo.Tests;

/// <summary>What the editor sends for what the draft holds.</summary>
public sealed class EditorViewModelTests : IAsyncDisposable
{
    readonly FakeVaultSource _source = new();
    readonly AppModel _app;

    public EditorViewModelTests()
    {
        _app = new AppModel(new AppServices { DemoSources = [_source], Time = new FixedTimeProvider() });
        _app.Start();
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    EditorViewModel Edit(VaultItem item) => new(_app, new EditorMode.Edit(_source.Add(item)));

    VaultItem Item(ItemKind kind = ItemKind.Login) => new()
    {
        Id = "item",
        AccountId = _source.Account.Id,
        Kind = kind,
        Name = "Mail",
    };

    Grouping Organization() => new("org", "Example Ltd")
    {
        AccountId = "one",
        Children =
        [
            new Grouping("shared", "Shared") { AccountId = "one", CanWrite = true },
            new Grouping("read", "Read only") { AccountId = "one" },
        ],
    };

    [Fact]
    public void A_name_that_is_a_hidden_value_is_not_saved_as_the_title() => UiThread.Run(async () =>
    {
        var editor = new EditorViewModel(_app, new EditorMode.Create(ItemKind.Note)) { Name = "made-up-secret" };
        editor.AddField();
        editor.Fields[0].Name = "Code";
        editor.Fields[0].Value = "made-up-secret";
        editor.Fields[0].Kind = CustomFieldKind.Hidden;

        Assert.True(await editor.SaveAsync());

        Assert.Equal("Item", Assert.Single(_source.Created).Edit.Name);
    });

    [Fact]
    public void A_new_login_can_keep_only_the_site() => UiThread.Run(async () =>
    {
        _app.SetNewItemSiteOnly(true);
        var editor = new EditorViewModel(_app, new EditorMode.Create(ItemKind.Login)) { Name = "Mail" };
        editor.Websites[0].Website = "https://mail.example.com/sign-in?x=1";
        editor.AddWebsite();
        editor.Websites[1].Website = "https://mail.example.com/exact/path";
        editor.Websites[1].Match = UriMatch.Exact;
        editor.AddWebsite();
        editor.Websites[2].Website = "https://mail.example.com/other";

        Assert.True(await editor.SaveAsync());

        var edit = Assert.Single(_source.Created).Edit;
        Assert.Equal(["https://mail.example.com", "https://mail.example.com/exact/path"], edit.Uris!);
        Assert.Equal(UriMatch.Exact, edit.UriMatches!["https://mail.example.com/exact/path"]);
    });

    [Fact]
    public void Moving_to_an_organization_saves_first_leaves_the_folder_and_shares() => UiThread.Run(async () =>
    {
        _source.Organizations = [Organization()];
        var editor = Edit(Item() with { FolderId = "w" });
        editor.Name = "Mail 2";
        editor.ChooseOrganization("org");

        // The one folder that can be written to is chosen.
        Assert.Equal(["shared"], editor.CollectionIds);
        Assert.True(await editor.SaveAsync());

        var (_, edit) = Assert.Single(_source.Updated);
        Assert.Equal(new CipherEdit { Name = "Mail 2", Folder = new FolderChoice(null) }, edit);
        Assert.Equal(["share item org shared"], _source.Calls);
    });

    [Fact]
    public void An_organization_item_needs_a_collection()
    {
        _source.Organizations = [Organization()];
        var editor = Edit(Item() with { OrganizationId = "org", CollectionIds = ["shared"] });
        Assert.True(editor.CanSave);

        editor.SetCollection("shared", false);

        Assert.False(editor.CanSave);
    }

    [Fact]
    public void A_replaced_or_renamed_file_is_uploaded_before_the_old_one_is_deleted() => UiThread.Run(async () =>
    {
        _source.Files["a"] = [1];
        _source.Files["b"] = [2];
        _source.Files["c"] = [3];
        var editor = Edit(Item() with
        {
            Attachments =
            [
                new VaultAttachment("a", "a.txt", 1, null, null, null),
                new VaultAttachment("b", "b.txt", 1, null, null, null),
                new VaultAttachment("c", "c.txt", 1, null, null, null),
            ],
        });
        editor.Attachments[0].Name = "renamed.txt";
        editor.AddFile("ignored.txt", [9], editor.Attachments[1]);
        editor.RemoveFile(editor.Attachments[2]);
        editor.AddFile("new.txt", [4]);

        Assert.True(await editor.SaveAsync());

        Assert.Equal(
            [
                "add-file item renamed.txt", "delete-file item a",
                "add-file item b.txt", "delete-file item b",
                "add-file item new.txt", "delete-file item c",
            ],
            _source.Calls);
        Assert.Empty(_source.Updated);
        Assert.Null(editor.AttachmentProblem);
    });

    [Fact]
    public void An_item_saved_without_its_file_counts_as_saved_and_says_what_is_missing() => UiThread.Run(async () =>
    {
        var editor = new EditorViewModel(_app, new EditorMode.Create(ItemKind.Note)) { Name = "Note" };
        editor.AddFile("a.txt", [1]);
        _source.FailingIds.Add("created-1");

        Assert.True(await editor.SaveAsync());

        Assert.Single(_source.Created);
        Assert.StartsWith("The item was saved, but an attachment wasn't:", editor.AttachmentProblem);
    });

    [Fact]
    public void A_new_ssh_key_fills_the_three_properties()
    {
        var editor = new EditorViewModel(_app, new EditorMode.Create(ItemKind.SshKey)) { Name = "server" };

        editor.GenerateSshKey();

        Assert.StartsWith("-----BEGIN OPENSSH PRIVATE KEY-----", editor.Property("privateKey"), StringComparison.Ordinal);
        Assert.StartsWith("ssh-ed25519 ", editor.Property("publicKey"), StringComparison.Ordinal);
        Assert.StartsWith("SHA256:", editor.Property("keyFingerprint"), StringComparison.Ordinal);
        Assert.True(editor.IsDirty);
    }

    [Fact]
    public void A_key_file_is_read_back_with_its_public_half()
    {
        var pair = SshKeyPair.GenerateEd25519("laptop");
        var editor = new EditorViewModel(_app, new EditorMode.Create(ItemKind.SshKey));

        editor.ImportSshKey(Encoding.UTF8.GetBytes(pair.PrivateKey));

        Assert.Null(editor.Problem);
        Assert.Equal(pair.Fingerprint, editor.Property("keyFingerprint"));
        Assert.StartsWith(pair.PublicKey.Split(' ')[1], editor.Property("publicKey").Split(' ')[1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x00 })]
    [InlineData(new byte[] { 110, 111, 116, 32, 97, 32, 107, 101, 121 })]
    [InlineData(new byte[0])]
    public void A_file_that_is_no_key_is_refused(byte[] file)
    {
        var editor = new EditorViewModel(_app, new EditorMode.Create(ItemKind.SshKey));

        editor.ImportSshKey(file);

        Assert.Equal("Choose a UTF-8, unencrypted private key smaller than 1 MB.", editor.Problem);
        Assert.Empty(editor.Properties);
    }

    [Fact]
    public void A_key_file_over_the_limit_is_refused()
    {
        var editor = new EditorViewModel(_app, new EditorMode.Create(ItemKind.SshKey));

        editor.ImportSshKey(new byte[EditorViewModel.MaxSshKeyBytes + 1]);

        Assert.NotNull(editor.Problem);
    }

    [Fact]
    public void A_change_that_was_taken_back_is_not_a_change() => UiThread.Run(async () =>
    {
        var editor = Edit(Item() with { Notes = "note" });
        editor.Notes = "other";
        Assert.True(editor.IsDirty);

        editor.Notes = "note";

        Assert.False(editor.IsDirty);
        Assert.True(await editor.SaveAsync());
        Assert.Empty(_source.Updated);
    });
}

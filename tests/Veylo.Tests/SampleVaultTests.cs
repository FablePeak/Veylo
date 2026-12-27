using Veylo.Services;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.Tests;

/// <summary>The demo changes its items through the real editor and reads them back with the real decoder.</summary>
public sealed class SampleVaultTests
{
    static SampleVaultSource Demo() => new(new FixedTimeProvider(), logins: 3);

    static VaultItem Item(SampleVaultSource demo, string id) => demo.Items.Single(item => item.Id == id);

    [Fact]
    public void Demo_owns_staged_files_after_the_editor_closes() => UiThread.Run(async () =>
    {
        await using var demo = Demo();
        using (var file = await StagedFile.CreateAsync(new MemoryStream("scan"u8.ToArray())))
            await demo.AddStagedAttachmentAsync("card", "scan.txt", file);
        var attachment = Assert.Single(Item(demo, "card").Attachments);
        using (var reader = new StreamReader(await demo.OpenAttachmentAsync("card", attachment)))
            Assert.Equal("scan", await reader.ReadToEndAsync());
        await demo.DeleteAttachmentAsync("card", attachment.Id);

        using (var file = await StagedFile.CreateAsync(new MemoryStream("shared"u8.ToArray())))
            await demo.CreateSendAsync(new SendDraft("QA", new SendContent.FileSend("qa.txt", []) { Staged = file },
                new FixedTimeProvider().GetUtcNow().AddDays(1)));
        var send = demo.Sends.Single(item => item.Name == "QA");
        using var download = new StreamReader(await demo.OpenSendFileAsync(send, null));
        Assert.Equal("shared", await download.ReadToEndAsync());
    });

    [Fact]
    public void The_sample_items_decode_with_their_contents()
    {
        var demo = Demo();

        Assert.Equal(7, demo.Items.Count);
        var mail = Item(demo, "login-0");
        Assert.Equal(("Mail", "alex", "made-up-password-0", "Work"), (mail.Name, mail.Username, mail.Password, mail.FolderName));
        Assert.NotNull(mail.Totp);
        Assert.Equal("Alex Example", Item(demo, "card").Properties["cardholderName"]);
        Assert.Equal("visitor-map.txt", Assert.Single(Item(demo, "note").Attachments).FileName);
        Assert.True(Item(demo, "old").IsDeleted);
    }

    [Fact]
    public void The_detail_of_a_decoded_login_shows_its_name_password_and_website()
    {
        var app = new AppModel(new AppServices { DemoSources = [Demo()], Time = new FixedTimeProvider() });
        app.Start();
        using var page = new PageHost(app);

        page.Select("Mail");

        var detail = page.ById("item-actions").Parent!.TextContent;
        Assert.Contains("alex", detail);
        Assert.Contains("User name", detail);
        Assert.Contains("Password", detail);
        Assert.Contains("https://", detail);
        Assert.DoesNotContain("made-up-password-0", detail);
    }

    [Fact]
    public void An_item_is_created_changed_trashed_and_deleted() => UiThread.Run(async () =>
    {
        var demo = Demo();
        var changes = 0;
        demo.Changed += () => changes++;

        var id = await demo.CreateAsync(CipherKind.Login, new CipherEdit { Name = "Forum", Password = "made-up" });
        await demo.UpdateAsync(id, new CipherEdit { Username = "sam", Folder = new FolderChoice("work") });
        var item = Item(demo, id);
        Assert.Equal(("Forum", "sam", "made-up", "Work"), (item.Name, item.Username, item.Password, item.FolderName));
        Assert.Equal(item.Revised, item.Created);

        await demo.TrashAsync([id]);
        Assert.True(Item(demo, id).IsDeleted);
        await demo.RestoreAsync(id);
        await demo.ArchiveAsync(id);
        Assert.True(Item(demo, id).IsArchived);
        await demo.UnarchiveAsync(id);
        Assert.False(Item(demo, id).IsArchived);
        await demo.DeleteForeverAsync(id);
        Assert.DoesNotContain(demo.Items, other => other.Id == id);
        Assert.Equal(7, changes);
    });

    [Fact]
    public void Folders_and_attachments_change() => UiThread.Run(async () =>
    {
        var demo = Demo();

        var folder = await demo.CreateFolderAsync("Home");
        await demo.MoveAsync(["login-0"], folder);
        Assert.Equal("Home", Item(demo, "login-0").FolderName);
        await demo.RenameFoldersAsync(new Dictionary<string, string> { [folder] = "House" });
        Assert.Equal("House", Item(demo, "login-0").FolderName);
        await demo.DeleteFolderAsync(folder);
        Assert.Null(Item(demo, "login-0").FolderId);

        await demo.AddAttachmentAsync("card", "scan.txt", "made up"u8.ToArray());
        var file = Assert.Single(Item(demo, "card").Attachments);
        await using var input = await demo.OpenAttachmentAsync("card", file);
        using var reader = new StreamReader(input);
        Assert.Equal("made up", await reader.ReadToEndAsync());
        await demo.DeleteAttachmentAsync("card", file.Id);
        Assert.Empty(Item(demo, "card").Attachments);
    });
}

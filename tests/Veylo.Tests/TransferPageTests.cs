using System.Text;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.Tests;

/// <summary>The import and export dialogs, through the real page.</summary>
public sealed class TransferPageTests : IDisposable
{
    const string Master = "made-up master password";
    const string Csv = "name,url,username,password\nMail,https://example.com/,alex,made-up-1\nShop,https://shop.example.net/,alex,made-up-2\n";

    readonly FakeVaultSource _source = new();
    PageHost? _page;

    public void Dispose() => _page?.Dispose();

    PageHost Page()
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [_source],
            Time = new FixedTimeProvider(),
            CheckMasterPassword = (_, password) => password == Master,
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
        });
        app.Start();
        return _page = new PageHost(app);
    }

    PageHost Import(string name, string contents)
    {
        var page = Page();
        page.Click("settings");
        page.Click("settings-import");
        page.Platform.HeadlessStorageProvider.EnqueueOpenFile(new HeadlessStorageFile(name, contents));
        page.Click("import-choose");
        return page;
    }

    PageHost Export()
    {
        var page = Page();
        page.Click("settings");
        page.Click("settings-export");
        return page;
    }

    static void Replace(PageHost page, string id, string text)
    {
        page.ById(id).Focus();
        page.Window.TypeKey(PhysicalKey.KeyA, KeyModifiers.Control);
        page.Type(id, text);
    }

    [Fact]
    public void A_chosen_file_is_previewed_and_imported_once()
    {
        var page = Import("passwords.csv", Csv);
        page.WaitFor(() => page.Has("import-run"));
        Assert.Contains("passwords.csv · Chrome, Edge, Brave or Arc CSV", page.Text);
        Assert.Contains("Login: 2", page.ById("import-counts").TextContent);
        Assert.Empty(_source.Imports);

        page.Click("import-run");

        page.WaitFor(() => page.Has("import-done"));
        Assert.Contains("Imported 2 items", page.Text);
        Assert.Equal(["Mail", "Shop"], Assert.Single(_source.Imports).Items.Select(item => item.Name));
        page.Click("import-close");
        Assert.False(page.Has("import-dialog"));
    }

    [Fact]
    public void Likely_duplicates_are_left_out_until_asked_for()
    {
        _source.Add(new VaultItem
        {
            Id = "mail",
            AccountId = _source.Account.Id,
            Kind = ItemKind.Login,
            Name = "mail",
            Username = "alex",
            Password = "made-up-1",
            Uris = ["https://www.example.com/login"],
        });
        var page = Import("passwords.csv", Csv);
        page.WaitFor(() => page.Has("import-run"));

        Assert.Contains("Skip 1 likely duplicate", page.Text);
        Assert.Contains("Import 1 item", page.ById("import-run").TextContent);

        page.Click("import-skip-duplicates");

        Assert.Contains("Import 2 items", page.ById("import-run").TextContent);
    }

    [Fact]
    public void A_login_with_another_password_is_named_and_imported()
    {
        _source.Add(new VaultItem
        {
            Id = "mail",
            AccountId = _source.Account.Id,
            Kind = ItemKind.Login,
            Name = "mail",
            Username = "alex",
            Password = "made-up-old",
            Uris = ["https://www.example.com/login"],
        });
        var page = Import("passwords.csv", Csv);
        page.WaitFor(() => page.Has("import-run"));

        Assert.DoesNotContain("likely duplicate", page.Text);
        Assert.False(page.Has("import-skip-duplicates"));
        Assert.Contains("1 login is in your vault with another password.", page.ById("import-other-passwords").TextContent);
        Assert.Contains("Import 2 items", page.ById("import-run").TextContent);

        page.Click("import-run");

        page.WaitFor(() => page.Has("import-done"));
        Assert.Equal(["Mail", "Shop"], Assert.Single(_source.Imports).Items.Select(item => item.Name));
    }

    [Fact]
    public void An_exact_copy_in_the_file_is_left_out_until_asked_for()
    {
        var page = Import("passwords.csv", Csv + Csv[(Csv.IndexOf('\n') + 1)..]);
        page.WaitFor(() => page.Has("import-run"));

        Assert.Contains("Skip 2 likely duplicates", page.Text);
        page.Click("import-run");

        page.WaitFor(() => page.Has("import-done"));
        Assert.Equal(["Mail", "Shop"], Assert.Single(_source.Imports).Items.Select(item => item.Name));
    }

    [Fact]
    public void A_protected_file_asks_for_its_password()
    {
        var plain = """{"encrypted":false,"items":[{"type":2,"name":"Door","notes":"made-up"}]}""";
        var file = VaultExport.PasswordProtected(
            Encoding.UTF8.GetBytes(plain), "made-up file password", new Veylo.Crypto.KdfConfig.Pbkdf2(5_000));
        var page = Import("export.json", Encoding.UTF8.GetString(file));
        page.WaitFor(() => page.Has("import-password"));

        page.Type("import-password", "wrong");
        page.Click("import-continue");
        page.WaitFor(() => page.Has("import-error"));
        Assert.Contains("That file password isn't right.", page.Text);

        Replace(page, "import-password", "made-up file password");
        page.Click("import-continue");

        page.WaitFor(() => page.Has("import-run"));
        Assert.Contains("password-protected", page.ById("import-source").TextContent);
    }

    [Theory]
    [InlineData("database.kdbx.xml", "<KeePassFile></KeePassFile>", "KeePass files are not supported yet.")]
    [InlineData("notes.txt", "first,second\n1,2\n", "This file isn't in a format Veylo can import.")]
    [InlineData("empty.csv", "  ", "There's nothing to import in this file.")]
    public void A_file_that_cannot_be_imported_says_why(string name, string contents, string message)
    {
        var page = Import(name, contents);

        page.WaitFor(() => page.Has("import-error"));

        Assert.Contains(message, page.Text);
        Assert.False(page.Has("import-run"));
        Assert.NotNull(_source.PreviewBuffer);
        Assert.All(_source.PreviewBuffer, value => Assert.Equal(0, value));
    }

    sealed class ChosenFile() : MemoryStream(Encoding.UTF8.GetBytes(Csv))
    {
        public bool ReadStarted { get; private set; }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ReadStarted = true;
            return base.ReadAsync(buffer, cancellationToken);
        }
    }

    [Fact]
    public void Closing_while_choosing_a_file_prevents_reading_it()
    {
        var page = Page();
        var importer = new Veylo.ViewModels.ImportViewModel(page.App, null);
        var picker = new TaskCompletionSource<Stream>();
        var loading = importer.LoadAsync("sample.csv", () => picker.Task);
        importer.Close();
        var stream = new ChosenFile();
        picker.SetResult(stream);
        page.WaitFor(() => loading.IsCompleted);

        Assert.True(loading.IsCompletedSuccessfully);
        Assert.False(stream.ReadStarted);
        Assert.False(stream.CanRead);
        Assert.Null(_source.PreviewBuffer);
        Assert.Null(importer.Preview);
        Assert.False(importer.Busy);
    }

    [Fact]
    public void An_interrupted_import_says_what_arrived_and_offers_a_sync()
    {
        _source.ImportFailure = new ImportDeliveryException(0, 2, 0, new ApiException(new ApiError.Http(500, null)));
        var page = Import("passwords.csv", Csv);
        page.WaitFor(() => page.Has("import-run"));

        page.Click("import-run");

        page.WaitFor(() => page.Has("import-stopped"));
        Assert.Contains("Confirmed: 0. Unconfirmed: 2. Not sent: 0.", page.Text);
        Assert.False(page.Has("import-run"));
        page.Click("import-sync");
        page.WaitFor(() => _source.Refreshes == 1);
        Assert.Single(_source.Imports);
    }

    [Fact]
    public void A_failed_sync_after_an_import_warns_against_a_second_one()
    {
        _source.ImportSyncs = false;
        var page = Import("passwords.csv", Csv);
        page.WaitFor(() => page.Has("import-run"));

        page.Click("import-run");

        page.WaitFor(() => page.Has("import-report"));
        Assert.Contains("do not import the file again", page.ById("import-report").TextContent);
    }

    [Fact]
    public void The_dialog_stays_while_an_import_runs()
    {
        _source.ImportHold = new TaskCompletionSource();
        var page = Import("passwords.csv", Csv);
        page.WaitFor(() => page.Has("import-run"));
        page.Click("import-run");

        page.Window.TypeKey(PhysicalKey.Escape);
        page.Settle();

        Assert.True(page.Has("import-working"));
        Assert.False(page.Has("import-cancel"));
        _source.ImportHold.SetResult();
        page.WaitFor(() => page.Has("import-done"));
    }

    [Fact]
    public void A_file_dropped_on_the_dialog_is_read()
    {
        var page = Page();
        page.Click("settings");
        page.Click("settings-import");

        var data = new DataTransfer();
        data.Files = [new HeadlessStorageFile("passwords.csv", Csv)];
        page.Drop(page.ById("import-body"), data);

        page.WaitFor(() => page.Has("import-run"));
    }

    [Fact]
    public void An_organization_can_take_the_import()
    {
        _source.TransferOrganizations = [new Grouping("org", "Example org") { AccountId = _source.Account.Id }];
        var page = Import("passwords.csv", Csv);
        page.WaitFor(() => page.Has("import-run"));

        page.Pick("import-vault", "Example org");
        page.Click("import-run");

        page.WaitFor(() => page.Has("import-done"));
        Assert.Equal("org", Assert.Single(_source.Imports).Organization);
    }

    [Fact]
    public void A_protected_export_needs_both_passwords_and_the_master_password()
    {
        var page = Export();
        var target = new HeadlessStorageFile("export.json", "");
        Assert.True(page.IsDisabled("export-run"));
        page.Type("export-file-password", "made-up file password");
        page.Type("export-confirm", "made-up file passwor");
        page.Type("export-master-password", "not it");
        Assert.Contains("The passwords don't match.", page.Text);
        Assert.True(page.IsDisabled("export-run"));

        Replace(page, "export-confirm", "made-up file password");
        page.Click("export-run");
        page.WaitFor(() => page.Has("export-error"));
        Assert.Contains("Wrong master password.", page.Text);
        Assert.Empty(_source.Exports);

        Replace(page, "export-master-password", Master);
        page.Platform.HeadlessStorageProvider.EnqueueSaveFile(target);
        page.Click("export-run");

        page.WaitFor(() => !page.Has("export-dialog"));
        Assert.Equal((ExportFormat.EncryptedJson, "made-up file password", null), Assert.Single(_source.Exports));
        Assert.Equal("made-up export", Encoding.UTF8.GetString(target.ReadAllBytes()));
        Assert.Contains("Exported 2 items", page.ById("toast").TextContent);
    }

    [Fact]
    public void A_readable_export_warns_and_a_cancelled_save_writes_nothing()
    {
        var page = Export();
        page.Pick("export-format", "Bitwarden CSV");
        Assert.Contains("Anyone who gets this file can read every password in it.", page.Text);
        page.Type("export-master-password", Master);

        // No file is queued, so the save window comes back cancelled.
        page.Click("export-run");

        page.WaitFor(() => _source.Exports.Count == 1 && !page.IsDisabled("export-run"));
        Assert.True(page.Has("export-dialog"));
        Assert.False(page.Has("export-error"));
    }

    [Fact]
    public void An_unknown_item_type_blocks_the_export()
    {
        _source.ExportFailure = new CompatibilityException(new CompatibilityError.UnsupportedType(99));
        var page = Export();
        page.Pick("export-format", "Bitwarden JSON");
        page.Type("export-master-password", Master);

        page.Click("export-run");

        page.WaitFor(() => page.Has("export-error"));
        Assert.Contains("unsupported item type", page.ById("export-error").TextContent);
    }

    [Fact]
    public void The_dialogs_open_in_Vietnamese()
    {
        var page = Page();
        page.App.SetLanguage("vi");
        page.Settle();
        page.Click("settings");
        page.Click("settings-export");

        Assert.Contains("Xuất kho", page.Text);
        Assert.Contains("Mật khẩu tệp", page.Text);

        page.Click("export-cancel");
        page.Click("settings-import");

        Assert.Contains("Chọn tệp", page.Text);
    }
}

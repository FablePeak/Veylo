using System.Buffers.Binary;
using AwAUI.Headless;
using AwAUI.Imaging;
using AwAUI.Platform;
using Veylo.Services;
using Veylo.State;
using Veylo.Vault;
using Veylo.ViewModels;

namespace Veylo.Tests;

/// <summary>The import of a Google Authenticator export, through the real page and from real pictures of QR codes.</summary>
public sealed class CodeImportPageTests : IDisposable
{
    readonly FakeVaultSource _source = new();
    PageHost? _page;

    public void Dispose() => _page?.Dispose();

    sealed class Screen(string[] code) : IScreenCapture
    {
        public Task<ScreenImage?> CaptureAsync()
        {
            var (rgba, size) = QrPictures.Of(code);
            return Task.FromResult<ScreenImage?>(new ScreenImage(rgba, size, size));
        }
    }

    PageHost Open(IScreenCapture? screen = null)
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [_source],
            Time = new FixedTimeProvider(),
            Screen = screen,
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
        });
        app.Start();
        _page = new PageHost(app);
        _page.Click("settings");
        _page.Click("settings-import-codes");
        return _page;
    }

    /// <summary>A 32-bit bitmap file, stored from the top row down.</summary>
    static byte[] Picture(string[]? code)
    {
        var (rgba, size) = code is null ? (QrPictures.White(200, 200), 200) : QrPictures.Of(code);
        var file = new byte[54 + rgba.Length];
        "BM"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), size);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), -size);
        file[26] = 1;
        file[28] = 32;
        rgba.CopyTo(file, 54);
        return file;
    }

    static void ScanFiles(PageHost page, params (string Name, byte[] Contents)[] files)
    {
        page.Platform.HeadlessStorageProvider.EnqueueOpenFiles(
            files.Select(file => new HeadlessStorageFile(file.Name, file.Contents)).ToArray());
        page.Click("codes-files");
    }

    PageHost Review()
    {
        var page = Open();
        ScanFiles(page, ("one.bmp", Picture(QrPictures.ExportFirst)), ("two.bmp", Picture(QrPictures.ExportSecond)));
        page.WaitFor(() => page.Has("codes-run"));
        return page;
    }

    VaultItem Login(string id, string name, string username, string? key = null, string? organization = null, bool reprompt = false) =>
        _source.Add(new VaultItem
        {
            Id = id,
            AccountId = _source.Account.Id,
            Kind = ItemKind.Login,
            Name = name,
            Username = username,
            OrganizationId = organization,
            Reprompt = reprompt,
            Totp = key is null ? null : Veylo.Crypto.Totp.Parse(key),
            TotpSecret = key,
        });

    static string KeyOf(byte first) =>
        Veylo.Crypto.Totp.Base32([.. Enumerable.Range(0, 10).Select(i => (byte)(first * 16 + i))]);

    [Fact]
    public void Both_codes_of_an_export_go_to_the_matching_login_and_to_new_ones()
    {
        Login("mail", "Mail", "alex@example.com");
        var page = Review();

        Assert.Contains("Mail · alex@example.com", page.ById("codes-target-0").TextContent);
        Assert.Contains("New login", page.ById("codes-target-1").TextContent);
        Assert.Contains("Forum", page.ById("codes-row-2").TextContent);
        Assert.Contains("Old bank: codes that follow a counter are not supported", page.ById("codes-unsupported").TextContent);
        Assert.Contains("Import 3 accounts", page.ById("codes-run").TextContent);
        Assert.Empty(_source.Updated);
        Assert.Empty(_source.Imports);

        page.Click("codes-run");

        page.WaitFor(() => page.Has("codes-done"));
        var (id, edit) = Assert.Single(_source.Updated);
        Assert.Equal("mail", id);
        Assert.Equal(KeyOf(1), Veylo.Crypto.Totp.Base32(Veylo.Crypto.Totp.Parse(edit.Totp!)!.Secret));
        Assert.Null(edit.Password);
        Assert.Equal(["Shop", "Forum"], Assert.Single(_source.Imports).Items.Select(item => item.Name));
        Assert.Contains("Added to existing logins: 1. New logins: 2.", page.Text);
        page.Click("codes-close");
        Assert.False(page.Has("codes-dialog"));
    }

    [Fact]
    public void The_codes_can_be_read_one_after_the_other_from_the_clipboard()
    {
        var page = Open();
        Assert.True(page.IsDisabled("codes-continue"));
        page.Click("codes-copied");
        page.WaitFor(() => page.Has("codes-error"));
        Assert.Contains("The clipboard holds no image.", page.Text);

        Copy(page, QrPictures.ExportSecond);
        page.WaitFor(() => page.Has("codes-read"));
        Assert.Contains("QR codes read: 1 of 2", page.Text);
        Assert.False(page.Has("codes-error"));
        Copy(page, QrPictures.ExportSecond);
        page.WaitFor(() => page.Has("codes-error"));
        Assert.Contains("That QR code was already read.", page.Text);

        Copy(page, QrPictures.ExportFirst);
        page.WaitFor(() => page.Has("codes-run"));
        Assert.Contains("Mail", page.ById("codes-row-0").TextContent);
    }

    static void Copy(PageHost page, string[] code)
    {
        using var image = ImageDecoder.Decode(Picture(code), 10_000_000);
        page.Platform.Clipboard.SetImageAsync(image).GetAwaiter().GetResult();
        page.Click("codes-copied");
    }

    [Fact]
    public void A_part_of_an_export_on_the_screen_can_be_imported_alone()
    {
        var page = Open(new Screen(QrPictures.ExportSecond));
        page.Click("codes-screen");
        page.WaitFor(() => page.Has("codes-read"));

        page.Click("codes-continue");

        Assert.Contains("Import 1 account", page.ById("codes-run").TextContent);
        Assert.Contains("QR codes read: 1 of 2", page.Text);
        page.Click("codes-back");
        Assert.True(page.Has("codes-read"));
    }

    [Fact]
    public void An_account_can_be_left_out_or_given_to_another_login()
    {
        Login("work", "Example work", "alex");
        var page = Review();

        page.Pick("codes-target-0", "Don't import");
        page.Pick("codes-target-1", "Example work · alex");
        Assert.Contains("Import 2 accounts", page.ById("codes-run").TextContent);
        page.Click("codes-run");

        page.WaitFor(() => page.Has("codes-done"));
        Assert.Equal("work", Assert.Single(_source.Updated).Id);
        Assert.Equal(["Forum"], Assert.Single(_source.Imports).Items.Select(item => item.Name));
    }

    [Fact]
    public void Keys_that_are_held_are_skipped_and_logins_that_must_not_change_are_not_offered()
    {
        Login("held", "Some name", "somebody", key: KeyOf(1));
        Login("other-key", "Shop", "alex", key: KeyOf(9));
        Login("shared", "Shop", "alex", organization: "org");
        Login("asks", "Shop", "alex", reprompt: true);
        var page = Review();

        Assert.Contains("1 account is already in your vault.", page.ById("codes-held").TextContent);
        Assert.Contains("Shop", page.ById("codes-row-0").TextContent);
        Assert.Contains("New login", page.ById("codes-target-0").TextContent);
        page.Click("codes-run");

        page.WaitFor(() => page.Has("codes-done"));
        Assert.Empty(_source.Updated);
    }

    [Fact]
    public void A_picture_that_cannot_be_read_is_named_and_the_others_count()
    {
        var page = Open();
        ScanFiles(page, ("one.bmp", Picture(QrPictures.ExportFirst)), ("notes.txt", "made up"u8.ToArray()),
            ("two.bmp", Picture(QrPictures.ExportSecond)));
        page.WaitFor(() => page.Has("codes-error"));

        Assert.Contains("notes.txt", page.ById("codes-error").TextContent);
        Assert.Contains("QR codes read: 2 of 2", page.Text);
        page.Click("codes-continue");
        Assert.Contains("Import 3 accounts", page.ById("codes-run").TextContent);
    }

    [Fact]
    public void Other_pictures_say_what_is_wrong_with_them()
    {
        var page = Open();
        ScanFiles(page, ("empty.bmp", Picture(null)));
        page.WaitFor(() => page.Has("codes-error"));
        Assert.Contains("empty.bmp", page.ById("codes-error").TextContent);

        ScanFiles(page, ("site.bmp", Picture(QrPictures.TwoStep)));
        page.WaitFor(() => page.Text.Contains("isn't a Google Authenticator export"));

        ScanFiles(page, ("damaged.bmp", Picture(QrPictures.Migration)));
        page.WaitFor(() => page.Text.Contains("That export code is damaged."));
        Assert.True(page.IsDisabled("codes-continue"));
    }

    [Fact]
    public void After_a_failure_nothing_that_was_saved_is_sent_again()
    {
        Login("mail", "Mail", "alex@example.com");
        _source.ImportFailure = new ApiException(new ApiError.Http(500, null));
        var page = Review();
        page.Click("codes-run");
        page.WaitFor(() => page.Has("codes-error"));
        Assert.Single(_source.Updated);

        _source.ImportFailure = null;
        page.Click("codes-run");

        page.WaitFor(() => page.Has("codes-done"));
        Assert.Single(_source.Updated);
        Assert.Contains("Added to existing logins: 1. New logins: 2.", page.Text);
    }

    [Fact]
    public void An_unconfirmed_import_cannot_be_sent_twice()
    {
        _source.ImportFailure = new ImportDeliveryException(0, 3, 0, new ApiException(new ApiError.Http(500, null)));
        var page = Review();
        page.Click("codes-run");

        page.WaitFor(() => page.Has("codes-stopped"));
        Assert.Contains("Unconfirmed: 3.", page.Text);
        Assert.False(page.Has("codes-run"));
        page.Click("codes-sync");
        page.WaitFor(() => _source.Refreshes == 1);
    }

    [Fact]
    public void A_login_that_got_a_key_meanwhile_is_not_overwritten()
    {
        Login("mail", "Mail", "alex@example.com");
        var page = Review();
        _source.Entries[0] = _source.Entries[0] with { TotpSecret = KeyOf(9), Totp = Veylo.Crypto.Totp.Parse(KeyOf(9)) };

        page.Click("codes-run");

        page.WaitFor(() => page.Has("codes-error"));
        Assert.Contains("was changed meanwhile", page.Text);
        Assert.Empty(_source.Updated);
        Assert.Contains("New login", page.ById("codes-target-0").TextContent);
    }

    [Fact]
    public void The_dialog_stays_while_an_import_runs_and_Escape_closes_it_otherwise()
    {
        _source.ImportHold = new TaskCompletionSource();
        var page = Review();
        page.Click("codes-run");
        page.Window.TypeKey(PhysicalKey.Escape);
        page.Settle();
        Assert.True(page.Has("codes-working"));

        _source.ImportHold.SetResult();
        page.WaitFor(() => page.Has("codes-done"));
        page.Window.TypeKey(PhysicalKey.Escape);
        page.Settle();
        Assert.False(page.Has("codes-dialog"));
    }

    [Fact]
    public void The_palette_opens_the_dialog()
    {
        var page = Open();
        page.Click("codes-cancel");
        page.Click("settings-done");
        var palette = new PaletteViewModel(page.App) { Query = "Google Authenticator" };
        palette.Run(); // the palette is a window of its own
        page.Settle();

        Assert.True(page.Has("codes-dialog"));
    }

    [Fact]
    public void Closing_forgets_the_keys()
    {
        var page = Open();
        var importer = new CodeImportViewModel(page.App, null);
        importer.Add(["otpauth-migration://offline?data=Ch4KCjAxMjM0NTY3ODkSA3NhbRoFRm9ydW0gASgBMAIQARgBIAAoBw%3D%3D"]);
        Assert.Single(importer.Codes);

        importer.Close();

        Assert.Empty(importer.Codes);
        Assert.Equal(0, importer.PartsRead);
    }

    [Fact]
    public void One_login_takes_the_key_of_one_account_only()
    {
        Login("shop", "Shop", "alex");
        var page = Open();
        var importer = new CodeImportViewModel(page.App, null);
        importer.Add(["otpauth-migration://offline?data=CioKChAREhMUFRYXGBkSEGFsZXhAZXhhbXBsZS5jb20aBE1haWwgASgBMAIKHgoKICEiIyQlJicoKRIEYWxleBoEU2hvcCABKAEwAhABGAIgACgH"]);
        importer.Review();
        var shop = new CodeTarget.Existing(_source.Entries[0]);
        Assert.Equal([new CodeTarget.NewLogin(), shop], importer.Codes.Select(code => code.Target));

        importer.Choose(importer.Codes[0], shop);

        Assert.Equal([shop, new CodeTarget.NewLogin()], importer.Codes.Select(code => code.Target));
        importer.Choose(importer.Codes[0], new CodeTarget.Nowhere());
        Assert.Equal(1, importer.ChosenCount);
    }

    [Fact]
    public void The_dialog_opens_in_Vietnamese()
    {
        var page = Open();
        page.Click("codes-cancel");
        page.App.SetLanguage("vi");
        page.Settle();
        page.Click("settings-import-codes");

        Assert.Contains("Nhập từ Google Authenticator", page.Text);
        Assert.Contains("Từ các tệp ảnh", page.Text);
    }
}

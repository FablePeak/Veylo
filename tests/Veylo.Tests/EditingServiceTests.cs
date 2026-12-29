using Veylo.Services;

namespace Veylo.Tests;

public sealed class EditingServiceTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "veylo-tests-" + Guid.NewGuid().ToString("n"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    // Upstream BrowserLoginPrefillTests.

    [Fact]
    public async Task Demo_cleanup_leaves_account_attachments_alone()
    {
        var account = TempAttachments.ForWindow(_folder, demo: false);
        var demo = TempAttachments.ForWindow(_folder, demo: true);
        var path = await account.WriteAsync("example.txt", [1]);
        var sample = await demo.WriteAsync("example.txt", [2]);
        demo.Clear();
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(sample));
        account.Clear();
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void The_full_address_of_the_front_tab_is_kept_and_the_name_cleaned()
    {
        var prefill = BrowserLoginPrefill.From(
            true, "www.example.com", new Uri("https://www.example.com/sign-in?from=app"));

        Assert.Equal(("example.com", "https://www.example.com/sign-in?from=app"), (prefill!.Name, prefill.Uri));
    }

    [Fact]
    public void Without_an_address_the_host_is_used_over_https()
    {
        var prefill = BrowserLoginPrefill.From(true, "example.com", null);

        Assert.Equal(("example.com", "https://example.com"), (prefill!.Name, prefill.Uri));
    }

    [Theory]
    [InlineData(false, "example.com")]
    [InlineData(true, null)]
    [InlineData(true, "")]
    public void A_prefill_needs_a_browser_and_a_host(bool isBrowser, string? host) =>
        Assert.Null(BrowserLoginPrefill.From(isBrowser, host, null));

    // Upstream WebsiteSiteOnlyTests.

    [Theory]
    [InlineData("https://example.com/login?redirect=x&client_id=1#top", "https://example.com")]
    [InlineData("  https://accounts.example.com/o/oauth2/callback?code=abc \n", "https://accounts.example.com")]
    [InlineData("http://www.example.com/a", "http://www.example.com")]
    [InlineData("https://example.com:8443/admin", "https://example.com:8443")]
    [InlineData("http://[::1]:8080/x", "http://[::1]:8080")]
    [InlineData("example.com/sign-in", "example.com")]
    [InlineData("https://user:pw@example.com", "https://example.com")]
    public void A_website_is_trimmed_to_its_site(string text, string site) =>
        Assert.Equal(site, WebsiteSiteOnly.Trimmed(text));

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("https://example.com/")]
    [InlineData("example.com")]
    [InlineData("")]
    [InlineData("androidapp://com.example.app/path")]
    [InlineData("iosapp://com.example.app")]
    [InlineData("not a website/x")]
    public void There_is_nothing_to_trim(string text)
    {
        Assert.Null(WebsiteSiteOnly.Trimmed(text));
        Assert.Equal(text, WebsiteSiteOnly.Apply(text));
    }

    [Theory]
    [InlineData("ssh://deploy@build.example.org:2222", "-p|2222|--|deploy@build.example.org")]
    [InlineData("ssh://build.example.org", "--|build.example.org")]
    [InlineData("ssh://root@[fe80::1]:22", "-p|22|--|root@fe80::1")]
    public void An_ssh_link_becomes_separate_arguments(string address, string arguments) =>
        Assert.Equal(arguments.Split('|'), SshCommand.Arguments(address)!);

    [Theory]
    [InlineData("ssh://-oProxyCommand=calc@host")]
    [InlineData("ssh://user@-host")]
    [InlineData("ssh://user@host;calc")]
    [InlineData("ssh://user@host:port")]
    [InlineData("ssh://us er@host")]
    [InlineData("https://example.com")]
    [InlineData("build.example.org")]
    public void Anything_more_than_a_user_host_and_port_is_not_run(string address) =>
        Assert.Null(SshCommand.Arguments(address));

    [Fact]
    public void The_window_of_ssh_waits_for_a_key_when_it_could_not_connect() =>
        Assert.Equal(
            "/d /s /c \"\"C:\\Windows\\ssh.exe\" -p 22 -- root@fe80::1 & if errorlevel 255 pause\"",
            SshCommand.KeepingErrors("C:\\Windows\\ssh.exe", SshCommand.Arguments("ssh://root@[fe80::1]:22")!));

    [Theory]
    [InlineData("C:\\ssh.exe", "host&calc")]
    [InlineData("C:\\ssh.exe", "%PATH%")]
    [InlineData("C:\\ssh.exe", "a b")]
    [InlineData("C:\\ssh.exe", "host\"")]
    [InlineData("C:\\%TEMP%\\ssh.exe", "host")]
    public void Nothing_the_command_line_could_read_as_more_is_put_on_it(string program, string argument) =>
        Assert.Null(SshCommand.KeepingErrors(program, [argument]));

    [Theory]
    [InlineData("notes.txt", "notes.txt")]
    [InlineData("..\\..\\evil.exe", "attachment.._.._evil.exe")]
    [InlineData("a/b:c.pdf", "a_b_c.pdf")]
    [InlineData("bill\u202Efdp.exe", "bill_fdp.exe")] // Would read as "billexe.pdf".
    [InlineData("CON", "attachmentCON")]
    [InlineData("com1.txt", "attachmentcom1.txt")]
    [InlineData("report.pdf. . ", "report.pdf")]
    [InlineData("", "attachment")]
    public void An_attachment_name_stays_a_plain_file_name(string name, string safe) =>
        Assert.Equal(safe, TempAttachments.SafeName(name));

    [Theory]
    [InlineData("scan.PDF", true)]
    [InlineData("photo.jpg", true)]
    [InlineData("setup.exe", false)]
    [InlineData("run.bat", false)]
    [InlineData("macro.docm", false)]
    [InlineData("shortcut.lnk", false)]
    [InlineData("page.html", false)]
    [InlineData("vector.svg", false)]
    [InlineData("noextension", false)]
    [InlineData("trick.txt .exe", false)]
    public void Only_documents_and_pictures_are_opened(string name, bool opens) =>
        Assert.Equal(opens, TempAttachments.CanOpen(name));

    [Fact]
    public void Opened_copies_are_deleted_together() => UiThread.Run(async () =>
    {
        var copies = new TempAttachments(_folder);
        var path = await copies.WriteAsync("../notes.txt", "made up"u8.ToArray());

        Assert.StartsWith(_folder, path, StringComparison.Ordinal);
        Assert.Equal("made up", await File.ReadAllTextAsync(path));

        copies.Clear();

        Assert.False(File.Exists(path));
        Assert.Empty(Directory.GetDirectories(_folder));
    });

    [Theory]
    [InlineData("", StrengthLevel.Weak)]
    [InlineData("password", StrengthLevel.Weak)]
    [InlineData("Password12", StrengthLevel.Fair)]
    [InlineData("Passw0rd!2345", StrengthLevel.Strong)]
    [InlineData("made-up-Long-passphrase-2026", StrengthLevel.VeryStrong)]
    public void Strength_follows_length_and_variety(string password, StrengthLevel level) =>
        Assert.Equal(level, PasswordStrength.Level(PasswordStrength.Bits(password)));
}

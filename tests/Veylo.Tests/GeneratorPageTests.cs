using AwAUI.UI;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.Tests;

/// <summary>The generator page and the panel inside the item form.</summary>
public sealed class GeneratorPageTests : IDisposable
{
    readonly FakeVaultSource _source = new();
    readonly FakeClipboard _clipboard = new();
    PageHost? _page;

    public void Dispose() => _page?.Dispose();

    PageHost Page()
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [_source],
            Time = new FixedTimeProvider(),
            Clipboard = _clipboard,
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
        });
        app.Start();
        return _page = new PageHost(app);
    }

    PageHost Generator()
    {
        var page = Page();
        page.Click(page.All().First(e => e.Role == Role.TreeItem && e.TextContent.Trim() == "Generator"));
        return page;
    }

    static string Value(PageHost page) => page.ById("gen-value").TextContent;

    [Fact]
    public void A_copied_value_is_a_secret_copy_and_goes_into_the_history()
    {
        var page = Generator();
        var value = Value(page);
        Assert.Equal(20, value.Length);
        Assert.Empty(page.App.Generated);

        page.Click("gen-copy");

        Assert.Equal(value, _clipboard.Text);
        Assert.True(_clipboard.Concealed);
        Assert.Equal(value, Assert.Single(page.App.Generated).Value);
        Assert.Contains(value, page.ById("gen-history").TextContent);
    }

    [Fact]
    public void Regenerating_makes_another_value_and_keeps_it_out_of_the_history()
    {
        var page = Generator();
        var value = Value(page);

        page.Click("gen-regenerate");

        Assert.NotEqual(value, Value(page));
        Assert.Empty(page.App.Generated);
    }

    [Fact]
    public void The_mode_and_its_options_are_kept()
    {
        var page = Generator();

        page.Click(page.ById("gen-mode-Passphrase"));

        Assert.Equal(GeneratorMode.Passphrase, page.App.Generator.Mode);
        Assert.Equal(6, Value(page).Split('-').Length);
        page.Click("gen-capitalize");
        Assert.True(page.App.Generator.Passphrase.Capitalize);
        Assert.True(char.IsUpper(Value(page)[0]));
    }

    [Fact]
    public void Clearing_the_history_asks_first()
    {
        var page = Generator();
        page.Click("gen-copy");

        page.Click("gen-clear-history");
        Assert.Contains("Clear generator history?", page.Text);
        Assert.Single(page.App.Generated);
        page.Click("dialog-ok");

        Assert.Empty(page.App.Generated);
        Assert.Contains("Nothing yet", page.Text);
    }

    [Fact]
    public void A_plus_addressed_username_starts_from_the_accounts_email()
    {
        var page = Generator();
        page.Click(page.ById("gen-mode-Username"));

        page.Pick("gen-username-kind", "Plus-addressed email");

        var at = _source.Account.Email.IndexOf('@');
        Assert.StartsWith(_source.Account.Email[..at] + "+", Value(page));
        Assert.EndsWith(_source.Account.Email[at..], Value(page));
    }

    [Fact]
    public void An_ssh_key_is_saved_as_a_new_item_and_never_kept_in_the_history()
    {
        var page = Generator();
        page.Click(page.ById("gen-mode-SshKey"));
        var publicKey = page.ById("gen-public-key").TextContent;
        Assert.StartsWith("ssh-ed25519 ", publicKey);

        page.Type("gen-comment", "deploy");
        var commented = page.ById("gen-public-key").TextContent;
        Assert.Equal(publicKey + " deploy", commented);
        page.Click("gen-copy-private");
        Assert.Contains("PRIVATE KEY", _clipboard.Text);
        Assert.Empty(page.App.Generated);

        page.Click("gen-save-key");
        page.Click("editor-save");

        var (kind, edit, _, _) = Assert.Single(_source.Created);
        Assert.Equal(CipherKind.SshKey, kind);
        Assert.Equal("deploy", edit.Name);
        Assert.Equal(commented, edit.Properties!["publicKey"]);
        Assert.Contains("PRIVATE KEY", edit.Properties["privateKey"]);
    }

    [Fact]
    public void The_item_form_takes_a_generated_password()
    {
        var page = Page();
        page.Choose("new-item", "Login");
        page.Click("editor-generate");
        var value = Value(page);

        page.Click("gen-use");

        Assert.False(page.Has("generator-panel"));
        Assert.Equal(value, Assert.Single(page.App.Generated).Value);
        page.Type("editor-name", "Forum");
        page.Click("editor-save");
        Assert.Equal(value, Assert.Single(_source.Created).Edit.Password);
    }
}

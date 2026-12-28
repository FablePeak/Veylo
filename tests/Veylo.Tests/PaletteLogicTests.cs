using AwAUI.Platform;
using AwAUI.UI;
using Veylo.Search;
using Veylo.Services;
using Veylo.Tray;
using Veylo.Vault;

namespace Veylo.Tests;

/// <summary>The palette's query, ranking and generator, the shortcuts' text and the QR reader.</summary>
public sealed class PaletteLogicTests
{
    static VaultItem Item(string name, string? user = null, string? host = null, bool favorite = false) => new()
    {
        Id = name,
        AccountId = "one",
        Name = name,
        Username = user,
        Uris = host is null ? [] : ["https://" + host],
        Uri = host is null ? null : "https://" + host,
        Host = host,
        Favorite = favorite,
    };

    [Fact]
    public void Search_folds_multiple_websites_without_changing_the_original_addresses()
    {
        var item = Item("Mail") with { Uris = ["", "https://one.test", "https://two.test/Đăng", ""] };
        Assert.Equal(["https://one.test", "https://two.test/dang"], SearchableItem.Of(item).Websites);
        Assert.Equal(["https://one.test", "https://two.test/Đăng"], item.Websites);
        Assert.Equal(["https://fallback.test"], (item with { Uris = [""], Uri = "https://fallback.test" }).Websites);
    }

    [Fact]
    public void Scopes_leave_the_query_and_unknown_ones_stay_text()
    {
        var query = PaletteQuery.Parse("> #work login: git", ["Work", "Home"], []);

        Assert.True(query.CommandsOnly);
        Assert.Equal("Work", query.Folder);
        Assert.Equal(ItemKind.Login, query.Kind);
        Assert.Equal("git", query.Text);

        var plain = PaletteQuery.Parse("#nothing @gmail", ["Work"], [("1", "alex@example.com"), ("2", "sam@example.com")]);
        Assert.False(plain.HasScope);
        Assert.Equal("#nothing @gmail", plain.Text);

        Assert.Equal("2", PaletteQuery.Parse("@sam", [], [("1", "alex@example.com"), ("2", "sam@example.com")]).AccountId);
    }

    [Theory]
    [InlineData("github", "GitHub", null, null, 1000)]
    [InlineData("git", "GitHub", null, null, 900)]
    [InlineData("hub", "My Hub", null, null, 800)]
    [InlineData("example", "Mail", null, "example.com", 700)]
    [InlineData("itHu", "GitHub", null, null, 600)]
    [InlineData("alex", "Mail", "alex@example.com", null, 450)]
    [InlineData("mail alex", "Mail", "alex@example.com", null, 300)]
    [InlineData("ngan hang", "Ngân hàng", null, null, 1000)]
    public void Scores_follow_where_the_words_are_found(string query, string name, string? user, string? host, int score) =>
        Assert.Equal(score, PaletteRank.Score(Item(name, user, host), query));

    [Fact]
    public void A_loose_match_scores_lowest_and_needs_two_letters()
    {
        Assert.InRange(PaletteRank.Score(Item("GitHub"), "gthb")!.Value, 100, 199);
        Assert.Null(PaletteRank.Score(Item("GitHub"), "xyz"));
        Assert.Null(PaletteRank.Score(Item("Note", user: "x"), "q"));
    }

    [Fact]
    public void Recent_and_favorite_items_go_first_among_equals()
    {
        var ranked = PaletteRank.Rank(
            [Item("Git one"), Item("Git two", favorite: true), Item("Git three")], "git",
            ["Git three"], StringComparer.Ordinal);

        Assert.Equal(["Git three", "Git two", "Git one"], ranked.Select(i => i.Name));
    }

    [Theory]
    [InlineData("gen", false, null)]
    [InlineData("gen 24", false, 24)]
    [InlineData("password 2", false, 5)]
    [InlineData("words 5", true, 5)]
    [InlineData("passphrase 99", true, 20)]
    public void Generate_requests_are_read(string text, bool passphrase, int? size) =>
        Assert.Equal(new PaletteGenerate(passphrase, size), PaletteGenerate.Parse(text));

    [Theory]
    [InlineData("generator of power")]
    [InlineData("gen x")]
    [InlineData("github")]
    public void Other_text_is_not_a_generate_request(string text) => Assert.Null(PaletteGenerate.Parse(text));

    [Fact]
    public void A_generated_secret_has_the_asked_size()
    {
        Assert.Equal(24, new PaletteGenerate(false, 24).Make().Length);
        Assert.True(new PaletteGenerate(true, 5).Make().Split('-').Length >= 5); // EFF has a few hyphenated words
    }

    [Theory]
    [InlineData("Ctrl+Shift+Space", PhysicalKey.Space, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData("Ctrl+Alt+L", PhysicalKey.KeyL, KeyModifiers.Control | KeyModifiers.Alt)]
    [InlineData("Alt+7", PhysicalKey.Digit7, KeyModifiers.Alt)]
    [InlineData("Win+F12", PhysicalKey.F12, KeyModifiers.Meta)]
    public void A_shortcut_is_the_same_as_text_and_back(string text, PhysicalKey key, KeyModifiers modifiers)
    {
        Assert.Equal(text, HotKeyText.Format(key, modifiers));
        Assert.Equal(new GlobalHotKeyGesture(key, modifiers), HotKeyText.Parse(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("Shift+A")]
    [InlineData("Ctrl+ControlLeft")]
    [InlineData("Ctrl+Escape")]
    [InlineData("Hyper+A")]
    public void Text_that_is_no_safe_shortcut_is_not_registered(string text) => Assert.Null(HotKeyText.Parse(text));

    const string Link = "otpauth://totp/Example:alex%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=Example";

    [Theory]
    [InlineData(2, false)]
    [InlineData(5, false)]
    [InlineData(5, true)]
    public void A_two_step_code_is_read_from_a_picture_also_from_a_dark_one(int scale, bool lightOnDark)
    {
        var (rgba, size) = QrPictures.Of(QrPictures.TwoStep, scale, lightOnDark);

        Assert.Equal(new QrResult.Link(Link), QrScanner.Read(rgba, size, size));
        Assert.Equal(("Example", "alex@example.com"), QrScanner.Details(Link));
    }

    [Fact]
    public void A_see_through_picture_is_read_as_if_it_lay_on_white()
    {
        var (rgba, size) = QrPictures.Of(QrPictures.TwoStep);
        for (var at = 0; at < rgba.Length; at += 4)
        {
            // Black underneath, as some exported pictures have it.
            if (rgba[at] == 255) rgba[at] = rgba[at + 1] = rgba[at + 2] = rgba[at + 3] = 0;
        }

        Assert.Equal(new QrResult.Link(Link), QrScanner.Read(rgba, size, size));
    }

    [Fact]
    public void The_two_step_code_is_found_among_others_on_a_whole_screen()
    {
        const int Width = 1920, Height = 1080;
        var rgba = QrPictures.White(Width, Height);
        QrPictures.Draw(rgba, Width, QrPictures.WebAddress, 200, 150, 5);
        QrPictures.Draw(rgba, Width, QrPictures.TwoStep, 1300, 600, 4, lightOnDark: true);

        Assert.Equal(2, QrScanner.Payloads(rgba, Width, Height).Count);
        Assert.Equal(new QrResult.Link(Link), QrScanner.Read(rgba, Width, Height));
    }

    [Fact]
    public void Other_pictures_say_what_they_are()
    {
        var (web, webSize) = QrPictures.Of(QrPictures.WebAddress);
        var (export, exportSize) = QrPictures.Of(QrPictures.Migration);

        Assert.Equal(new QrResult.NotTwoStep(), QrScanner.Read(web, webSize, webSize));
        Assert.Equal(new QrResult.Migration(), QrScanner.Read(export, exportSize, exportSize));
        Assert.Equal(new QrResult.NoCode(), QrScanner.Read(new byte[64 * 64 * 4], 64, 64));
        Assert.Equal(new QrResult.NoCode(), QrScanner.Read(new byte[4], 1, 1));
        Assert.Equal(new QrResult.NoCode(), QrScanner.Read(new byte[4], 64, 64));
        Assert.Equal(((string?)null, "alex"), QrScanner.Details("otpauth://totp/alex?secret=AAAA"));
    }

    [Theory]
    [InlineData("github.com/login?next=1", "https://github.com/login?next=1")]
    [InlineData("https://example.com/", "https://example.com/")]
    [InlineData("http://127.0.0.1:8080/x", "http://127.0.0.1:8080/x")]
    [InlineData("localhost:5000", "https://localhost:5000/")]
    public void The_address_bar_is_read_as_a_web_page(string shown, string page) =>
        Assert.Equal(page, OpenPage.FromAddressBar(shown)?.AbsoluteUri);

    [Theory]
    [InlineData("")]
    [InlineData("how to make tea")]
    [InlineData("github")]
    [InlineData("edge://settings")]
    [InlineData("file:///C:/notes.txt")]
    public void Anything_else_in_the_address_bar_is_no_page(string shown) => Assert.Null(OpenPage.FromAddressBar(shown));
}

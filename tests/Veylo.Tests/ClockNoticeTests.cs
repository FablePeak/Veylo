using System.Globalization;
using AwAUI.UI;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.ViewModels;
using Veylo.Views;

namespace Veylo.Tests;

/// <summary>The notice that this computer's clock is wrong, wherever codes are shown.</summary>
public sealed class ClockNoticeTests : IDisposable
{
    readonly FakeVaultSource _source = new();
    readonly FakeVaultSource _other = new("two", "sam@example.com");
    readonly TemporaryFolder _folder = new();
    readonly ManualTime _time = new();
    PageHost? _page;

    public ClockNoticeTests()
    {
        Add("GitHub", Veylo.Crypto.Totp.Parse("JBSWY3DPEHPK3PXP"));
        Add("Mail", null);
    }

    public void Dispose()
    {
        _page?.Dispose();
        _folder.Dispose();
    }

    void Add(string name, Veylo.Crypto.Totp? totp) => _source.Add(new VaultItem
    {
        Id = "id-" + name,
        AccountId = _source.Account.Id,
        Name = name,
        Username = "alex",
        Favorite = true,
        Totp = totp,
    });

    AppModel Model(string language = "en-US", params FakeVaultSource[] sources)
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = sources is [] ? [_source] : sources,
            Time = _time,
            Settings = new SettingsStore(_folder.Path, new FakeProtector()),
            SystemCulture = CultureInfo.GetCultureInfo(language),
        });
        app.Start();
        return app;
    }

    PageHost Open(AppModel app, Component? page = null) => _page = new PageHost(app, page);

    /// <summary>What an answer of the server says when this computer is that many seconds ahead of it.</summary>
    ServerClock Ahead(double seconds) => ServerClock.Read(_time.GetUtcNow().AddSeconds(-seconds - 0.5), TimeSpan.Zero, _time)!;

    /// <summary>The next tick of the codes.</summary>
    void Tick()
    {
        _time.Advance(TimeSpan.FromSeconds(1));
        _page!.Settle();
    }

    bool Shown => _page!.Has("clock-notice");

    string Notice => _page!.ById("clock-notice").TextContent;

    [Fact]
    public void Details_say_how_far_the_clock_is_behind_and_how_to_set_it()
    {
        _source.Clock = Ahead(-51.6);
        var page = Open(Model());

        page.Select("GitHub");

        Assert.Contains("This computer's clock is 52 seconds slow", Notice);
        Assert.Contains("codes may be refused", Notice);
        Assert.Contains("Date & time", Notice);
        Assert.Contains("Sync now", Notice);

        page.Select("Mail");
        Assert.False(Shown);
    }

    [Fact]
    public void Details_say_how_far_the_clock_is_ahead()
    {
        _source.Clock = Ahead(300);
        Open(Model()).Select("GitHub");

        Assert.Contains("This computer's clock is 5 minutes fast", Notice);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(9.0)]
    [InlineData(-9.0)]
    public void A_clock_that_is_right_or_not_known_gives_no_notice(double? ahead)
    {
        _source.Clock = ahead is { } seconds ? Ahead(seconds) : null;
        var page = Open(Model());

        page.Select("GitHub");
        Tick();

        Assert.True(page.Has("copy-code"));
        Assert.False(Shown);
    }

    [Fact]
    public void The_notice_comes_and_goes_with_the_answers_of_the_server()
    {
        var page = Open(Model());
        page.Select("GitHub");
        Assert.False(Shown);

        _source.Clock = Ahead(-52);
        Tick();
        Assert.Contains("52 seconds slow", Notice);

        // The next measurement differs by a fraction: the text stays as it is.
        _source.Clock = Ahead(-52.7);
        Tick();
        Assert.Contains("52 seconds slow", Notice);

        _source.Clock = Ahead(0);
        Tick();
        Assert.False(Shown);
    }

    [Fact]
    public void The_notice_goes_when_the_clock_is_set_right()
    {
        _source.Clock = Ahead(-52);
        Open(Model()).Select("GitHub");
        Assert.True(Shown);

        _time.AdjustWallClock(TimeSpan.FromSeconds(52));
        Tick();

        Assert.False(Shown);
    }

    [Fact]
    public void The_list_of_codes_has_one_notice_above_it()
    {
        _source.Clock = Ahead(-52);
        var app = Model();
        var page = Open(app);

        page.Click(page.Entry("One-time codes"));

        Assert.Contains("52 seconds slow", Notice);
        Assert.Contains("GitHub", page.ById("codes").TextContent);
        _source.Clock = Ahead(0);
        Tick();
        Assert.False(Shown);
    }

    [Fact]
    public void The_tray_panel_has_it_with_the_codes_only()
    {
        _source.Clock = Ahead(-52);
        var app = Model();
        var page = Open(app, new TrayPanelView { App = app, Tray = new TrayViewModel(app), T = app.Text, OpenPalette = () => { } });
        Assert.False(Shown);

        page.Click("tray-codes");
        Assert.Contains("52 seconds slow", Notice);

        page.Click("tray-favorites");
        Assert.False(Shown);
    }

    [Theory]
    [InlineData("github", true)]
    [InlineData("mail", false)]
    public void The_palette_has_it_with_the_actions_of_an_item_that_has_a_code(string name, bool expected)
    {
        _source.Clock = Ahead(-52);
        var app = Model();
        var palette = new PaletteViewModel(app) { Query = name };
        var page = Open(app, new PaletteView { App = app, Palette = palette, T = app.Text });
        Assert.False(Shown);

        Assert.True(palette.OpenActions());
        page.Settle();

        Assert.Equal(expected, Shown);
    }

    [Fact]
    public void One_server_that_agrees_with_this_computer_clears_it()
    {
        var app = Model("en-US", _source, _other);
        Open(app);
        Assert.Null(app.ClockError);

        _source.Clock = Ahead(-52);
        Assert.Equal(-52, app.ClockError!.Value.TotalSeconds, 0.01);
        _other.Clock = Ahead(-51);
        Assert.Equal(-51, app.ClockError!.Value.TotalSeconds, 0.01);
        _other.Clock = Ahead(0);
        Assert.Null(app.ClockError);
    }

    [Theory]
    [InlineData("en-US", 1, "1 second fast")]
    [InlineData("en-US", -119, "119 seconds slow")]
    [InlineData("en-US", 120, "2 minutes fast")]
    [InlineData("en-US", -7200, "2 hours slow")]
    [InlineData("en-US", 86400 * 3, "3 days fast")]
    [InlineData("en-US", int.MinValue, "24,855 days slow")]
    [InlineData("vi-VN", -52, "chậm 52 giây")]
    [InlineData("vi-VN", 120, "nhanh 2 phút")]
    public void The_difference_is_told_in_fitting_units(string language, int seconds, string expected)
    {
        var app = Model(language);
        Open(app);

        Assert.EndsWith(expected, app.Text.ClockWrong(seconds), StringComparison.Ordinal);
    }

    [Fact]
    public void The_notice_in_Vietnamese()
    {
        _source.Clock = Ahead(-52);
        Open(Model("vi-VN")).Select("GitHub");

        Assert.Contains("Đồng hồ máy tính chậm 52 giây", Notice);
        Assert.Contains("Mã dùng một lần có thể bị từ chối", Notice);
        Assert.Contains("Sync now", Notice);
    }
}

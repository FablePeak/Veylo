using System.Globalization;
using AwAUI;
using Veylo.Services;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

/// <summary>Each screen opened on a Vietnamese Windows.</summary>
public sealed class VietnamesePageTests : IDisposable
{
    readonly TemporaryFolder _folder = new();
    PageHost? _page;

    public void Dispose()
    {
        _page?.Dispose();
        _folder.Dispose();
    }

    PageHost Open(IReadOnlyList<IVaultSource>? demo = null, bool saved = false)
    {
        var store = new AccountStore(_folder.Path, new MemorySecretStore(), new FakeProtector());
        if (saved) store.Save(TestAccounts.Saved());
        var app = new AppModel(new AppServices
        {
            Time = new FixedTimeProvider(),
            SystemCulture = CultureInfo.GetCultureInfo("vi-VN"),
            DemoSources = demo ?? [],
            Sessions = demo is null
                ? new Sessions.SessionServices
                {
                    Store = store,
                    MakeClient = (_, _) => throw new InvalidOperationException("These tests make no request."),
                }
                : null,
        });
        app.Start();
        return _page = new PageHost(app);
    }

    void Show(AppPhase phase)
    {
        _page!.App.Show(phase);
        _page.Settle();
    }

    [Fact]
    public void The_sign_in_screen()
    {
        var page = Open();

        Assert.Contains("Chào mừng trở lại", page.Text);
        Assert.Contains("Đăng nhập bằng thiết bị khác", page.Text);
    }

    [Theory]
    [InlineData("two-step", "Đăng nhập hai bước")]
    [InlineData("device", "Xác minh thiết bị này")]
    [InlineData("sso", "Mở khoá kho của bạn")]
    public void The_later_sign_in_steps(string step, string title)
    {
        var page = Open();

        Show(step switch
        {
            "two-step" => new AppPhase.TwoFactor(["0"]),
            "device" => new AppPhase.DeviceVerification(),
            _ => new AppPhase.SsoPassword("alex@example.com"),
        });

        Assert.Contains(title, page.Text);
    }

    [Fact]
    public void The_unlock_screen()
    {
        var page = Open(saved: true);

        Assert.Contains("Veylo đang khoá", page.Text);
        Assert.Contains("Mở khoá", page.Text);
    }

    [Fact]
    public void The_vault_and_an_item()
    {
        var vault = new FakeVaultSource();
        vault.Add("Mail", "1", "mail-secret");
        var page = Open(demo: [vault]);

        page.Select("Mail");

        Assert.Contains("Thông tin đăng nhập", page.Text);
        Assert.Contains("Thùng rác", page.Text);
        Assert.Contains("1 trong 1 mục", page.Text);
        Assert.Contains("Mật khẩu", page.ById("detail").TextContent);
    }

    [Theory]
    [InlineData(1240)]
    [InlineData(880)]
    public void Ssh_key_actions_fit_without_horizontal_scrolling(int width)
    {
        var page = Open(demo: [new FakeVaultSource()]);
        page.Click(page.Entry("Trình tạo"));
        page.Click("gen-mode-SshKey");

        page.Window.Resize(new Size(width, 820), 1.0);
        page.Settle();

        var panel = page.All().Single(e => e.HasClass("gen-main"));
        Assert.Equal(0, panel.ScrollController!.MaxOffset.X);
        Assert.True(page.ById("gen-save-key").GetBoundingClientRect().Right <= panel.GetBoundingClientRect().Right);
    }

    [Fact]
    public void The_settings_screen_and_a_change_back_to_English()
    {
        var page = Open(demo: [new FakeVaultSource()]);
        page.Click("settings");

        Assert.Contains("Ngôn ngữ", page.Text);
        Assert.Contains("Hiện biểu tượng website", page.Text);

        page.App.SetLanguage("en");
        page.Settle();

        Assert.Contains("Show website icons", page.Text);
    }
}

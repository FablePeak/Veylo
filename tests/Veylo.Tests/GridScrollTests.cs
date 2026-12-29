using System.Runtime;
using AwAUI.Css;
using Veylo.Icons;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

public sealed class GridScrollTests
{
    static PageHost Open(FakeVaultSource source, IconStore? icons = null, bool motion = false)
    {
        var app = new AppModel(new AppServices
        {
            Time = new FixedTimeProvider(),
            DemoSources = [source],
            Icons = icons,
            Clipboard = new FakeClipboard(),
        });
        app.Start();
        return new PageHost(app, motion: motion);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Sustained_scroll_releases_the_GC_mode_on_idle_or_unmount(bool stopBeforeClosing)
    {
        var source = new FakeVaultSource();
        for (var i = 0; i < 100; i++) source.Add($"Mail {i:D3}", $"mail-{i}");
        var original = GCSettings.LatencyMode;
        using (var page = Open(source))
        {
            var scroll = page.All().Single(e => e.HasClass("aw-datagrid")).ScrollController!;
            scroll.JumpTo(0, 42);
            page.Wait(TimeSpan.FromMilliseconds(500));
            Assert.Equal(original, GCSettings.LatencyMode);

            for (var i = 2; i <= 12; i++)
            {
                scroll.JumpTo(0, i * 42);
                page.Wait(TimeSpan.FromMilliseconds(50));
            }
            var expected = original == GCLatencyMode.Interactive ? GCLatencyMode.SustainedLowLatency : original;
            Assert.Equal(expected, GCSettings.LatencyMode);
            if (stopBeforeClosing)
            {
                page.Wait(TimeSpan.FromMilliseconds(500));
                Assert.Equal(original, GCSettings.LatencyMode);
            }
        }
        Assert.Equal(original, GCSettings.LatencyMode);
    }

    [Fact]
    public void Rows_scrolled_into_view_share_styles_after_the_page_opens()
    {
        var source = new FakeVaultSource();
        for (var i = 0; i < 250; i++)
            source.Add($"Mail {i:D3}", $"mail-{i}");

        using var page = Open(source, motion: true);
        page.Wait(TimeSpan.FromMilliseconds(500));
        var grid = page.All().Single(e => e.HasClass("aw-datagrid"));
        var scroll = grid.ScrollController!;
        // Without overscan both partially visible rows must still be mounted.
        scroll.JumpTo(0, scroll.MaxOffset.Y / 2 + 0.5);
        page.Settle();
        var header = page.All().Single(e => e.HasClass("aw-datagrid-header")).GetBoundingClientRect();
        var bounds = page.Rows().Select(row => row.GetBoundingClientRect()).OrderBy(box => box.Y).ToArray();
        Assert.True(bounds[0].Y <= header.Bottom + 1);
        Assert.True(bounds[^1].Bottom >= grid.GetBoundingClientRect().Y + scroll.ViewportSize.Height - 1);
        for (var i = 1; i < bounds.Length; i++)
            Assert.Equal(bounds[i - 1].Bottom, bounds[i].Y, 1.0);

        scroll.JumpTo(0, scroll.MaxOffset.Y);
        page.Settle();

        Assert.Contains("Mail 249", page.RowNames());
        // Only the rows have a unique vertical position. Keep those styles out of
        // AwAUI's matched cache without disabling sharing for their cells.
        var rows = page.Rows();
        Assert.All(rows, row => Assert.True(row.ComputedStyle!.Flags.HasFlag(ComputedStyleFlags.DependsOnContainer)));
        var common = rows[0].ComputedStyle!;
        Assert.All(page.All().Where(e => e.HasClass("aw-datagrid-cell")), cell =>
        {
            var style = cell.ComputedStyle!;
            Assert.False(style.IsAnimatedSample);
            Assert.False(style.Flags.HasFlag(ComputedStyleFlags.DependsOnContainer));
            Assert.Same(common.FontGroup, style.FontGroup);
            Assert.Same(common.TextGroup, style.TextGroup);
            Assert.Same(common.InteractionGroup, style.InteractionGroup);
        });
    }

    [Fact]
    public void Scrolling_uses_the_rows_again_and_shows_what_belongs_to_the_new_items()
    {
        var source = new FakeVaultSource();
        for (var i = 0; i < 300; i++)
        {
            source.Add(new VaultItem
            {
                Id = $"{i}", AccountId = source.Account.Id, Name = $"Mail {i:D3}", Host = $"site{i:D3}.test",
                Username = $"user{i:D3}", FolderName = i % 2 == 0 ? $"Work/F{i:D3}" : null, Favorite = i % 3 == 0,
            });
        }

        using var folder = new TemporaryFolder();
        using var store = new IconStore(folder.Path, new byte[32], (url, _) => Task.FromResult<byte[]?>(
            url.AbsolutePath.Contains("veylo-no-icon", StringComparison.Ordinal) ? null : IconStoreTests.Png(16)), () => true);
        using var page = Open(source, store);
        var scroll = page.All().Single(e => e.HasClass("aw-datagrid")).ScrollController!;
        page.WaitFor(() => page.Rows().All(HasIcon));
        page.Select("Mail 002");
        // The row with the focus keeps its element. Without it every row can be used again.
        page.ById("vault-search").Focus();
        scroll.JumpTo(0, 42 * 50);
        page.Settle();
        var before = page.Rows();

        scroll.JumpTo(0, 42 * 150);
        page.Settle();

        var rows = page.Rows();
        Assert.All(rows, row => Assert.Contains(row, before));
        Assert.All(rows, row =>
        {
            Assert.False(HasIcon(row)); // Not the one of the website that the row showed before.
            var texts = PageHost.Descendants(row).Where(e => e.HasClass("aw-datagrid-cell")).Select(e => e.TextContent.Trim()).ToArray();
            var i = int.Parse(texts[0].AsSpan(5));
            Assert.Equal($"user{i:D3}", texts[1]);
            Assert.Equal($"site{i:D3}.test", texts[2]);
            Assert.Equal(i % 2 == 0 ? $"F{i:D3}" : "", texts[3]);
            Assert.Equal(i % 3 == 0, PageHost.Descendants(row).Any(e => e.HasClass("name-star")));
            Assert.Equal("false", row.GetAttribute("data-selected"));
        });

        page.WaitFor(() => page.Rows().All(HasIcon));
        scroll.JumpTo(0, 0);
        page.Settle();
        Assert.All(page.Rows(), row => Assert.True(HasIcon(row)));
        var selected = Assert.Single(page.Rows(), row => row.GetAttribute("data-selected") == "true");
        Assert.StartsWith("Mail 002", selected.TextContent.Trim());

        static bool HasIcon(AwAUI.UI.Element row) => PageHost.Descendants(row).Any(e => e.HasClass("site"));
    }

    [Fact]
    public void A_delayed_row_uses_an_icon_loaded_elsewhere_and_honours_cache_clears()
    {
        var source = new FakeVaultSource();
        source.Add(new VaultItem { Id = "a", AccountId = source.Account.Id, Name = "Mail", Host = "mail.test" });
        source.Add(new VaultItem { Id = "b", AccountId = source.Account.Id, Name = "News", Host = "news.test" });
        using var folder = new TemporaryFolder();
        var downloads = 0;
        using var store = new IconStore(folder.Path, new byte[32], (url, _) =>
        {
            if (url.AbsolutePath.Contains("veylo-no-icon", StringComparison.Ordinal))
                return Task.FromResult<byte[]?>(null);
            downloads++;
            return Task.FromResult<byte[]?>(IconStoreTests.Png(16));
        }, () => true);
        using var page = Open(source, store);

        // Another view loads the first icon while both grid cells are still waiting.
        _ = store.RequestAsync("mail.test", source.Account.Environment);
        page.Settle();
        Assert.Equal(1, store.Count);
        page.Wait(TimeSpan.FromMilliseconds(500));
        Assert.Equal(2, downloads);
        Assert.All(page.Rows(), row => Assert.Contains(PageHost.Descendants(row), e => e.HasClass("site")));

        store.ClearMemory();
        page.Settle();
        Assert.DoesNotContain(page.All(), e => e.HasClass("site"));
    }

    [Fact]
    public void Fast_scrolling_only_requests_icons_for_rows_that_stay_in_the_grid()
    {
        var source = new FakeVaultSource();
        for (var i = 0; i < 50_000; i++)
        {
            var host = $"site{i:D5}.test";
            source.Add(new VaultItem { Id = host, AccountId = source.Account.Id, Name = host, Host = host });
        }

        using var folder = new TemporaryFolder();
        List<(string Host, int Thread)> requests = [];
        var thread = Environment.CurrentManagedThreadId;
        using var store = new IconStore(folder.Path, new byte[32], (url, _) =>
        {
            if (!url.AbsolutePath.Contains("veylo-no-icon", StringComparison.Ordinal))
                requests.Add((url.Segments[^2].TrimEnd('/'), Environment.CurrentManagedThreadId));
            return Task.FromResult<byte[]?>(null);
        }, () => true);
        using var page = Open(source, store);
        var grid = page.All().Single(e => e.HasClass("aw-datagrid"));
        var scroll = grid.ScrollController!;
        LoadIcons();
        requests.Clear();
        // One frame per jump, without settling timers between jumps.
        for (var i = 1; i <= 40; i++)
        {
            scroll.JumpTo(0, scroll.MaxOffset.Y * i / 40);
            page.Platform.RunFrame();
        }

        Assert.Empty(requests);
        LoadIcons();
        var rows = page.RowNames();
        Assert.InRange(rows.Length, 1, 30);
        Assert.Contains("site49999.test", rows);
        Assert.Equal(rows.Order(), requests.Select(r => r.Host).Order());
        Assert.All(requests, request => Assert.Equal(thread, request.Thread));

        // Clear while new rows are still waiting to subscribe.
        requests.Clear();
        scroll.JumpTo(0, scroll.MaxOffset.Y / 2);
        page.Settle();
        store.ClearMemory();
        page.Wait(TimeSpan.FromMilliseconds(500));
        Assert.Empty(requests);

        // The rows take turns, and a turn passes over another thread. The time after it is for a request too many.
        void LoadIcons()
        {
            page.WaitFor(() => requests.Count >= page.RowNames().Length);
            page.Wait(TimeSpan.FromMilliseconds(500));
        }
    }
}

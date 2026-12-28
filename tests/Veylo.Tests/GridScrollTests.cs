using Veylo.Icons;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

public sealed class GridScrollTests
{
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
        var app = new AppModel(new AppServices
        {
            Time = new FixedTimeProvider(),
            DemoSources = [source],
            Icons = store,
            Clipboard = new FakeClipboard(),
        });
        app.Start();
        using var page = new PageHost(app);
        var grid = page.All().Single(e => e.HasClass("aw-datagrid"));
        var scroll = grid.ScrollController!;
        page.Wait(TimeSpan.FromMilliseconds(500));
        requests.Clear();
        // One frame per jump, without settling timers between jumps.
        for (var i = 1; i <= 40; i++)
        {
            scroll.JumpTo(0, scroll.MaxOffset.Y * i / 40);
            page.Platform.RunFrame();
        }

        Assert.Empty(requests);
        page.Wait(TimeSpan.FromMilliseconds(500));
        var rows = page.RowNames();
        Assert.InRange(rows.Length, 1, 30);
        Assert.Contains("site49999.test", rows);
        Assert.Equal(rows.Order(), requests.Select(r => r.Host).Order());
        Assert.All(requests, request => Assert.Equal(thread, request.Thread));
    }
}

using System.Buffers.Binary;
using Veylo.Icons;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

public sealed class IconStoreTests : IDisposable
{
    readonly TemporaryFolder _folder = new();
    readonly byte[] _key = [.. Enumerable.Range(0, 32).Select(i => (byte)i)];
    readonly List<TaskCompletionSource<byte[]?>> _pending = [];
    int _downloads;
    bool _enabled = true;
    bool _holdIcons;
    bool _holdPlaceholder;

    public void Dispose() => _folder.Dispose();

    /// <summary>Enough of a PNG for its size to be read. Its pixels take width × height × 4 bytes.</summary>
    internal static byte[] Png(int side, byte mark = 0)
    {
        byte[] data = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 0, 0, 0, 0, 0, mark];
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16), side);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20), side);
        return data;
    }

    IconStore Store(int budget = IconStore.DefaultMemoryBudget, int side = 16) => new(
        _folder.Path + "/icons",
        _key,
        (url, _) =>
        {
            var probe = url.AbsolutePath.Contains("veylo-no-icon", StringComparison.Ordinal);
            if (!probe) _downloads++;
            if (probe ? _holdPlaceholder : _holdIcons)
            {
                var held = new TaskCompletionSource<byte[]?>();
                _pending.Add(held);
                return held.Task;
            }

            return Task.FromResult<byte[]?>(probe ? Png(16, mark: 99) : Png(side));
        },
        () => _enabled,
        budget);

    static Task Request(IconStore store, string host) => store.RequestAsync(host, TestAccounts.Server);

    string[] Files() => Directory.Exists(_folder.Path + "/icons") ? Directory.GetFiles(_folder.Path + "/icons") : [];

    async Task PendingAsync(int count)
    {
        while (_pending.Count < count) await Task.Yield();
    }

    [Fact]
    public void The_least_recently_used_icon_leaves_memory_and_comes_back_from_the_encrypted_disk() => UiThread.Run(async () =>
    {
        // Room for two 16 x 16 icons.
        using var store = Store(budget: 2048);
        await Request(store, "a.test");
        await Request(store, "b.test");
        Assert.NotNull(store.Get("a.test"));
        await Request(store, "c.test");

        Assert.Null(store.Get("b.test"));
        Assert.NotNull(store.Get("a.test"));
        Assert.True(store.MemoryCost <= store.MemoryBudget);
        Assert.Equal(3, Files().Length);
        Assert.All(Files(), file => Assert.DoesNotContain(".test", System.IO.Path.GetFileName(file)));
        Assert.NotEqual(Png(16), File.ReadAllBytes(store.FileFor("a.test")));

        await Request(store, "b.test");
        Assert.Equal(Png(16), store.Get("b.test"));
        Assert.Equal(3, _downloads);

        store.ClearMemory();
        Assert.Equal((0, 0, 3), (store.Count, store.MemoryCost, Files().Length));
        await Request(store, "b.test");
        Assert.NotNull(store.Get("b.test"));
        Assert.Equal(3, _downloads);

        store.Clear();
        Assert.Empty(Files());
    });

    [Fact]
    public void Clearing_rejects_a_late_answer_and_keeps_the_request_that_replaced_it() => UiThread.Run(async () =>
    {
        _holdIcons = true;
        using var store = Store();
        var old = Request(store, "a.test");
        await PendingAsync(1);
        store.ClearMemory();
        var replacement = Request(store, "a.test");
        await PendingAsync(2);

        _pending[0].SetResult(Png(16));
        await old;

        Assert.Equal(0, store.Count);
        Assert.Empty(Files());
        Assert.Same(replacement, Request(store, "a.test"));

        _pending[1].SetResult(Png(16));
        await replacement;
        Assert.Equal(1, store.Count);
    });

    [Fact]
    public void A_busy_grid_skips_rows_removed_or_locked_while_waiting_for_a_slot() => UiThread.Run(async () =>
    {
        using var store = Store();
        _holdIcons = true;
        var loads = Enumerable.Range(0, IconStore.MaxRowLoads)
            .Select(i => store.RequestForRowAsync($"host{i}.test", TestAccounts.Server, CancellationToken.None))
            .ToArray();
        await PendingAsync(loads.Length);

        using var removed = new CancellationTokenSource();
        var skipped = store.RequestForRowAsync("gone.test", TestAccounts.Server, removed.Token);
        var waiting = store.RequestForRowAsync("visible.test", TestAccounts.Server, CancellationToken.None);
        var locked = store.RequestForRowAsync("locked.test", TestAccounts.Server, CancellationToken.None);
        removed.Cancel();
        await skipped;
        Assert.Equal(IconStore.MaxRowLoads, _downloads);

        _pending[0].SetResult(null);
        await PendingAsync(loads.Length + 1);
        Assert.Equal(IconStore.MaxRowLoads + 1, _downloads);
        store.ClearMemory();
        foreach (var held in _pending.Skip(1)) held.SetResult(null);
        await Task.WhenAll(loads);
        await Task.WhenAll(waiting, locked);
        Assert.Equal(IconStore.MaxRowLoads + 1, _downloads);
        Assert.Equal(0, store.Count);
    });

    [Fact]
    public void Many_hosts_stay_within_the_budget_and_turning_icons_off_hides_them() => UiThread.Run(async () =>
    {
        using var store = Store(side: 64);
        Assert.Equal(6 * 1024 * 1024, store.MemoryBudget);
        for (var i = 0; i < 1_000; i++)
        {
            await Request(store, $"host{i}.test");
            Assert.True(store.MemoryCost <= store.MemoryBudget);
        }

        Assert.True(store.Count < 1_000);
        _enabled = false;
        Assert.Null(store.Get("host999.test"));
    });

    [Fact]
    public void Turning_icons_off_drops_an_answer_on_the_way_without_writing_it() => UiThread.Run(async () =>
    {
        _holdIcons = true;
        using var store = Store();
        var request = Request(store, "a.test");
        await PendingAsync(1);
        _enabled = false;

        _pending[0].SetResult(Png(16));
        await request;

        Assert.Equal(0, store.Count);
        Assert.Empty(Files());
    });

    [Fact]
    public void An_icon_larger_than_the_budget_is_saved_but_not_kept() => UiThread.Run(async () =>
    {
        using var store = Store(budget: 512);
        await Request(store, "a.test");
        await Request(store, "a.test");

        Assert.Equal((0, 0), (store.Count, store.MemoryCost));
        Assert.Single(Files());
    });

    [Fact]
    public void Clearing_while_the_placeholder_is_awaited_drops_the_icon() => UiThread.Run(async () =>
    {
        _holdPlaceholder = true;
        using var store = Store();
        var request = Request(store, "a.test");
        await PendingAsync(1);
        store.ClearMemory();

        _pending[0].SetResult(Png(16, mark: 99));
        await request;

        Assert.Equal(0, store.Count);
        Assert.Empty(Files());
    });

    [Fact]
    public void The_server_placeholder_is_not_shown_and_not_asked_for_again() => UiThread.Run(async () =>
    {
        var asked = 0;
        using var store = new IconStore(
            _folder.Path + "/icons", _key,
            (url, _) =>
            {
                if (!url.AbsolutePath.Contains("veylo-no-icon", StringComparison.Ordinal)) asked++;
                return Task.FromResult<byte[]?>(Png(16, mark: 99));
            },
            () => true);

        await Request(store, "a.test");
        await Request(store, "a.test");

        Assert.Equal((0, 1), (store.Count, asked));
        Assert.Empty(Files());
    });

    [Theory]
    [InlineData("Example.com", "https://vault.example.test/icons/example.com/icon.png")]
    [InlineData("../admin", "https://vault.example.test/icons/..admin/icon.png")]
    [InlineData("a b/c?d=1", "https://vault.example.test/icons/abcd1/icon.png")]
    public void The_address_is_the_account_server_icon_service(string host, string expected) =>
        Assert.Equal(expected, IconStore.Url(host, TestAccounts.Server)?.AbsoluteUri);

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("/?")]
    public void A_host_with_nothing_usable_has_no_address(string host) =>
        Assert.Null(IconStore.Url(host, TestAccounts.Server));
}

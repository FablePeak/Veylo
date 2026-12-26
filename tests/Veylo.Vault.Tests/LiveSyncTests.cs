using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace Veylo.Vault.Tests;

/// <summary>Upstream LiveChangeTests, and <c>messagePackFraming</c> of its EnvironmentTests.</summary>
public class LiveChangeTests
{
    private static byte[] Ping => LiveSync.PingFrame.ToArray();

    // A tiny MessagePack writer for frames like the notifications hub sends.
    private static byte[] Number(int value) =>
        value is >= 0 and < 128 ? [(byte)value] : [0xd2, (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    private static byte[] Text(string text) => [(byte)(0xa0 | Encoding.UTF8.GetByteCount(text)), .. Encoding.UTF8.GetBytes(text)];

    private static byte[] Array(params byte[][] items) => [(byte)(0x90 | items.Length), .. items.SelectMany(item => item)];

    private static byte[] Map(params (string Key, byte[] Value)[] entries) =>
        [(byte)(0x80 | entries.Length), .. entries.SelectMany(entry => (byte[])[.. Text(entry.Key), .. entry.Value])];

    private static readonly byte[] s_nil = [0xc0];

    /// <summary>Extension type -1 (a timestamp), eight bytes.</summary>
    private static readonly byte[] s_timestamp = [0xd7, 0xff, 1, 1, 1, 1, 1, 1, 1, 1];

    private static byte[] Frame(byte[] body)
    {
        Assert.True(body.Length < 128);
        return [(byte)body.Length, .. body];
    }

    internal static byte[] Notification(int type, string id = "c1") => Frame(Array(
        Number(1), Map(), s_nil, Text("ReceiveMessage"),
        Array(Map(
            ("ContextId", Text("dev")), ("Type", Number(type)),
            ("Payload", Map(("Id", Text(id)), ("UserId", Text("u")), ("RevisionDate", s_timestamp)))))));

    [Theory]
    [InlineData(0)] // Updated.
    [InlineData(1)] // Created.
    [InlineData(2)] // Login deleted.
    [InlineData(9)] // Cipher deleted.
    public void One_item_changes(int type)
    {
        Assert.Equal([new LiveChange.Item("abc")], LiveSync.Changes(Notification(type, "abc")));
    }

    [Theory]
    [InlineData(5)] // The whole vault.
    [InlineData(7)] // A folder was created.
    public void Everything_else_syncs(int type)
    {
        Assert.Equal([new LiveChange.Other()], LiveSync.Changes(Notification(type)));
    }

    [Fact]
    public void An_unreadable_frame_syncs_and_a_ping_says_nothing()
    {
        Assert.Equal([new LiveChange.Other()], LiveSync.Changes([.. Ping, 0x03, 0x93, 0x01, 0x80]));
        Assert.Empty(LiveSync.Changes(Ping));
        Assert.Empty(LiveSync.Changes([.. Ping, .. Ping]));
        Assert.Equal([new LiveChange.Item("x")], LiveSync.Changes([.. Ping, .. Notification(0, "x")]));
    }

    [Theory]
    [InlineData(new byte[] { 0x00 })] // A frame of no length.
    [InlineData(new byte[] { 0x10, 0x91 })] // Cut short.
    [InlineData(new byte[] { 0xff, 0xff, 0xff, 0xff, 0xff, 0x01 })] // A length that cannot be.
    public void A_broken_length_ends_the_reading(byte[] data)
    {
        Assert.Empty(LiveSync.Changes(data));
    }

    [Theory]
    [InlineData(new byte[] { 0x05, 0xdd, 0xff, 0xff, 0xff, 0xff })] // Far more items than there are bytes.
    [InlineData(new byte[] { 0x01, 0xc1 })] // Never used in MessagePack.
    public void Nonsense_inside_a_frame_is_only_a_change(byte[] data)
    {
        Assert.Equal([new LiveChange.Other()], LiveSync.Changes(data));
    }

    [Fact]
    public void Deep_nesting_is_refused()
    {
        byte[] body = [.. Enumerable.Repeat((byte)0x91, 100), 0xc0];

        Assert.Equal([new LiveChange.Other()], LiveSync.Changes(Frame(body)));
    }

    [Theory]
    [InlineData("https://vault.example.test/", "wss://vault.example.test/notifications/hub?access_token=a%2Bb")]
    [InlineData("http://192.168.1.5:8080/bw/", "ws://192.168.1.5:8080/bw/notifications/hub?access_token=a%2Bb")]
    public void The_hub_address_carries_the_token(string server, string hub)
    {
        Assert.Equal(hub, LiveSync.HubAddress(new ServerEnvironment.SelfHosted(new Uri(server)), "a+b").AbsoluteUri);
    }
}

public class LiveSyncTests
{
    private static SocketConnector Connect(Queue<Func<FakeSocket>> attempts) =>
        (_, _) => Task.FromResult<WebSocket>(attempts.Dequeue()());

    [Fact]
    public async Task It_shakes_hands_reports_changes_and_pings()
    {
        var socket = new FakeSocket().Acknowledging();
        var time = new ManualTime();
        var changes = Channel.CreateUnbounded<IReadOnlyList<LiveChange>>();
        var live = new LiveSync((_, _) => Task.FromResult<WebSocket>(socket), list => changes.Writer.TryWrite(list), time);

        await live.StartAsync();
        Assert.Equal("{\"protocol\":\"messagepack\",\"version\":1}\u001e", Encoding.UTF8.GetString(await socket.SentAsync()));
        socket.Deliver(LiveSync.PingFrame.ToArray());
        socket.Deliver(LiveChangeTests.Notification(0, "changed"));
        time.Advance(TimeSpan.FromSeconds(15));

        Assert.Equal([new LiveChange.Item("changed")], await changes.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(LiveSync.PingFrame.ToArray(), await socket.SentAsync());
        await live.DisposeAsync();
        Assert.True(socket.Disposed);
    }

    [Fact]
    public async Task A_refused_upgrade_is_tried_again_without_a_proxy()
    {
        var tried = new List<bool>();
        var socket = new FakeSocket().Acknowledging();
        var live = new LiveSync(
            (direct, _) =>
            {
                tried.Add(direct);
                return direct ? Task.FromResult<WebSocket>(socket) : Task.FromException<WebSocket>(new WebSocketException("refused"));
            },
            _ => { });

        await live.StartAsync();

        Assert.Equal([false, true], tried);
        await live.DisposeAsync();
    }

    [Fact]
    public async Task A_hub_that_closes_instead_of_answering_fails_the_start()
    {
        var first = new FakeSocket();
        var second = new FakeSocket();
        first.Drop();
        second.Drop();
        var live = new LiveSync(Connect(new Queue<Func<FakeSocket>>([() => first, () => second])), _ => { });

        await Assert.ThrowsAsync<WebSocketException>(() => live.StartAsync());

        Assert.True(first.Disposed && second.Disposed);
        await live.DisposeAsync();
    }
}

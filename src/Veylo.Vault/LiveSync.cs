using System.Net.Security;
using System.Net.WebSockets;

namespace Veylo.Vault;

/// <summary>What a notification says changed.</summary>
public closed record LiveChange
{
    /// <summary>One item was created, updated or deleted: fetching just it is enough.</summary>
    public sealed record Item(string Id) : LiveChange;

    /// <summary>Anything else (folders, organizations, settings, many items, or an unreadable message): sync.</summary>
    public sealed record Other : LiveChange;
}

/// <summary>Opens the socket of a live connection; with <paramref name="direct"/>, without a proxy.</summary>
public delegate Task<WebSocket> SocketConnector(bool direct, CancellationToken cancel);

/// <summary>
/// Listens on the server's SignalR notifications hub (MessagePack protocol) and reports whenever the vault changes
/// elsewhere.
/// </summary>
public sealed class LiveSync : IAsyncDisposable
{
    /// <summary>SignalR's record separator ends the JSON handshake.</summary>
    private const string Handshake = "{\"protocol\":\"messagepack\",\"version\":1}\u001e";

    /// <summary>Far above any notification; a message beyond it is not one.</summary>
    private const int MaxMessage = 1 << 20;

    private static readonly TimeSpan s_pingPeriod = TimeSpan.FromSeconds(15);

    private readonly SocketConnector _connect;
    private readonly Action<IReadOnlyList<LiveChange>> _onChange;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _stop = new();
    private WebSocket? _socket;
    private Task _loops = Task.CompletedTask;

    /// <param name="onChange">Called on a background thread.</param>
    public LiveSync(SocketConnector connect, Action<IReadOnlyList<LiveChange>> onChange, TimeProvider? time = null)
    {
        _connect = connect;
        _onChange = onChange;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The MessagePack ping: length 2, one array holding 6.</summary>
    public static ReadOnlyMemory<byte> PingFrame { get; } = new byte[] { 0x02, 0x91, 0x06 };

    /// <summary>A connector for the hub of an account's server.</summary>
    /// <param name="headers">The extra headers of the server, as on every other request to it.</param>
    public static SocketConnector Connector(
        ServerEnvironment environment,
        string accessToken,
        IReadOnlyDictionary<string, string>? headers = null,
        RemoteCertificateValidationCallback? certificates = null)
    {
        var address = HubAddress(environment, accessToken);
        return async (direct, cancel) =>
        {
            var socket = new ClientWebSocket();
            try
            {
                foreach (var (name, value) in headers ?? new Dictionary<string, string>())
                {
                    socket.Options.SetRequestHeader(name, value);
                }

                if (certificates is not null)
                {
                    socket.Options.RemoteCertificateValidationCallback = certificates;
                }

                if (direct)
                {
                    socket.Options.Proxy = null;
                }

                await socket.ConnectAsync(address, cancel);
                return socket;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        };
    }

    /// <summary>Connects and starts listening. Some proxies break WebSocket upgrades, so a failure is retried once directly.</summary>
    /// <exception cref="WebSocketException">Neither way connected.</exception>
    public async Task StartAsync(CancellationToken cancel = default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel, _stop.Token);
        WebSocket socket;
        try
        {
            socket = await HandshakeAsync(direct: false, linked.Token);
        }
        catch (Exception error) when (error is WebSocketException or HttpRequestException)
        {
            socket = await HandshakeAsync(direct: true, linked.Token);
        }

        _socket = socket;
        _loops = Task.WhenAll(ReceiveAsync(socket, _stop.Token), PingAsync(socket, _stop.Token));
    }

    public async ValueTask DisposeAsync()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        await _stop.CancelAsync();
        _socket?.Abort();
        await _loops;
        _socket?.Dispose();
    }

    /// <summary>
    /// Splits varint-length-prefixed MessagePack frames and reads each: pings say nothing; an invocation about one
    /// item names it; anything else, or anything unreadable, means a full sync, to be safe.
    /// </summary>
    public static IReadOnlyList<LiveChange> Changes(ReadOnlySpan<byte> data)
    {
        var changes = new List<LiveChange>();
        while (!data.IsEmpty)
        {
            long length = 0;
            var shift = 0;
            while (!data.IsEmpty && shift < 35)
            {
                var next = data[0];
                data = data[1..];
                length |= (long)(next & 0x7f) << shift;
                shift += 7;
                if ((next & 0x80) == 0)
                {
                    break;
                }
            }

            if (length <= 0 || length > data.Length)
            {
                break;
            }

            var frame = data[..(int)length];
            data = data[(int)length..];
            if (!frame.SequenceEqual(PingFrame.Span[1..]))
            {
                changes.Add(Change(frame));
            }
        }

        return changes;
    }

    internal static Uri HubAddress(ServerEnvironment environment, string accessToken)
    {
        var hub = environment.NotificationsUrl;
        return new UriBuilder(hub)
        {
            Scheme = hub.Scheme == Uri.UriSchemeHttp ? Uri.UriSchemeWs : Uri.UriSchemeWss,
            Port = hub.IsDefaultPort ? -1 : hub.Port,
            Query = "access_token=" + Uri.EscapeDataString(accessToken),
        }.Uri;
    }

    /// <summary><c>[1, headers, invocationId, "ReceiveMessage", [{ContextId, Type, Payload: {Id, …}}]]</c></summary>
    private static LiveChange Change(ReadOnlySpan<byte> frame)
    {
        // Bitwarden's push types for one item: cipher updated, created, login deleted, cipher deleted.
        if (new MessagePackReader(frame).Read() is Packed.Items { Values: [Packed.Integer { Value: 1 }, _, _, _, Packed.Items { Values: [Packed.Table notification, ..] }, ..] }
            && notification.Values.GetValueOrDefault("Type") is Packed.Integer { Value: 0 or 1 or 2 or 9 }
            && notification.Values.GetValueOrDefault("Payload") is Packed.Table payload
            && payload.Values.GetValueOrDefault("Id") is Packed.Text id)
        {
            return new LiveChange.Item(id.Value);
        }

        return new LiveChange.Other();
    }

    private async Task<WebSocket> HandshakeAsync(bool direct, CancellationToken cancel)
    {
        var socket = await _connect(direct, cancel);
        try
        {
            await socket.SendAsync(System.Text.Encoding.UTF8.GetBytes(Handshake).AsMemory(), WebSocketMessageType.Text, true, cancel);
            // The answer is "{}" and the separator.
            if (await ReadMessageAsync(socket, new byte[4096], cancel) is null)
            {
                throw new WebSocketException(WebSocketError.ConnectionClosedPrematurely);
            }

            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>One whole message and its type; null when the connection closes or the message is too large.</summary>
    private static async Task<(WebSocketMessageType Type, byte[] Data)?> ReadMessageAsync(
        WebSocket socket, byte[] buffer, CancellationToken cancel)
    {
        using var message = new MemoryStream();
        while (true)
        {
            var part = await socket.ReceiveAsync(buffer.AsMemory(), cancel);
            if (part.MessageType == WebSocketMessageType.Close || message.Length + part.Count > MaxMessage)
            {
                return null;
            }

            message.Write(buffer, 0, part.Count);
            if (part.EndOfMessage)
            {
                return (part.MessageType, message.ToArray());
            }
        }
    }

    private async Task ReceiveAsync(WebSocket socket, CancellationToken cancel)
    {
        var buffer = new byte[16 * 1024];
        try
        {
            while (await ReadMessageAsync(socket, buffer, cancel) is { } message)
            {
                if (message.Type == WebSocketMessageType.Binary && Changes(message.Data) is { Count: > 0 } changes)
                {
                    _onChange(changes);
                }
            }
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            // A lost connection is covered by the periodic sync.
        }
    }

    private async Task PingAsync(WebSocket socket, CancellationToken cancel)
    {
        try
        {
            using var timer = new PeriodicTimer(s_pingPeriod, _time);
            while (await timer.WaitForNextTickAsync(cancel) && socket.State == WebSocketState.Open)
            {
                await socket.SendAsync(PingFrame, WebSocketMessageType.Binary, true, cancel);
            }
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The receive side ends with the connection.
        }
    }
}

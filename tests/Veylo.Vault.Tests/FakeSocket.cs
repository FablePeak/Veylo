using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace Veylo.Vault.Tests;

/// <summary>A hub connection in memory: the test sends what the server would, and reads what the client sent.</summary>
internal sealed class FakeSocket : WebSocket
{
    private readonly Channel<(WebSocketMessageType Type, byte[] Data)> _incoming =
        Channel.CreateUnbounded<(WebSocketMessageType, byte[])>();

    private readonly Channel<byte[]> _sent = Channel.CreateUnbounded<byte[]>();

    private WebSocketState _state = WebSocketState.Open;

    public override WebSocketCloseStatus? CloseStatus => null;

    public override string? CloseStatusDescription => null;

    public override WebSocketState State => _state;

    public override string? SubProtocol => null;

    public bool Disposed { get; private set; }

    /// <summary>Queues the hub's answer to the handshake.</summary>
    public FakeSocket Acknowledging()
    {
        Deliver(Encoding.UTF8.GetBytes("{}\u001e"), WebSocketMessageType.Text);
        return this;
    }

    public void Deliver(byte[] data, WebSocketMessageType type = WebSocketMessageType.Binary) => _incoming.Writer.TryWrite((type, data));

    public void Drop() => _incoming.Writer.TryComplete();

    /// <summary>The next message the client sent.</summary>
    public async Task<byte[]> SentAsync() => await _sent.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

    public override async ValueTask<ValueWebSocketReceiveResult> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (!await _incoming.Reader.WaitToReadAsync(cancellationToken) || !_incoming.Reader.TryRead(out var message))
        {
            return new ValueWebSocketReceiveResult(0, WebSocketMessageType.Close, true);
        }

        message.Data.CopyTo(buffer);
        return new ValueWebSocketReceiveResult(message.Data.Length, message.Type, true);
    }

    public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public override ValueTask SendAsync(
        ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
    {
        _sent.Writer.TryWrite(buffer.ToArray());
        return ValueTask.CompletedTask;
    }

    public override Task SendAsync(
        ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
    {
        _sent.Writer.TryWrite([.. buffer]);
        return Task.CompletedTask;
    }

    public override void Abort()
    {
        _state = WebSocketState.Aborted;
        _incoming.Writer.TryComplete();
    }

    public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public override void Dispose() => Disposed = true;
}

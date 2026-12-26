using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace Veylo.Bridge;

/// <summary>
/// The named pipe between the browser host and the app. Only this user can open it, and each side checks that the
/// program at the other end is the expected file. That keeps out other users and other programs that would open the
/// pipe themselves. It does not stop malware that runs as the same user: it can start the host, or write into either
/// process.
/// </summary>
[SupportedOSPlatform("windows")]
public static class BridgePipe
{
    public const string AppFileName = "Veylo.Desktop.exe";

    public static string Name
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return "veylo.browser." + identity.User?.Value;
        }
    }

    /// <summary>Sends one request to the app.</summary>
    /// <returns>Null when the app does not listen, or what listens is not the app.</returns>
    public static async Task<byte[]?> SendAsync(
        string pipeName, string appPath, ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var pipe = new NamedPipeClientStream(
                ".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(TimeSpan.FromSeconds(1), cancellationToken);
            if (PeerProcess.ServerOf(pipe.SafePipeHandle) is not { } app
                || !PeerProcess.IsSameFile(PeerProcess.PathOf(app), appPath))
            {
                return null;
            }

            PeerProcess.AllowForeground(app);
            await Frames.WriteAsync(pipe, bigEndian: true, request, cancellationToken);
            return await Frames.ReadAsync(pipe, bigEndian: true, Frames.PipeLimit, cancellationToken);
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>The app's end of <see cref="BridgePipe"/>. It answers each connection on its own.</summary>
[SupportedOSPlatform("windows")]
public sealed class BridgeServer : IDisposable
{
    /// <summary>A client that connects and says nothing is dropped.</summary>
    static readonly TimeSpan RequestLimit = TimeSpan.FromSeconds(30);

    readonly string _name;
    readonly string _hostPath;
    readonly Func<byte[], CancellationToken, Task<byte[]>> _answer;
    readonly CancellationTokenSource _stop = new();

    BridgeServer(string name, string hostPath, Func<byte[], CancellationToken, Task<byte[]>> answer)
    {
        _name = name;
        _hostPath = hostPath;
        _answer = answer;
    }

    /// <param name="hostPath">The one program whose requests are answered.</param>
    /// <returns>Null when the pipe's name is taken: another copy of the app, or another program, already listens.</returns>
    public static BridgeServer? Start(string name, string hostPath, Func<byte[], CancellationToken, Task<byte[]>> answer)
    {
        var server = new BridgeServer(name, hostPath, answer);
        try
        {
            var first = server.MakeInstance(PipeOptions.FirstPipeInstance);
            _ = server.AcceptAsync(first);
            return server;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            server.Dispose();
            return null;
        }
    }

    NamedPipeServerStream MakeInstance(PipeOptions extra = PipeOptions.None) => new(
        _name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | extra);

    // There is always an instance waiting while the server runs, so the name stays ours.
    async Task AcceptAsync(NamedPipeServerStream pipe)
    {
        var stop = _stop.Token;
        try
        {
            while (true)
            {
                var arrived = true;
                try
                {
                    await pipe.WaitForConnectionAsync(stop);
                }
                catch (IOException)
                {
                    // A client that connected and left before we looked. The next one is still to be answered.
                    arrived = false;
                }

                var connected = pipe;
                pipe = MakeInstance();
                if (arrived) _ = ServeAsync(connected, stop);
                else await connected.DisposeAsync();
            }
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            // Stopped.
        }
        finally
        {
            await pipe.DisposeAsync();
        }
    }

    async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken stop)
    {
        await using var owned = pipe;
        try
        {
            if (PeerProcess.ClientOf(pipe.SafePipeHandle) is not { } client
                || !PeerProcess.IsSameFile(PeerProcess.PathOf(client), _hostPath))
            {
                return;
            }

            while (true)
            {
                byte[]? request;
                using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop))
                {
                    limit.CancelAfter(RequestLimit);
                    request = await Frames.ReadAsync(pipe, bigEndian: true, Frames.PipeLimit, limit.Token);
                }

                if (request is null) return;
                var reply = await _answer(request, stop);
                await Frames.WriteAsync(pipe, bigEndian: true, reply, stop);
            }
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The other side went away.
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}

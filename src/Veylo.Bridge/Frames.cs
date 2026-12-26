using System.Buffers.Binary;

namespace Veylo.Bridge;

/// <summary>
/// Messages as a length of four bytes and then the message. The browser writes the length little-endian, the pipe
/// between the host and the app big-endian.
/// </summary>
public static class Frames
{
    /// <summary>The most a browser takes from a host.</summary>
    public const int BrowserReplyLimit = 1024 * 1024;

    public const int PipeLimit = 8 * 1024 * 1024;

    /// <returns>Null at the end of the stream, for a length of 0 or over <paramref name="limit"/>, or half a message.</returns>
    public static async Task<byte[]?> ReadAsync(
        Stream stream, bool bigEndian, int limit, CancellationToken cancellationToken = default)
    {
        var header = new byte[4];
        if (await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken) < 4)
        {
            return null;
        }

        var length = bigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(header)
            : BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (length == 0 || length > limit) return null;

        var body = new byte[length];
        var read = await stream.ReadAtLeastAsync(body, body.Length, throwOnEndOfStream: false, cancellationToken);
        return read == body.Length ? body : null;
    }

    public static async Task WriteAsync(
        Stream stream, bool bigEndian, ReadOnlyMemory<byte> body, CancellationToken cancellationToken = default)
    {
        var header = new byte[4];
        if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(header, (uint)body.Length);
        else BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)body.Length);
        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(body, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }
}

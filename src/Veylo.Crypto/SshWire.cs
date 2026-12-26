using System.Buffers.Binary;
using System.Text;

namespace Veylo.Crypto;

/// <summary>SSH wire encoding (RFC 4251 §5): uint32, string, mpint.</summary>
internal ref struct SshReader(ReadOnlySpan<byte> data)
{
    private ReadOnlySpan<byte> _rest = data;

    public uint UInt32() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));

    public ReadOnlySpan<byte> String()
    {
        var length = UInt32();
        return length <= (uint)_rest.Length ? Take((int)length) : throw new SshKeyException(new SshKeyError.Malformed());
    }

    public string Text() => Encoding.UTF8.GetString(String());

    /// <summary>An mpint as an unsigned big-endian magnitude (leading zeros stripped).</summary>
    public ReadOnlySpan<byte> MPInt() => String().TrimStart((byte)0);

    public readonly bool IsAtEnd => _rest.IsEmpty;

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count > _rest.Length)
        {
            throw new SshKeyException(new SshKeyError.Malformed());
        }

        var taken = _rest[..count];
        _rest = _rest[count..];
        return taken;
    }
}

internal sealed class SshWriter
{
    private readonly List<byte> _data = [];

    public byte[] ToArray() => [.. _data];

    public int Length => _data.Count;

    public void Byte(byte value) => _data.Add(value);

    public void Raw(ReadOnlySpan<byte> bytes) => _data.AddRange(bytes);

    public void UInt32(uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
        _data.AddRange(buffer);
    }

    public void String(ReadOnlySpan<byte> value)
    {
        UInt32((uint)value.Length);
        _data.AddRange(value);
    }

    public void String(string value) => String(Encoding.UTF8.GetBytes(value));
}

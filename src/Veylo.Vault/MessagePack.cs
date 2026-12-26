using System.Buffers.Binary;
using System.Text;

namespace Veylo.Vault;

/// <summary>A MessagePack value, as far as notifications need it.</summary>
internal closed record Packed
{
    public sealed record Nil : Packed;

    public sealed record Flag(bool Value) : Packed;

    public sealed record Integer(long Value) : Packed;

    public sealed record Real(double Value) : Packed;

    public sealed record Text(string Value) : Packed;

    public sealed record Blob(byte[] Value) : Packed;

    public sealed record Items(IReadOnlyList<Packed> Values) : Packed;

    public sealed record Table(IReadOnlyDictionary<string, Packed> Values) : Packed;

    /// <summary>An extension type, such as a timestamp. Its content is skipped.</summary>
    public sealed record Extension : Packed;
}

/// <summary>Just enough MessagePack to read SignalR notifications.</summary>
internal ref struct MessagePackReader(ReadOnlySpan<byte> bytes)
{
    private const int MaxDepth = 32;

    private ReadOnlySpan<byte> _rest = bytes;
    private int _depth;

    /// <summary>The next value, or null when the input is cut short or not MessagePack.</summary>
    public Packed? Read()
    {
        if (!Take(1, out var head))
        {
            return null;
        }

        var tag = head[0];
        return tag switch
        {
            <= 0x7f => new Packed.Integer(tag),
            <= 0x8f => ReadTable(tag & 0x0f),
            <= 0x9f => ReadItems(tag & 0x0f),
            <= 0xbf => ReadText(tag & 0x1f),
            0xc0 => new Packed.Nil(),
            0xc2 => new Packed.Flag(false),
            0xc3 => new Packed.Flag(true),
            0xc4 or 0xc5 or 0xc6 => Number(1 << (tag - 0xc4)) is { } length && Take(length, out var blob) ? new Packed.Blob(blob.ToArray()) : null,
            0xc7 or 0xc8 or 0xc9 => Number(1 << (tag - 0xc7)) is { } length && Take(length + 1, out _) ? new Packed.Extension() : null,
            0xca => Take(4, out var single) ? new Packed.Real(BinaryPrimitives.ReadSingleBigEndian(single)) : null,
            0xcb => Take(8, out var wide) ? new Packed.Real(BinaryPrimitives.ReadDoubleBigEndian(wide)) : null,
            0xcc or 0xcd or 0xce or 0xcf => Number(1 << (tag - 0xcc)) is { } unsigned ? new Packed.Integer((long)unsigned) : null,
            0xd0 => Number(1) is { } n ? new Packed.Integer((sbyte)n) : null,
            0xd1 => Number(2) is { } n ? new Packed.Integer((short)n) : null,
            0xd2 => Number(4) is { } n ? new Packed.Integer((int)n) : null,
            0xd3 => Number(8) is { } n ? new Packed.Integer((long)n) : null,
            0xd4 or 0xd5 or 0xd6 or 0xd7 or 0xd8 => Take((1UL << (tag - 0xd4)) + 1, out _) ? new Packed.Extension() : null,
            0xd9 or 0xda or 0xdb => Number(1 << (tag - 0xd9)) is { } length ? ReadText(length) : null,
            0xdc or 0xdd => Number(tag == 0xdc ? 2 : 4) is { } count ? ReadItems(count) : null,
            0xde or 0xdf => Number(tag == 0xde ? 2 : 4) is { } count ? ReadTable(count) : null,
            >= 0xe0 => new Packed.Integer((sbyte)tag),
            _ => null, // 0xc1 is never used.
        };
    }

    private bool Take(ulong count, out ReadOnlySpan<byte> taken)
    {
        if (count > (ulong)_rest.Length)
        {
            taken = default;
            return false;
        }

        taken = _rest[..(int)count];
        _rest = _rest[(int)count..];
        return true;
    }

    private bool Take(int count, out ReadOnlySpan<byte> taken) => Take((ulong)count, out taken);

    /// <summary>A big-endian unsigned number of <paramref name="size"/> bytes.</summary>
    private ulong? Number(int size)
    {
        if (!Take(size, out var digits))
        {
            return null;
        }

        ulong number = 0;
        foreach (var digit in digits)
        {
            number = (number << 8) | digit;
        }

        return number;
    }

    private Packed? ReadText(ulong length) => Take(length, out var text) ? new Packed.Text(Encoding.UTF8.GetString(text)) : null;

    private Packed? ReadText(int length) => ReadText((ulong)length);

    private Packed? ReadItems(int count) => ReadItems((ulong)count);

    private Packed? ReadItems(ulong count)
    {
        // Every value takes at least one byte, so a larger count is nonsense; nesting is bounded too.
        if (count > (ulong)_rest.Length || ++_depth > MaxDepth)
        {
            return null;
        }

        var values = new List<Packed>((int)count);
        for (ulong index = 0; index < count; index++)
        {
            if (Read() is not { } value)
            {
                return null;
            }

            values.Add(value);
        }

        _depth--;
        return new Packed.Items(values);
    }

    private Packed? ReadTable(int count) => ReadTable((ulong)count);

    private Packed? ReadTable(ulong count)
    {
        if (count > (ulong)_rest.Length || ++_depth > MaxDepth)
        {
            return null;
        }

        var values = new Dictionary<string, Packed>(StringComparer.Ordinal);
        for (ulong index = 0; index < count; index++)
        {
            if (Read() is not { } key || Read() is not { } value)
            {
                return null;
            }

            if (key is Packed.Text name)
            {
                values[name.Value] = value;
            }
        }

        _depth--;
        return new Packed.Table(values);
    }
}

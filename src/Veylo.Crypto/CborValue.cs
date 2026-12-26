using System.Buffers.Binary;
using System.Text;

namespace Veylo.Crypto;

/// <summary>
/// A minimal RFC 8949 CBOR value with a deterministic encoder. Map order is the order given. A value may hold
/// a secret, so it does not print its content.
/// </summary>
public closed record CborValue
{
    public sealed record Unsigned(ulong Value) : CborValue;

    /// <summary><paramref name="Value"/> is the number itself, below zero.</summary>
    public sealed record Negative(long Value) : CborValue;

    public sealed record ByteString(byte[] Value) : CborValue
    {
        public bool Equals(ByteString? other) => other is not null && Value.AsSpan().SequenceEqual(other.Value);

        public override int GetHashCode() => Value.Length;
    }

    public sealed record TextString(string Value) : CborValue;

    public sealed record List(IReadOnlyList<CborValue> Items) : CborValue
    {
        public bool Equals(List? other) => other is not null && Items.SequenceEqual(other.Items);

        public override int GetHashCode() => Items.Count;
    }

    public sealed record Table(IReadOnlyList<(CborValue Key, CborValue Value)> Pairs) : CborValue
    {
        public bool Equals(Table? other) => other is not null && Pairs.SequenceEqual(other.Pairs);

        public override int GetHashCode() => Pairs.Count;
    }

    public sealed record Flag(bool Value) : CborValue;

    public sealed record Empty : CborValue;

    public sealed record Float(double Value) : CborValue
    {
        public bool Equals(Float? other) =>
            other is not null && BitConverter.DoubleToInt64Bits(Value) == BitConverter.DoubleToInt64Bits(other.Value);

        public override int GetHashCode() => BitConverter.DoubleToInt64Bits(Value).GetHashCode();
    }

    public sealed record Tagged(ulong Tag, CborValue Inner) : CborValue;

    public static CborValue Null { get; } = new Empty();

    public static CborValue Int(long value) => value >= 0 ? new Unsigned((ulong)value) : new Negative(value);

    public static CborValue Bytes(ReadOnlySpan<byte> value) => new ByteString(value.ToArray());

    public static CborValue Text(string value) => new TextString(value);

    public static CborValue Array(params IReadOnlyList<CborValue> items) => new List(items);

    public static CborValue Map(params IReadOnlyList<(CborValue Key, CborValue Value)> pairs) => new Table(pairs);

    public static CborValue Bool(bool value) => new Flag(value);

    public sealed override string ToString() => GetType().Name;

    public byte[] Encode()
    {
        var output = new List<byte>();
        Encode(output);
        return [.. output];
    }

    private void Encode(List<byte> output)
    {
        switch (this)
        {
            case Unsigned(var value):
                Head(0, value, output);
                break;
            case Negative(var value):
                // CBOR stores -1 - value.
                Head(1, (ulong)(-1 - value), output);
                break;
            case ByteString(var bytes):
                Head(2, (ulong)bytes.Length, output);
                output.AddRange(bytes);
                break;
            case TextString(var text):
                var utf8 = Encoding.UTF8.GetBytes(text);
                Head(3, (ulong)utf8.Length, output);
                output.AddRange(utf8);
                break;
            case List(var items):
                Head(4, (ulong)items.Count, output);
                foreach (var item in items)
                {
                    item.Encode(output);
                }

                break;
            case Table(var pairs):
                Head(5, (ulong)pairs.Count, output);
                foreach (var (key, value) in pairs)
                {
                    key.Encode(output);
                    value.Encode(output);
                }

                break;
            case Flag(var flag):
                output.Add(flag ? (byte)0xF5 : (byte)0xF4);
                break;
            case Empty:
                output.Add(0xF6);
                break;
            case Float(var number):
                output.Add(0xFB);
                Span<byte> bits = stackalloc byte[8];
                BinaryPrimitives.WriteDoubleBigEndian(bits, number);
                output.AddRange(bits);
                break;
            case Tagged(var tag, var inner):
                Head(6, tag, output);
                inner.Encode(output);
                break;
        }
    }

    private static void Head(int major, ulong value, List<byte> output)
    {
        var prefix = major << 5;
        var width = value switch
        {
            < 24 => 0,
            <= byte.MaxValue => 1,
            <= ushort.MaxValue => 2,
            <= uint.MaxValue => 4,
            _ => 8,
        };
        output.Add((byte)(prefix | (width switch { 0 => (int)value, 1 => 24, 2 => 25, 4 => 26, _ => 27 })));
        for (var shift = (width - 1) * 8; shift >= 0; shift -= 8)
        {
            output.Add((byte)(value >> shift));
        }
    }
}

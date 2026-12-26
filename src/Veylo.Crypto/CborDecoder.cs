using System.Buffers.Binary;
using System.Text;

namespace Veylo.Crypto;

/// <summary>
/// Reads RFC 8949 CBOR into a <see cref="CborValue"/>. The input comes from the server, so every length is checked
/// against what is left before anything is allocated, and nesting is limited. A failure is
/// <see cref="CryptoError.MalformedEncString"/>.
/// </summary>
public static class CborDecoder
{
    private const int MaxDepth = 64;
    private const int Indefinite = 31;
    private const byte Break = 0xFF;

    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static CborValue Decode(ReadOnlySpan<byte> data)
    {
        var reader = new Reader(data);
        var value = reader.Value(depth: 0);
        return reader.AtEnd ? value : throw Malformed();
    }

    /// <summary>A number that fits in 64 bits with a sign, or null.</summary>
    public static long? AsInt(this CborValue? value) => value switch
    {
        CborValue.Unsigned(var number) when number <= long.MaxValue => (long)number,
        CborValue.Negative(var number) => number,
        _ => null,
    };

    public static byte[]? AsBytes(this CborValue? value) => (value as CborValue.ByteString)?.Value;

    public static string? AsText(this CborValue? value) => (value as CborValue.TextString)?.Value;

    public static bool? AsBool(this CborValue? value) => (value as CborValue.Flag)?.Value;

    public static IReadOnlyList<CborValue>? AsList(this CborValue? value) => (value as CborValue.List)?.Items;

    /// <summary>The value of the first pair of a map with this key, or null.</summary>
    public static CborValue? Get(this CborValue? value, CborValue key)
    {
        if (value is CborValue.Table(var pairs))
        {
            foreach (var pair in pairs)
            {
                if (pair.Key == key)
                {
                    return pair.Value;
                }
            }
        }

        return null;
    }

    public static CborValue? Get(this CborValue? value, string key) => value.Get(CborValue.Text(key));

    public static CborValue? Get(this CborValue? value, long key) => value.Get(CborValue.Int(key));

    private static CryptoException Malformed() => new(new CryptoError.MalformedEncString());

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _index;

        public readonly bool AtEnd => _index == _data.Length;

        private readonly int Left => _data.Length - _index;

        public CborValue Value(int depth)
        {
            if (depth >= MaxDepth)
            {
                throw Malformed();
            }

            var initial = Take(1)[0];
            var major = initial >> 5;
            var info = initial & 0x1F;
            return major switch
            {
                0 => new CborValue.Unsigned(Argument(info)),
                1 => Negative(info),
                2 => info == Indefinite ? ChunkedBytes(depth) : CborValue.Bytes(Take(Length(info, bytesEach: 1))),
                3 => info == Indefinite ? ChunkedText(depth) : Text(Take(Length(info, bytesEach: 1))),
                4 => Items(info, depth),
                5 => Pairs(info, depth),
                6 => Tagged(info, depth),
                _ => Simple(info),
            };
        }

        private ReadOnlySpan<byte> Take(int count)
        {
            if (count > Left)
            {
                throw Malformed();
            }

            var slice = _data.Slice(_index, count);
            _index += count;
            return slice;
        }

        private ulong Argument(int info) => info switch
        {
            < 24 => (ulong)info,
            24 => Take(1)[0],
            25 => BinaryPrimitives.ReadUInt16BigEndian(Take(2)),
            26 => BinaryPrimitives.ReadUInt32BigEndian(Take(4)),
            27 => BinaryPrimitives.ReadUInt64BigEndian(Take(8)),
            _ => throw Malformed(),
        };

        /// <summary>A count of things that take at least <paramref name="bytesEach"/> bytes each.</summary>
        private int Length(int info, int bytesEach)
        {
            var length = Argument(info);
            return length <= (ulong)(Left / bytesEach) ? (int)length : throw Malformed();
        }

        private CborValue Negative(int info)
        {
            var argument = Argument(info);
            return argument <= long.MaxValue ? new CborValue.Negative(-1 - (long)argument) : throw Malformed();
        }

        private static CborValue Text(ReadOnlySpan<byte> utf8)
        {
            try
            {
                return CborValue.Text(s_strictUtf8.GetString(utf8));
            }
            catch (DecoderFallbackException)
            {
                // The exception would quote the bytes, so it is not kept.
                throw Malformed();
            }
        }

        private bool AtBreak()
        {
            if (Left == 0)
            {
                throw Malformed();
            }

            if (_data[_index] != Break)
            {
                return false;
            }

            _index++;
            return true;
        }

        private CborValue ChunkedBytes(int depth)
        {
            var combined = new MemoryStream();
            while (!AtBreak())
            {
                combined.Write(Value(depth + 1).AsBytes() ?? throw Malformed());
            }

            return CborValue.Bytes(combined.ToArray());
        }

        private CborValue ChunkedText(int depth)
        {
            var combined = new StringBuilder();
            while (!AtBreak())
            {
                combined.Append(Value(depth + 1).AsText() ?? throw Malformed());
            }

            return CborValue.Text(combined.ToString());
        }

        private CborValue Items(int info, int depth)
        {
            // The list grows as items arrive: a declared count never reserves memory by itself.
            var items = new List<CborValue>();
            if (info == Indefinite)
            {
                while (!AtBreak())
                {
                    items.Add(Value(depth + 1));
                }
            }
            else
            {
                for (var left = Length(info, bytesEach: 1); left > 0; left--)
                {
                    items.Add(Value(depth + 1));
                }
            }

            return new CborValue.List(items);
        }

        private CborValue Pairs(int info, int depth)
        {
            var pairs = new List<(CborValue Key, CborValue Value)>();
            if (info == Indefinite)
            {
                while (!AtBreak())
                {
                    var key = Value(depth + 1);
                    pairs.Add((key, Value(depth + 1)));
                }
            }
            else
            {
                for (var left = Length(info, bytesEach: 2); left > 0; left--)
                {
                    var key = Value(depth + 1);
                    pairs.Add((key, Value(depth + 1)));
                }
            }

            return new CborValue.Table(pairs);
        }

        private CborValue Tagged(int info, int depth)
        {
            var tag = Argument(info);
            return new CborValue.Tagged(tag, Value(depth + 1));
        }

        private CborValue Simple(int info) => info switch
        {
            20 => CborValue.Bool(false),
            21 => CborValue.Bool(true),
            22 or 23 => CborValue.Null,
            25 => new CborValue.Float((double)BinaryPrimitives.ReadHalfBigEndian(Take(2))),
            26 => new CborValue.Float(BinaryPrimitives.ReadSingleBigEndian(Take(4))),
            27 => new CborValue.Float(BinaryPrimitives.ReadDoubleBigEndian(Take(8))),
            _ => throw Malformed(),
        };
    }
}

namespace Veylo.Crypto.Tests;

/// <summary>Upstream has no test of its own for CBOR.swift; these describe the port, with hostile input.</summary>
public class CborDecoderTests
{
    [Fact]
    public void What_the_encoder_writes_is_read_back()
    {
        var value = CborValue.Map(
            (CborValue.Text("text"), CborValue.Text("é🔑")),
            (CborValue.Int(-70010), CborValue.Bytes(TestData.Ascending(0, 300))),
            (CborValue.Int(long.MinValue), CborValue.Int(long.MaxValue)),
            (CborValue.Text("list"), CborValue.Array(CborValue.Bool(true), CborValue.Bool(false), CborValue.Null)),
            (CborValue.Text("number"), new CborValue.Float(1.5)),
            (CborValue.Text("tag"), new CborValue.Tagged(42, CborValue.Int(65536))));

        var read = CborDecoder.Decode(value.Encode());

        Assert.Equal(value, read);
        Assert.Equal("é🔑", read.Get("text").AsText());
        Assert.Equal(long.MaxValue, read.Get(long.MinValue).AsInt());
    }

    [Fact]
    public void Indefinite_lengths_are_read()
    {
        Assert.Equal(
            CborValue.Bytes([1, 2, 3]),
            CborDecoder.Decode([0x5F, 0x41, 1, 0x42, 2, 3, 0xFF]));
        Assert.Equal(CborValue.Text("ab"), CborDecoder.Decode([0x7F, 0x61, 0x61, 0x61, 0x62, 0xFF]));
        Assert.Equal(CborValue.Array(CborValue.Int(1)), CborDecoder.Decode([0x9F, 1, 0xFF]));
        Assert.Equal(CborValue.Map((CborValue.Int(1), CborValue.Int(2))), CborDecoder.Decode([0xBF, 1, 2, 0xFF]));
    }

    [Theory]
    [InlineData(new byte[] { 0xF9, 0x3E, 0x00 }, 1.5)]
    [InlineData(new byte[] { 0xF9, 0x00, 0x01 }, 5.960464477539063e-08)]
    [InlineData(new byte[] { 0xF9, 0xFC, 0x00 }, double.NegativeInfinity)]
    [InlineData(new byte[] { 0xFA, 0x47, 0xC3, 0x50, 0x00 }, 100000.0)]
    [InlineData(new byte[] { 0xFB, 0x3F, 0xF1, 0x99, 0x99, 0x99, 0x99, 0x99, 0x9A }, 1.1)]
    public void Floats_of_three_widths_are_read(byte[] data, double expected) =>
        Assert.Equal(expected, Assert.IsType<CborValue.Float>(CborDecoder.Decode(data)).Value);

    [Fact]
    public void A_number_above_the_signed_range_is_no_integer() =>
        Assert.Null(CborDecoder.Decode([0x1B, 0x80, 0, 0, 0, 0, 0, 0, 0]).AsInt());

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x01, 0x02 })] // bytes after the value
    [InlineData(new byte[] { 0x18 })] // the argument is missing
    [InlineData(new byte[] { 0x1C })] // a reserved argument size
    [InlineData(new byte[] { 0x1F })] // a number of indefinite length
    [InlineData(new byte[] { 0x3B, 0x80, 0, 0, 0, 0, 0, 0, 0 })] // below the signed range
    [InlineData(new byte[] { 0x42, 0x01 })] // a truncated byte string
    [InlineData(new byte[] { 0x61, 0xFF })] // no UTF-8
    [InlineData(new byte[] { 0x5F, 0x61, 0x61, 0xFF })] // a text chunk in a byte string
    [InlineData(new byte[] { 0x7F, 0x41, 0x61, 0xFF })] // a byte chunk in a text
    [InlineData(new byte[] { 0x9F, 0x01 })] // no break
    [InlineData(new byte[] { 0xA1, 0x01 })] // a key without a value
    [InlineData(new byte[] { 0xC1 })] // a tag without a value
    [InlineData(new byte[] { 0xF8, 0x20 })] // a simple value
    [InlineData(new byte[] { 0xFF })] // a break on its own
    public void Malformed_input_is_refused(byte[] data) =>
        TestData.AssertFails<CryptoError.MalformedEncString>(() => CborDecoder.Decode(data));

    [Theory]
    [InlineData(new byte[] { 0x5B, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF })]
    [InlineData(new byte[] { 0x7A, 0x7F, 0xFF, 0xFF, 0xFF })]
    [InlineData(new byte[] { 0x9B, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF })]
    [InlineData(new byte[] { 0xBA, 0x7F, 0xFF, 0xFF, 0xFF, 0x01 })]
    public void A_huge_declared_length_is_refused_without_reserving_memory(byte[] data)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();

        TestData.AssertFails<CryptoError.MalformedEncString>(() => CborDecoder.Decode(data));

        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64 * 1024);
    }

    [Fact]
    public void Nesting_stops_at_64_levels()
    {
        byte[] allowed = [.. Enumerable.Repeat((byte)0x81, 63), 0x01];
        byte[] tooDeep = [.. Enumerable.Repeat((byte)0x81, 64), 0x01];
        var farTooDeep = Enumerable.Repeat((byte)0x81, 1_000_000).ToArray();

        Assert.IsType<CborValue.List>(CborDecoder.Decode(allowed));
        TestData.AssertFails<CryptoError.MalformedEncString>(() => CborDecoder.Decode(tooDeep));
        TestData.AssertFails<CryptoError.MalformedEncString>(() => CborDecoder.Decode(farTooDeep));
    }

    /// <summary>Each level declares as many items as the input has bytes left, which must not add up in memory.</summary>
    [Fact]
    public void Nested_lists_with_large_counts_stay_small()
    {
        var data = new byte[1_000_000];
        for (var level = 0; level < 63; level++)
        {
            // A list of 900,000 items.
            new byte[] { 0x9A, 0x00, 0x0D, 0xBB, 0xA0 }.CopyTo(data, level * 5);
        }

        data.AsSpan(63 * 5).Fill(0x1C); // refused at the first of them
        var before = GC.GetAllocatedBytesForCurrentThread();

        TestData.AssertFails<CryptoError.MalformedEncString>(() => CborDecoder.Decode(data));

        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 1024 * 1024);
    }
}

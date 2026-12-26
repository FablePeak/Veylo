using System.Buffers.Binary;

namespace Veylo.Icons;

/// <summary>Reads the pixel size from the header of the image formats a site icon comes in.</summary>
static class ImageSize
{
    public static (int Width, int Height)? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 24 && data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return (BinaryPrimitives.ReadInt32BigEndian(data[16..]), BinaryPrimitives.ReadInt32BigEndian(data[20..]));
        }

        if (data.Length >= 10 && data.StartsWith("GIF8"u8))
        {
            return (BinaryPrimitives.ReadUInt16LittleEndian(data[6..]), BinaryPrimitives.ReadUInt16LittleEndian(data[8..]));
        }

        // An icon file lists its images; a size of 0 stands for 256.
        if (data.Length >= 22 && data.StartsWith((ReadOnlySpan<byte>)[0, 0, 1, 0]))
        {
            var (width, height) = (0, 0);
            var count = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
            for (var i = 0; i < count && 6 + (i + 1) * 16 <= data.Length; i++)
            {
                width = Math.Max(width, data[6 + i * 16] is 0 ? 256 : data[6 + i * 16]);
                height = Math.Max(height, data[7 + i * 16] is 0 ? 256 : data[7 + i * 16]);
            }

            return (width, height);
        }

        return Jpeg(data);
    }

    static (int Width, int Height)? Jpeg(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8) return null;
        var at = 2;
        while (at + 9 < data.Length && data[at] == 0xFF)
        {
            var marker = data[at + 1];

            // The start-of-frame markers, without the tables that share their range.
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return (BinaryPrimitives.ReadUInt16BigEndian(data[(at + 7)..]),
                    BinaryPrimitives.ReadUInt16BigEndian(data[(at + 5)..]));
            }

            at += 2 + BinaryPrimitives.ReadUInt16BigEndian(data[(at + 2)..]);
        }

        return null;
    }
}

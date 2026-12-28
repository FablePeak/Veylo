using AwAUI;
using AwAUI.Graphics;
using AwAUI.Imaging;

namespace Veylo.Views;

/// <summary>Small square pictures of image files, made in memory from the bytes alone.</summary>
internal static class Thumbnails
{
    /// <summary>Bound both full-resolution pixel buffers to 16 MiB each, even for a highly compressed file.</summary>
    const long MostPixels = 4 * 1024 * 1024;

    // Release the slot on the worker even when the originating window has stopped processing UI callbacks.
    static readonly SemaphoreSlim PreviewSlot = new(1, 1);

    public static async Task<Bitmap?> MakeAsync(byte[] file, int side, CancellationToken cancel)
    {
        await PreviewSlot.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Make(file, side), cancel).ConfigureAwait(false);
        }
        finally
        {
            PreviewSlot.Release();
        }
    }

    /// <summary>The middle of the picture as a square, or null for a file that is no picture this program can draw.</summary>
    public static Bitmap? Make(byte[] file, int side)
    {
        if (!ImageDecoder.CanDecode(file)) return null;
        try
        {
            using var picture = ImageDecoder.Decode(file, MostPixels);
            return Shrink(picture.ToRgbaUnpremultiplied(), picture.Width, picture.Height, side);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Its first bytes say picture, the rest does not hold one.
            return null;
        }
    }

    static Bitmap Shrink(byte[] pixels, int width, int height, int side)
    {
        var square = Math.Min(width, height);
        side = Math.Min(side, square);
        var (left, top) = ((width - square) / 2, (height - square) / 2);
        var small = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
        {
            var (firstRow, endRow) = Part(top, square, y, side);
            for (var x = 0; x < side; x++)
            {
                var (first, end) = Part(left, square, x, side);
                long red = 0, green = 0, blue = 0, alpha = 0;
                for (var row = firstRow; row < endRow; row++)
                {
                    for (var column = first; column < end; column++)
                    {
                        var at = ((long)row * width + column) * 4;
                        long weight = pixels[at + 3];
                        red += pixels[at] * weight;
                        green += pixels[at + 1] * weight;
                        blue += pixels[at + 2] * weight;
                        alpha += weight;
                    }
                }

                if (alpha == 0) continue;
                var to = (y * side + x) * 4;
                small[to] = (byte)(red / alpha);
                small[to + 1] = (byte)(green / alpha);
                small[to + 2] = (byte)(blue / alpha);
                small[to + 3] = (byte)(alpha / ((endRow - firstRow) * (end - first)));
            }
        }

        return Bitmap.FromRgbaUnpremultiplied(small, new PixelSize(side, side), PixelFormat.Bgra8888);
    }

    // The pixels of the picture that one pixel of the small one stands for.
    static (int First, int End) Part(int start, int length, int index, int parts) =>
        (start + (int)((long)index * length / parts), start + (int)((long)(index + 1) * length / parts));
}

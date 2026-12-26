using AwAUI;
using AwAUI.Graphics;

namespace Veylo.Tray;

/// <summary>The tray icon, drawn here: a white V on a blue rounded square.</summary>
static class TrayPicture
{
    const int Side = 32;

    public static Bitmap Make()
    {
        var pixels = new byte[Side * Side * 4];
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                if (!InSquare(x, y)) continue;
                var at = (y * Side + x) * 4;
                var letter = InLetter(x, y);
                pixels[at] = letter ? (byte)255 : (byte)0;
                pixels[at + 1] = letter ? (byte)255 : (byte)103;
                pixels[at + 2] = letter ? (byte)255 : (byte)192;
                pixels[at + 3] = 255;
            }
        }

        return Bitmap.FromRgbaUnpremultiplied(pixels, new PixelSize(Side, Side), PixelFormat.Bgra8888);
    }

    static bool InSquare(int x, int y)
    {
        const int Corner = 6;
        var dx = Math.Max(Math.Max(Corner - x, x - (Side - 1 - Corner)), 0);
        var dy = Math.Max(Math.Max(Corner - y, y - (Side - 1 - Corner)), 0);
        return dx * dx + dy * dy <= Corner * Corner;
    }

    // Two strokes from the top corners to the bottom middle.
    static bool InLetter(int x, int y)
    {
        if (y is < 8 or > 24) return false;
        var across = 7 + (y - 8) * 9 / 16.0;
        var mirrored = Side - 1 - x;
        return Math.Abs(x - across) <= 2.2 || Math.Abs(mirrored - across) <= 2.2;
    }
}

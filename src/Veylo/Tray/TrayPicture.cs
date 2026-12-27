using AwAUI.Graphics;
using AwAUI.Imaging;

namespace Veylo.Tray;

/// <summary>The small owl, embedded so the tray needs no files beside the executable.</summary>
static class TrayPicture
{
    public static Bitmap Make()
    {
        using var stream = typeof(TrayPicture).Assembly.GetManifestResourceStream("Veylo.Tray.png")
            ?? throw new InvalidOperationException("Missing Veylo tray icon.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return ImageDecoder.Decode(bytes, 32 * 32);
    }
}

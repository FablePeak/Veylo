using AwAUI.Graphics;
using AwAUI.Imaging;
using AwAUI.Platform;
using Veylo.Services;

namespace Veylo.Views;

/// <summary>Reads what the QR codes of a picture say. The picture is decoded and searched in memory only.</summary>
static class QrPicture
{
    /// <summary>The largest picture that is looked at: about twice a 4K screen.</summary>
    const long MaxPixels = 20_000_000;

    /// <summary>The largest picture file that is read.</summary>
    public const long MaxBytes = 20L * 1024 * 1024;

    /// <returns>Null when no image was copied.</returns>
    public static async Task<IReadOnlyList<string>?> CopiedAsync(Clipboard clipboard)
    {
        if (await clipboard.GetImageAsync() is not { } image) return null;
        using (image) return await PayloadsAsync(image);
    }

    /// <returns>Null when the screen could not be read.</returns>
    public static async Task<IReadOnlyList<string>?> ScreenAsync(IScreenCapture capture) =>
        await capture.CaptureAsync() is { } screen
            ? await Task.Run(() => QrScanner.Payloads(screen.Rgba, screen.Width, screen.Height))
            : null;

    /// <exception cref="Exception">The file is not a picture that can be decoded.</exception>
    public static async Task<IReadOnlyList<string>> FileAsync(byte[] contents)
    {
        using var image = ImageDecoder.Decode(contents, MaxPixels);
        return await PayloadsAsync(image);
    }

    static Task<IReadOnlyList<string>> PayloadsAsync(Bitmap image)
    {
        var (rgba, width, height) = (image.ToRgbaUnpremultiplied(), image.Width, image.Height);
        return Task.Run(() => QrScanner.Payloads(rgba, width, height));
    }
}

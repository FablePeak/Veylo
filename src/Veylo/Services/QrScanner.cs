using ZXing;
using ZXing.Common;
using ZXing.Multi.QrCode;

namespace Veylo.Services;

/// <summary>What a picture's QR code turned out to be.</summary>
public closed record QrResult
{
    private QrResult()
    {
    }

    /// <summary>An <c>otpauth://</c> link: it holds the secret of the one-time codes.</summary>
    public sealed record Link(string Address) : QrResult
    {
        protected override bool PrintMembers(System.Text.StringBuilder builder) => false;
    }

    public sealed record NoCode : QrResult;

    public sealed record NotTwoStep : QrResult;

    /// <summary>A Google Authenticator export, which is not a site's own code.</summary>
    public sealed record Migration : QrResult;
}

/// <summary>The screen, as pixels. Only looked at when the user asks, and never written anywhere.</summary>
public interface IScreenCapture
{
    /// <summary>Takes Veylo's own window off the screen, takes the picture and brings the window back.</summary>
    /// <returns>Null when the screen could not be read.</returns>
    Task<ScreenImage?> CaptureAsync();
}

/// <summary>Pixels as red, green, blue and alpha bytes, row by row from the top.</summary>
public sealed record ScreenImage(byte[] Rgba, int Width, int Height);

/// <summary>Reads a two-step login QR code out of a picture.</summary>
public static class QrScanner
{
    public static QrResult Read(byte[] rgba, int width, int height) => Read(Payloads(rgba, width, height));

    public static QrResult Read(IReadOnlyList<string> payloads)
    {
        if (payloads.Count == 0) return new QrResult.NoCode();
        if (payloads.FirstOrDefault(text => text.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase)) is { } link)
        {
            return new QrResult.Link(link);
        }

        return payloads.Any(text => text.StartsWith("otpauth-migration://", StringComparison.OrdinalIgnoreCase))
            ? new QrResult.Migration()
            : new QrResult.NotTwoStep();
    }

    public static IReadOnlyList<string> Payloads(byte[] rgba, int width, int height)
    {
        if (width <= 0 || height <= 0 || rgba.Length < (long)width * height * 4) return [];
        var source = new RGBLuminanceSource(
            OverWhite(rgba, width, height), width, height, RGBLuminanceSource.BitmapFormat.Gray8);
        var hints = new Dictionary<DecodeHintType, object>
        {
            [DecodeHintType.TRY_HARDER] = true,
            [DecodeHintType.ALSO_INVERTED] = true,
        };
        var bitmap = new BinaryBitmap(new HybridBinarizer(source));
        var found = new QRCodeMultiReader().decodeMultiple(bitmap, hints);
        return found is null ? [] : [.. found.Select(result => result.Text)];
    }

    // A transparent picture is read as if it lay on white: its transparent parts are often black underneath.
    static byte[] OverWhite(byte[] rgba, int width, int height)
    {
        var grey = new byte[width * height];
        for (var i = 0; i < grey.Length; i++)
        {
            var at = i * 4;
            var alpha = rgba[at + 3];
            var luminance = (rgba[at] * 77 + rgba[at + 1] * 150 + rgba[at + 2] * 29) >> 8;
            grey[i] = (byte)((luminance * alpha + 255 * (255 - alpha)) / 255);
        }

        return grey;
    }

    /// <summary>The site and the account an <c>otpauth://</c> link names.</summary>
    public static (string? Issuer, string? Account) Details(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri)) return (null, null);
        var label = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        var parts = label.Split(':', 2, StringSplitOptions.TrimEntries);
        string? issuer = null;
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=');
            if (equals > 0 && pair[..equals] == "issuer") issuer = Uri.UnescapeDataString(pair[(equals + 1)..]);
        }

        if (string.IsNullOrEmpty(issuer) && parts.Length == 2) issuer = parts[0];
        var account = parts[^1];
        return (string.IsNullOrEmpty(issuer) ? null : issuer, account.Length == 0 ? null : account);
    }
}

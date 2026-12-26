using AwAUI.Graphics;
using AwAUI.Platform;

namespace Veylo.Services;

/// <summary>
/// The clipboard that text boxes and selected text copy to. Ctrl+C and Ctrl+X go the same way as the Copy buttons, so
/// that a revealed password copied by hand is kept out of clipboard history and cleared too.
/// </summary>
public sealed class CopyingClipboard(Clipboard inner, Func<string, Task<bool>> copy) : Clipboard
{
    public override bool IsSupported => inner.IsSupported;

    public override ClipboardFormats SupportedFormats => inner.SupportedFormats;

    public override Task<string?> GetTextAsync() => inner.GetTextAsync();

    public override Task<bool> SetTextAsync(string text) => copy(text);

    public override Task<string?> GetHtmlAsync() => inner.GetHtmlAsync();

    public override Task<bool> SetHtmlAsync(string html) => inner.SetHtmlAsync(html);

    public override Task<Bitmap?> GetImageAsync() => inner.GetImageAsync();

    public override Task<bool> SetImageAsync(Bitmap image) => inner.SetImageAsync(image);

    public override Task<IReadOnlyList<StorageFile>> GetFilesAsync() => inner.GetFilesAsync();

    public override Task<bool> SetFilesAsync(IReadOnlyList<StorageFile> files) => inner.SetFilesAsync(files);

    public override Task<bool> ClearAsync() => inner.ClearAsync();

    public override Task<byte[]?> GetDataAsync(string format) => inner.GetDataAsync(format);

    public override Task<bool> SetDataAsync(string format, byte[] data, string? text) =>
        inner.SetDataAsync(format, data, text);
}

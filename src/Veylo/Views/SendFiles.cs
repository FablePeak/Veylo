using AwAUI.Platform;
using Veylo.Services;
using Veylo.ViewModels;
using Veylo.Vault;

namespace Veylo.Views;

static class SendFiles
{
    /// <summary>
    /// Asks where to save first, and only then fetches the file: a cancelled choice must not use up one of the Send's
    /// views.
    /// </summary>
    public static async Task SaveAsync(
        StorageProvider files, VaultActions actions, SendItem send, string? password, string title)
    {
        var picked = await files.PickSaveFileAsync(new FilePickerOptions
        {
            Title = title,
            SuggestedFileName = TempAttachments.SafeName(send.FileName ?? send.Name),
        });
        if (!picked.IsOk || picked.Value is not { } file) return;
        await actions.SaveSendFileAsync(send, password, async contents =>
        {
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await contents.CopyToAsync(stream, Crypto.EncryptedFile.Chunk);
        });
    }
}

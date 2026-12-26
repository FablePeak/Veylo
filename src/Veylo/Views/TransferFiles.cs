using AwAUI.Platform;
using Veylo.ViewModels;

namespace Veylo.Views;

/// <summary>The system's open and save windows, for import and export.</summary>
static class TransferFiles
{
    public static async Task OpenAsync(StorageProvider files, ImportViewModel importer, string title, string kind)
    {
        var chosen = await PickedFile.ChooseAsync(files, new FilePickerOptions
        {
            Title = title,
            FileTypes = { new FilePickerFileType(kind) { Patterns = { "*.json", "*.csv", "*.txt", "*.xml", "*.1pux" } } },
        });
        if (chosen is not [var file, ..]) return;
        // It reads the file itself, and clears it from memory afterwards.
        await importer.LoadAsync(file.Name, file.OpenReadAsync);
    }

    /// <returns>Writes the chosen file, or null when the user gave up.</returns>
    /// <exception cref="IOException">No file can be chosen.</exception>
    public static async Task<Func<byte[], Task>?> SaveAsync(
        StorageProvider files, string name, string extension, string title)
    {
        var picked = await files.PickSaveFileAsync(new FilePickerOptions
        {
            Title = title,
            SuggestedFileName = name,
            DefaultExtension = extension,
            FileTypes = { new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = { "*." + extension } } },
        });
        if (picked.Status == PickerStatus.Cancelled) return null;
        if (!picked.IsOk || picked.Value is not { } file) throw new IOException("No file could be chosen.");
        return async contents =>
        {
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await stream.WriteAsync(contents);
        };
    }
}

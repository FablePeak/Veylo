using AwAUI.Platform;
using Veylo.Text;

namespace Veylo.Views;

/// <summary>A file the user chose in the system's window, read into memory. Every place that takes a file uses this.</summary>
closed record PickedFile(string Name)
{
    public sealed record Read(string Name, byte[] Contents) : PickedFile(Name);

    /// <summary>Larger than the place allows; the rest of it was not read.</summary>
    public sealed record TooLarge(string Name) : PickedFile(Name);

    public sealed record Unreadable(string Name) : PickedFile(Name);

    /// <summary>Hands the file on, or says why there is none.</summary>
    public void Give(AppText text, Action<string, byte[]> use, Action<string> fail)
    {
        switch (this)
        {
            case Read read:
                use(read.Name, read.Contents);
                break;
            case TooLarge:
                fail(text.FileTooLarge(Name));
                break;
            case Unreadable:
                fail(text.CouldNotReadFile(Name));
                break;
        }
    }

    /// <returns>The chosen file, or null when the user gave up.</returns>
    public static async Task<PickedFile?> OneAsync(StorageProvider files, string title, long limit) =>
        await ChooseAsync(files, new FilePickerOptions { Title = title }) is [var file, ..]
            ? await ReadAsync(file, limit)
            : null;

    /// <summary>One or more files, each read when it is its turn.</summary>
    public static async IAsyncEnumerable<PickedFile> SomeAsync(StorageProvider files, string title, long limit)
    {
        foreach (var file in await ChooseAsync(files, new FilePickerOptions { Title = title, AllowMultiple = true }))
        {
            yield return await ReadAsync(file, limit);
        }
    }

    /// <returns>Nothing when the user gave up.</returns>
    public static async Task<IReadOnlyList<StorageFile>> ChooseAsync(StorageProvider files, FilePickerOptions options)
    {
        var picked = await files.PickFilesAsync(options);
        return picked is { IsOk: true, Value: { } chosen } ? chosen : [];
    }

    static async Task<PickedFile> ReadAsync(StorageFile file, long limit)
    {
        try
        {
            await using var stream = await file.OpenReadAsync();
            using var bytes = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk)) > 0)
            {
                // Stops early: the whole of a huge file need not be in memory to refuse it.
                if (bytes.Length + read > limit) return new TooLarge(file.Name);
                bytes.Write(chunk, 0, read);
            }

            return new Read(file.Name, bytes.ToArray());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new Unreadable(file.Name);
        }
    }
}

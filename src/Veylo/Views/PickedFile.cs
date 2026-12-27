using AwAUI.Platform;
using Veylo.Crypto;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.Views;

/// <summary>A file the user chose in the system's window.</summary>
closed record PickedFile(string Name)
{
    public sealed record Read(string Name, byte[] Contents) : PickedFile(Name);

    public sealed record Staged(string Name, StagedFile File) : PickedFile(Name);

    /// <summary>Larger than the place allows; the rest of it was not read.</summary>
    public sealed record TooLarge(string Name) : PickedFile(Name);

    public sealed record Unreadable(string Name) : PickedFile(Name);

    /// <summary>Hands the file on, or says why there is none.</summary>
    public void Give(AppText text, Action<string, byte[]> use, Action<string> fail, Action<string, StagedFile>? stage = null)
    {
        switch (this)
        {
            case Read read:
                use(read.Name, read.Contents);
                break;
            case Staged staged:
                if (stage is not null) stage(staged.Name, staged.File);
                else
                {
                    staged.File.Dispose();
                    fail(text.CouldNotReadFile(Name));
                }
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
    public static async Task<PickedFile?> OneAsync(StorageProvider files, string title, long limit, CancellationToken cancel = default) =>
        await ChooseAsync(files, new FilePickerOptions { Title = title }) is [var file, ..]
            ? await ReadAsync(file, limit, cancel)
            : null;

    /// <summary>One or more files, each read when it is its turn.</summary>
    public static async IAsyncEnumerable<PickedFile> SomeAsync(StorageProvider files, string title, long limit,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancel = default)
    {
        foreach (var file in await ChooseAsync(files, new FilePickerOptions { Title = title, AllowMultiple = true }))
        {
            if (cancel.IsCancellationRequested) yield break;
            yield return await ReadAsync(file, limit, cancel);
        }
    }

    /// <returns>Nothing when the user gave up.</returns>
    public static async Task<IReadOnlyList<StorageFile>> ChooseAsync(StorageProvider files, FilePickerOptions options)
    {
        var picked = await files.PickFilesAsync(options);
        return picked is { IsOk: true, Value: { } chosen } ? chosen : [];
    }

    static async Task<PickedFile> ReadAsync(StorageFile file, long limit, CancellationToken cancel)
    {
        try
        {
            await using var stream = await file.OpenReadAsync();
            if (limit == StagedFile.MaxBytes && (!stream.CanSeek || stream.Length > 8 * 1024 * 1024))
            {
                if (stream.CanSeek && stream.Length > limit) return new TooLarge(file.Name);
                var staged = await StagedFile.CreateAsync(stream, cancel);
                return new Staged(file.Name, staged);
            }
            if (stream.CanSeek)
            {
                var length = stream.Length - stream.Position;
                if (length > limit || length > Array.MaxLength) return new TooLarge(file.Name);
                if (length < 0) return new Unreadable(file.Name);

                // Read a regular file into its final array. Refuse a changing file instead of sending a prefix.
                var contents = new byte[(int)length];
                await stream.ReadExactlyAsync(contents, cancel);
                if (await stream.ReadAsync(new byte[1]) != 0)
                    return length == limit ? new TooLarge(file.Name) : new Unreadable(file.Name);
                return new Read(file.Name, contents);
            }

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
        catch (FileTooLargeException)
        {
            return new TooLarge(file.Name);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or OperationCanceledException)
        {
            return new Unreadable(file.Name);
        }
    }
}

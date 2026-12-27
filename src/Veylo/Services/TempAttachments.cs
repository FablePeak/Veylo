using System.Collections.Frozen;

namespace Veylo.Services;

/// <summary>
/// Decrypted copies of attachments the user opens. They live in a folder of Veylo's own under the temporary folder,
/// which is emptied when the vault locks and when the app starts.
/// </summary>
public sealed class TempAttachments(string folder)
{
    /// <summary>
    /// The kinds Windows only shows. Anything else can run when opened, and an attachment may come from someone else
    /// in a shared vault, so it can only be saved.
    /// </summary>
    static readonly FrozenSet<string> Openable = FrozenSet.ToFrozenSet(
        [".txt", ".log", ".csv", ".md", ".json", ".pdf", ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff"],
        StringComparer.OrdinalIgnoreCase);

    static readonly FrozenSet<string> Devices = FrozenSet.ToFrozenSet(
        ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "CONIN$", "CONOUT$"],
        StringComparer.OrdinalIgnoreCase);

    public string Folder => folder;

    // Demo and signed-in windows can run side by side. Neither should clean up the other's files.
    public static TempAttachments ForWindow(string tempPath, bool demo) =>
        new(Path.Combine(tempPath, "Veylo", demo ? "DemoAttachments" : "Attachments"));

    public static bool CanOpen(string fileName) => Openable.Contains(Path.GetExtension(SafeName(fileName)));

    /// <summary>A file name that stays inside the folder it is written to.</summary>
    public static string SafeName(string name)
    {
        var characters = name.Select(c => c < ' ' || c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' ? '_' : c);
        var safe = new string([.. characters]).Trim().TrimEnd('.', ' ');
        if (safe.Length == 0 || safe[0] == '.' || Devices.Contains(safe.Split('.')[0].TrimEnd())) safe = "attachment" + safe;
        if (safe.Length <= 120) return safe;

        var extension = Path.GetExtension(safe);
        return extension.Length is > 0 and <= 16 ? safe[..(120 - extension.Length)] + extension : safe[..120];
    }

    /// <summary>Writes a copy and returns its path. The copy is marked as downloaded from the internet.</summary>
    public Task<string> WriteAsync(string fileName, byte[] contents) =>
        WriteAsync(fileName, new MemoryStream(contents, writable: false));

    public async Task<string> WriteAsync(string fileName, Stream contents)
    {
        var directory = Path.Combine(folder, Path.GetRandomFileName());
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, SafeName(fileName));
        await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
            await contents.CopyToAsync(output, Crypto.EncryptedFile.Chunk);
        if (OperatingSystem.IsWindows())
        {
            try
            {
                await File.WriteAllTextAsync(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
            }
            catch (IOException)
            {
                // A file system without streams, such as FAT on a memory stick.
            }
        }

        return path;
    }

    /// <summary>Deletes every copy. One that another program holds open stays until the next time.</summary>
    public void Clear()
    {
        if (!Directory.Exists(folder)) return;
        foreach (var directory in Directory.GetDirectories(folder))
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Held open; the next lock or start tries again.
            }
        }
    }
}

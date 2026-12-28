using System.Security.Cryptography;

namespace Veylo.Vault;

/// <summary>
/// The settings, accounts and cached vaults on disk, sealed as a whole by <see cref="IDataProtector"/>. They are read
/// before any password is typed, so the key is the Windows user's and not the vault's. A mark at the start tells a
/// sealed file from the plain JSON of earlier versions, which is still read.
/// </summary>
public static class SealedFile
{
    private static ReadOnlySpan<byte> Mark => "VeyloSealed1\n"u8;

    /// <summary>The contents; null when another user or computer sealed them, or when they were changed.</summary>
    internal static byte[]? Read(string path, IDataProtector protector)
    {
        var data = File.ReadAllBytes(path);
        return data.AsSpan().StartsWith(Mark) ? protector.Unprotect(data[Mark.Length..]) : data;
    }

    /// <exception cref="IOException">The file could not be sealed or written; the previous one is still there.</exception>
    internal static void Write(string path, byte[] data, IDataProtector protector)
    {
        try
        {
            AtomicFile.Write(path, [.. Mark, .. protector.Protect(data)]);
        }
        catch (CryptographicException error)
        {
            throw new IOException("The file could not be sealed.", error);
        }
    }

    /// <summary>
    /// Seals what an earlier version left in the clear. Call it at the start, before anything else reads or writes the
    /// folder. A file that cannot be sealed stays as it was and is tried again at the next start.
    /// </summary>
    public static void SealPlainFiles(string dataFolder, IDataProtector protector)
    {
        SealPlainFile(Path.Combine(dataFolder, SettingsStore.FileName), protector);
        try
        {
            var accounts = Path.Combine(dataFolder, AccountStore.FolderName);
            if (!Directory.Exists(accounts)) return;
            foreach (var folder in Directory.GetDirectories(accounts))
            {
                if (!AccountStore.IsId(Path.GetFileName(folder))) continue;
                SealPlainFile(Path.Combine(folder, AccountStore.AccountFileName), protector);
                SealPlainFile(Path.Combine(folder, AccountStore.VaultFileName), protector);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The next start tries again.
        }
    }

    private static void SealPlainFile(string path, IDataProtector protector)
    {
        try
        {
            if (!File.Exists(path) || IsSealed(path)) return;
            var data = File.ReadAllBytes(path);
            // The plain file is the only copy: replace it only with one that opens.
            if (protector.Unprotect(protector.Protect(data)) is { } opened && opened.AsSpan().SequenceEqual(data))
            {
                Write(path, data, protector);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            // Still readable as it is.
        }
    }

    private static bool IsSealed(string path)
    {
        using var file = File.OpenRead(path);
        Span<byte> start = stackalloc byte[Mark.Length];
        return file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && start.SequenceEqual(Mark);
    }
}

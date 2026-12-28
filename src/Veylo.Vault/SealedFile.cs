using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Veylo.Vault;

/// <summary>
/// The settings, accounts and cached vaults on disk, sealed as a whole by <see cref="IDataProtector"/>. They are read
/// before any password is typed, so the key is the Windows user's and not the vault's. A mark at the start tells a
/// sealed file from the plain JSON of earlier versions, which is still read.
/// </summary>
/// <remarks>
/// Windows can be as slow as 16 MB per second at this, which holds up the window for a file of some megabytes. So
/// <see cref="WriteLarge"/> has it seal a new random key, and encrypts the file with that.
/// </remarks>
public static class SealedFile
{
    private static ReadOnlySpan<byte> Mark => "VeyloSealed1\n"u8;

    /// <summary>Then: the length of the sealed key (4 bytes), the sealed key, the nonce, the tag and the ciphertext.</summary>
    private static ReadOnlySpan<byte> LargeMark => "VeyloSealed2\n"u8;

    private const int KeySize = 32;

    private const int NonceSize = 12;

    private const int TagSize = 16;

    /// <summary>The contents; null when another user or computer sealed them, or when they were changed.</summary>
    internal static byte[]? Read(string path, IDataProtector protector) => Read(path, protector, out _);

    /// <param name="large">Whether <see cref="WriteLarge"/> wrote the file.</param>
    internal static byte[]? Read(string path, IDataProtector protector, out bool large)
    {
        var data = File.ReadAllBytes(path);
        large = data.AsSpan().StartsWith(LargeMark);
        if (large) return OpenLarge(data.AsSpan(LargeMark.Length), protector);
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

    /// <summary>The same for a file that can be megabytes long.</summary>
    /// <exception cref="IOException">The file could not be sealed or written; the previous one is still there.</exception>
    internal static void WriteLarge(string path, ReadOnlySpan<byte> data, IDataProtector protector)
    {
        var key = RandomNumberGenerator.GetBytes(KeySize);
        try
        {
            var sealedKey = protector.Protect(key);
            var start = LargeMark.Length + sizeof(int) + sealedKey.Length;
            var file = new byte[start + NonceSize + TagSize + data.Length];
            LargeMark.CopyTo(file);
            BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(LargeMark.Length), sealedKey.Length);
            sealedKey.CopyTo(file, LargeMark.Length + sizeof(int));
            var nonce = file.AsSpan(start, NonceSize);
            RandomNumberGenerator.Fill(nonce);
            using (var aes = new AesGcm(key, TagSize))
            {
                aes.Encrypt(nonce, data, file.AsSpan(start + NonceSize + TagSize), file.AsSpan(start + NonceSize, TagSize), LargeMark);
            }

            AtomicFile.Write(path, file);
        }
        catch (CryptographicException error)
        {
            throw new IOException("The file could not be sealed.", error);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static byte[]? OpenLarge(ReadOnlySpan<byte> file, IDataProtector protector)
    {
        if (file.Length < sizeof(int)) return null;
        var length = BinaryPrimitives.ReadInt32LittleEndian(file);
        file = file[sizeof(int)..];
        if (length < 0 || length > file.Length - NonceSize - TagSize) return null;

        if (protector.Unprotect(file[..length].ToArray()) is not { } key) return null;
        try
        {
            if (key.Length != KeySize) return null;
            file = file[length..];
            var data = new byte[file.Length - NonceSize - TagSize];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(file[..NonceSize], file[(NonceSize + TagSize)..], file.Slice(NonceSize, TagSize), data, LargeMark);
            return data;
        }
        catch (CryptographicException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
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
        return file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length
            && (start.SequenceEqual(Mark) || start.SequenceEqual(LargeMark));
    }
}

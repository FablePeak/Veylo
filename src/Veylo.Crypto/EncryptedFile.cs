using System.Security.Cryptography;

namespace Veylo.Crypto;

/// <summary>Stream the type 2 file format used by Send and attachment keys. Only ciphertext needs seeking.</summary>
public static class EncryptedFile
{
    const int Header = 49;
    const int Block = 16;
    // Below the large object heap threshold, even after block padding or pool rounding.
    public const int Chunk = 64 * 1024;

    public static async Task<long> SealAsync(Stream input, Stream output, SymmetricKeyPair key, long limit,
        CancellationToken cancel = default)
    {
        if (key.IsV2) throw new CryptoException(new CryptoError.MalformedEncString());
        var header = new byte[Header];
        header[0] = EncString.AesCbc256HmacSha256;
        var iv = RandomNumberGenerator.GetBytes(Block);
        iv.CopyTo(header, 1);
        using var mac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key.MacKey);
        mac.AppendData(iv);
        using var aes = Aes.Create();
        aes.SetKey(key.EncryptionKey);
        aes.IV = iv;
        using var encrypt = aes.CreateEncryptor();
        var plain = new byte[Chunk];
        var encrypted = new byte[Chunk];
        long total = 0;
        try
        {
            output.SetLength(0);
            output.Position = Header;
            while (true)
            {
                var read = await input.ReadAtLeastAsync(plain, plain.Length, false, cancel).ConfigureAwait(false);
                total += read;
                if (total > limit) throw new FileTooLargeException();
                if (read != plain.Length)
                {
                    var end = encrypt.TransformFinalBlock(plain, 0, read);
                    mac.AppendData(end);
                    await output.WriteAsync(end, cancel).ConfigureAwait(false);
                    break;
                }

                var written = encrypt.TransformBlock(plain, 0, read, encrypted, 0);
                mac.AppendData(encrypted, 0, written);
                await output.WriteAsync(encrypted.AsMemory(0, written), cancel).ConfigureAwait(false);
            }

            mac.GetHashAndReset(header.AsSpan(1 + Block));
            output.Position = 0;
            await output.WriteAsync(header, cancel).ConfigureAwait(false);
            output.Position = 0;
            return total;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>Verify a private, seekable ciphertext before a destination can be opened or overwritten.
    /// The returned stream owns the ciphertext unless leaveOpen is set.</summary>
    public static async Task<Stream> OpenAsync(Stream encrypted, SymmetricKeyPair key, bool leaveOpen = false,
        CancellationToken cancel = default)
    {
        if (key.IsV2 || encrypted.Length <= Header || (encrypted.Length - Header) % Block != 0)
            throw new CryptoException(new CryptoError.MalformedEncString());

        var header = new byte[Header];
        encrypted.Position = 0;
        await encrypted.ReadExactlyAsync(header, cancel).ConfigureAwait(false);
        if (header[0] != EncString.AesCbc256HmacSha256)
            throw new CryptoException(new CryptoError.MalformedEncString());

        using var aes = Aes.Create();
        aes.SetKey(key.EncryptionKey);
        aes.IV = header[1..17];
        using var mac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key.MacKey);
        mac.AppendData(header, 1, Block);
        var buffer = new byte[Chunk];
        int read;
        while ((read = await encrypted.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
            mac.AppendData(buffer, 0, read);
        if (!CryptographicOperations.FixedTimeEquals(mac.GetHashAndReset(), header.AsSpan(17)))
            throw new CryptoException(new CryptoError.MacMismatch());

        // Check the authenticated final block's padding before handing a stream to Save As.
        var size = encrypted.Length - Header == Block ? Block : 2 * Block;
        encrypted.Position = encrypted.Length - size;
        await encrypted.ReadExactlyAsync(buffer.AsMemory(0, size), cancel).ConfigureAwait(false);
        ValidatePadding(aes, buffer.AsSpan(0, size));
        encrypted.Position = Header;
        return new DecryptingStream(encrypted, aes.CreateDecryptor(), leaveOpen);
    }

    // CryptoStream leaves ownership of the key-bearing transform to its caller.
    sealed class DecryptingStream : CryptoStream
    {
        readonly ICryptoTransform _decryptor;

        public DecryptingStream(Stream source, ICryptoTransform decryptor, bool leaveOpen)
            : base(source, decryptor, CryptoStreamMode.Read, leaveOpen) => _decryptor = decryptor;

        protected override void Dispose(bool disposing)
        {
            try { base.Dispose(disposing); }
            finally { if (disposing) _decryptor.Dispose(); }
        }
    }

    static void ValidatePadding(Aes aes, ReadOnlySpan<byte> end)
    {
        Span<byte> tail = stackalloc byte[Block];
        try
        {
            aes.DecryptCbc(end[^Block..], end.Length == Block ? aes.IV : end[..Block], tail, PaddingMode.PKCS7);
        }
        catch (CryptographicException)
        {
            throw new CryptoException(new CryptoError.CipherFailure());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(tail);
        }
    }
}

public sealed class FileTooLargeException : IOException;

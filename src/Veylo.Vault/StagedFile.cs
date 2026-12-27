using System.Security.Cryptography;
using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>A snapshot of a picked file. Only its encrypted bytes go to the temporary directory.
/// Each selection gets fresh random key material, retained only for the lifetime of this draft.</summary>
public sealed class StagedFile : IDisposable
{
    public const long MaxBytes = 500L * 1024 * 1024;
    readonly byte[] _material;
    FileStream? _file;

    StagedFile(FileStream file, byte[] material, long length) => (_file, _material, Length) = (file, material, length);

    public long Length { get; }
    internal Stream Ciphertext => _file ?? throw new ObjectDisposedException(nameof(StagedFile));
    internal byte[] Material => _file is null ? throw new ObjectDisposedException(nameof(StagedFile)) : _material;

    public static FileStream CreateTemporary() => new(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
        FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.DeleteOnClose);

    public static async Task<StagedFile> CreateAsync(Stream input, CancellationToken cancel = default)
    {
        var material = SendCrypto.NewKeyMaterial();
        var file = CreateTemporary();
        try
        {
            using var key = SendCrypto.Key(material);
            var length = await EncryptedFile.SealAsync(input, file, key, MaxBytes, cancel).ConfigureAwait(false);
            return new StagedFile(file, material, length);
        }
        catch
        {
            CryptographicOperations.ZeroMemory(material);
            file.Dispose();
            throw;
        }
    }

    public Task<string> UploadAsync(VaultClient client, string itemId, string name, SymmetricKeyPair itemKey,
        CancellationToken cancel)
    {
        using var key = SendCrypto.Key(Material);
        var raw = key.Combined();
        try
        {
            var fileName = EncString.Encrypt(Encoding.UTF8.GetBytes(name), itemKey).ToString();
            return client.UploadAttachmentStreamAsync(itemId, fileName, EncString.Wrap(raw, itemKey).ToString(), Ciphertext, cancel);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    /// <summary>The demo keeps the file in place of a server.</summary>
    public StagedFile Move()
    {
        var moved = new StagedFile(_file ?? throw new ObjectDisposedException(nameof(StagedFile)), _material, Length);
        _file = null;
        return moved;
    }

    public async Task<Stream> OpenAsync(CancellationToken cancel = default)
    {
        using var key = SendCrypto.Key(Material);
        return await EncryptedFile.OpenAsync(Ciphertext, key, leaveOpen: true, cancel).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_file is null) return;
        CryptographicOperations.ZeroMemory(_material);
        _file.Dispose();
        _file = null;
    }
}

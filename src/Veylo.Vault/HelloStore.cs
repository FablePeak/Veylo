using System.Security.Cryptography;
using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>One Windows Hello credential per enrollment. The file contains no signature or plaintext key.</summary>
public sealed class HelloStore(string dataFolder, IDataProtector protector, IHelloCredential credential)
{
    const int SaltSize = 32;
    const int NonceSize = 12;
    const int TagSize = 16;
    const int Header = 1 + SaltSize + NonceSize + TagSize;

    string PathFor(string id) => AccountStore.IsId(id)
        ? Path.Combine(dataFolder, "Accounts", id, "hello.bin")
        : throw new ArgumentException("Invalid account id.", nameof(id));

    public bool Enabled(string id) => AccountStore.IsId(id) && File.Exists(PathFor(id));

    static string Name(string id, ReadOnlySpan<byte> salt) => $"Veylo.{id}.{Convert.ToHexStringLower(salt)}";

    // A new enrollment or a changed protected user key requires a different signature.
    static byte[] Challenge(SavedAccount account, byte[] salt) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"Veylo.Hello.v1/{account.Id}/{Convert.ToHexString(salt)}/{account.ProtectedUserKey}"));

    async Task<byte[]> WrappingKeyAsync(SavedAccount account, byte[] salt)
    {
        var signature = await credential.SignAsync(Name(account.Id, salt), Challenge(account, salt));
        try
        {
            if (signature.Length == 0) throw new CryptographicException();
            var key = new byte[32];
            HKDF.DeriveKey(HashAlgorithmName.SHA256, signature, key, salt, "Veylo.Hello.wrap.v1"u8);
            return key;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(signature);
        }
    }

    /// <summary>Whether this Windows user has set up Windows Hello, which begins with a Windows PIN.</summary>
    public Task<bool> AvailableAsync() => credential.AvailableAsync();

    // Obtain the unlocked session's key only after the OS prompt, if the same session is still open.
    public async Task EnableAsync(SavedAccount account, Func<byte[]> exportKey)
    {
        var path = PathFor(account.Id);
        if (File.Exists(path) || !await credential.AvailableAsync()) throw new InvalidOperationException();
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var name = Name(account.Id, salt);
        await credential.CreateAsync(name);
        try
        {
            var key = await WrappingKeyAsync(account, salt);
            Write(path, account, salt, key, exportKey);
        }
        catch
        {
            await RemoveCredentialAsync(name);
            throw;
        }
    }

    void Write(string path, SavedAccount account, byte[] salt, byte[] key, Func<byte[]> exportKey)
    {
        byte[]? raw = null;
        try
        {
            raw = exportKey();
            var file = new byte[Header + raw.Length];
            file[0] = 1;
            salt.CopyTo(file, 1);
            var nonce = file.AsSpan(1 + SaltSize, NonceSize);
            RandomNumberGenerator.Fill(nonce);
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, raw, file.AsSpan(Header), file.AsSpan(Header - TagSize, TagSize), Challenge(account, salt));
            AtomicFile.Write(path, protector.Protect(file));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
            CryptographicOperations.ZeroMemory(key);
        }
    }

    byte[] Read(string path)
    {
        if (new FileInfo(path).Length > 16384 || protector.Unprotect(File.ReadAllBytes(path)) is not { } file
            || file.Length <= Header || file[0] != 1) throw new CryptographicException();
        return file;
    }

    public async Task<SymmetricKeyPair> UnlockAsync(SavedAccount account)
    {
        var path = PathFor(account.Id);
        var file = Read(path);
        var salt = file[1..(1 + SaltSize)];
        var key = await WrappingKeyAsync(account, salt);
        var raw = new byte[file.Length - Header];
        try
        {
            if (!Read(path).AsSpan().SequenceEqual(file)) throw new OperationCanceledException();
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(file.AsSpan(1 + SaltSize, NonceSize), file.AsSpan(Header),
                file.AsSpan(Header - TagSize, TagSize), raw, Challenge(account, salt));
            return SymmetricKeyPair.FromCombined(raw);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public async Task DisableAsync(string id)
    {
        if (!Enabled(id)) return;
        var path = PathFor(id);
        string? name = null;
        try { name = Name(id, Read(path).AsSpan(1, SaltSize)); }
        catch (CryptographicException) { } // A damaged enrollment can still be turned off.
        File.Delete(path);
        if (name is not null) await RemoveCredentialAsync(name);
    }

    async Task RemoveCredentialAsync(string name)
    {
        try { await credential.DeleteAsync(name); }
        catch (Exception) { } // The device may already have lost its credential.
    }
}

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>Seals a few bytes so that only this user of this computer can open them: DPAPI in the app.</summary>
public interface IDataProtector
{
    byte[] Protect(byte[] data);

    /// <summary>Null when the data was sealed by another user or computer, or was changed.</summary>
    byte[]? Unprotect(byte[] data);
}

/// <summary>What a try with a PIN came to.</summary>
public closed record PinResult
{
    private PinResult()
    {
    }

    /// <summary>The caller owns the key.</summary>
    public sealed record Unlocked(SymmetricKeyPair Key) : PinResult
    {
        protected override bool PrintMembers(StringBuilder builder) => false;
    }

    public sealed record Wrong(int TriesLeft) : PinResult;

    /// <summary>Too many wrong tries: the PIN is gone.</summary>
    public sealed record Erased : PinResult;

    /// <summary>There is no PIN, or it no longer fits the account.</summary>
    public sealed record NotSet : PinResult;
}

/// <summary>
/// Unlocking with a short PIN. The user key is sealed with a key made from the PIN, stretched with the account's own
/// KDF, and a random secret that <see cref="IDataProtector"/> keeps: the file is of no use elsewhere. Five wrong tries
/// erase it. A PIN lasts for this run unless it is made persistent.
/// </summary>
public sealed class PinStore(string dataFolder, IDataProtector protector)
{
    public const int Attempts = 5;

    public const int MinimumLength = 4;

    private const string FileName = "pin.json";

    private const int NonceSize = 12;

    private const int TagSize = 16;

    private readonly string _root = Path.Combine(dataFolder, "Accounts");

    private readonly Dictionary<string, PinFile> _session = [with(comparer: StringComparer.Ordinal)];

    private readonly Lock _gate = new();

    private static ReadOnlySpan<byte> Label => "veylo-pin"u8;

    public bool IsEnabled(string id)
    {
        lock (_gate)
        {
            return _session.ContainsKey(id) || File.Exists(PathOf(id));
        }
    }

    /// <summary>True when the PIN survives a restart: it is then in the account's folder.</summary>
    public bool IsPersistent(string id) => File.Exists(PathOf(id));

    /// <summary>Sets or replaces the PIN. Slow on purpose: call it off the UI thread.</summary>
    /// <returns>False when it could not be kept.</returns>
    public bool Enable(SavedAccount account, string pin, SymmetricKeyPair userKey, bool persistent)
    {
        if (pin.Length < MinimumLength)
        {
            return false;
        }

        var secret = RandomNumberGenerator.GetBytes(32);
        byte[]? key = null;
        byte[]? raw = null;
        try
        {
            key = WrapKey(account, pin, secret);
            raw = userKey.Combined();
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            var sealedKey = new byte[raw.Length];
            var tag = new byte[TagSize];
            using (var aes = new AesGcm(key, TagSize))
            {
                aes.Encrypt(nonce, raw, sealedKey, tag);
            }

            var file = new PinFile(protector.Protect(secret), nonce, sealedKey, tag, Stamp(account), 0);
            lock (_gate)
            {
                Remove(account.Id);
                return Keep(account.Id, file, persistent);
            }
        }
        catch (Exception error) when (error is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    /// <summary>Moves the PIN between this run and the disk, without asking for it again.</summary>
    /// <returns>False when it could not be moved; it then stays where it was.</returns>
    public bool SetPersistent(string id, bool persistent)
    {
        lock (_gate)
        {
            if (Read(id) is not { } file || persistent == IsPersistent(id))
            {
                return true;
            }

            try
            {
                if (!Keep(id, file, persistent))
                {
                    return false;
                }

                if (persistent)
                {
                    _session.Remove(id);
                }
                else
                {
                    File.Delete(PathOf(id));
                }

                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    public void Disable(string id)
    {
        lock (_gate)
        {
            Remove(id);
        }
    }

    /// <summary>
    /// Tries the PIN. The try is counted before it is made, so that stopping the program does not give a free one.
    /// Slow on purpose: call it off the UI thread.
    /// </summary>
    public PinResult Unlock(SavedAccount account, string pin)
    {
        lock (_gate)
        {
            if (Read(account.Id) is not { } file)
            {
                return new PinResult.NotSet();
            }

            // Another master password or user key: the sealed key may no longer be the account's.
            if (file.KeyStamp != Stamp(account))
            {
                Remove(account.Id);
                return new PinResult.NotSet();
            }

            if (file.Failures >= Attempts)
            {
                Remove(account.Id);
                return new PinResult.Erased();
            }

            var persistent = IsPersistent(account.Id);
            var counted = file with { Failures = file.Failures + 1 };
            try
            {
                if (!Keep(account.Id, counted, persistent))
                {
                    return new PinResult.Wrong(Attempts - file.Failures);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A try that cannot be counted is not made.
                return new PinResult.Wrong(Attempts - file.Failures);
            }

            if (Open(account, pin, file) is { } userKey)
            {
                try
                {
                    Keep(account.Id, file with { Failures = 0 }, persistent);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // The count stays; the vault still opens.
                }

                return new PinResult.Unlocked(userKey);
            }

            if (counted.Failures >= Attempts)
            {
                Remove(account.Id);
                return new PinResult.Erased();
            }

            return new PinResult.Wrong(Attempts - counted.Failures);
        }
    }

    private SymmetricKeyPair? Open(SavedAccount account, string pin, PinFile file)
    {
        byte[]? secret = null;
        byte[]? key = null;
        byte[]? raw = null;
        try
        {
            secret = protector.Unprotect(file.Secret);
            if (secret is null)
            {
                return null;
            }

            key = WrapKey(account, pin, secret);
            raw = new byte[file.Sealed.Length];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(file.Nonce, file.Sealed, file.Tag, raw);
            return SymmetricKeyPair.FromCombined(raw);
        }
        catch (Exception error) when (error is CryptographicException or CryptoException or ArgumentException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    private static byte[] WrapKey(SavedAccount account, string pin, byte[] secret)
    {
        var stretched = Kdf.MasterKey(pin, account.Email, account.Kdf, Kdf.NormalizedEmail(account.Email) + "|veylo-pin");
        byte[] material = [.. stretched, .. secret];
        try
        {
            var key = new byte[32];
            HKDF.DeriveKey(HashAlgorithmName.SHA256, material, key, Label, []);
            return key;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(stretched);
            CryptographicOperations.ZeroMemory(material);
        }
    }

    private static string Stamp(SavedAccount account) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(account.ProtectedUserKey)));

    private string PathOf(string id) => Path.Combine(_root, AccountStore.IsId(id) ? id : "none", FileName);

    private PinFile? Read(string id)
    {
        if (_session.TryGetValue(id, out var kept))
        {
            return kept;
        }

        try
        {
            var path = PathOf(id);
            return File.Exists(path)
                && JsonSerializer.Deserialize(File.ReadAllBytes(path), StoreJsonContext.Default.PinFile) is
                    { Secret: not null, Nonce.Length: NonceSize, Sealed: not null, Tag.Length: TagSize } file
                ? file
                : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private bool Keep(string id, PinFile file, bool persistent)
    {
        if (!persistent)
        {
            _session[id] = file;
            return true;
        }

        if (!AccountStore.IsId(id) || !Directory.Exists(Path.Combine(_root, id)))
        {
            return false;
        }

        AtomicFile.Write(PathOf(id), JsonSerializer.SerializeToUtf8Bytes(file, StoreJsonContext.Default.PinFile));
        return true;
    }

    private void Remove(string id)
    {
        _session.Remove(id);
        try
        {
            File.Delete(PathOf(id));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A file that stays is still limited to the tries it has left.
        }
    }
}

/// <summary>The shape of <c>pin.json</c>. <see cref="Secret"/> is sealed by the data protector.</summary>
internal sealed record PinFile(byte[] Secret, byte[] Nonce, byte[] Sealed, byte[] Tag, string KeyStamp, int Failures);

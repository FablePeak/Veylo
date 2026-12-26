using System.Text.Json;
using System.Text.Json.Serialization;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>Secrets the operating system keeps: the Windows Credential Manager in the app, memory in tests.</summary>
public interface ISecretStore
{
    Task<string?> GetAsync(string key, CancellationToken cancel = default);

    Task SetAsync(string key, string value, CancellationToken cancel = default);

    Task RemoveAsync(string key, CancellationToken cancel = default);
}

/// <summary>Saving an account failed. The message names no path, email or key.</summary>
public sealed class AccountStoreException(Exception? inner = null) : Exception("The account could not be saved.", inner);

/// <summary>
/// The accounts on this computer: <c>Accounts/&lt;id&gt;/account.json</c> and <c>vault.json</c> under the data folder,
/// the refresh token and the extra server headers in the secret store. The vault is kept exactly as the server sent
/// it, with every secret still encrypted.
/// </summary>
public sealed class AccountStore(string dataFolder, ISecretStore secrets)
{
    private const string AccountFileName = "account.json";

    private const string VaultFileName = "vault.json";

    private readonly string _root = Path.Combine(dataFolder, "Accounts");

    private readonly Lock _gate = new();

    /// <summary>Accounts that were logged out. What was still under way for them may not be written any more.</summary>
    private readonly HashSet<string> _erased = [with(StringComparer.Ordinal)];

    /// <summary>All saved accounts, oldest first.</summary>
    public IReadOnlyList<SavedAccount> Accounts()
    {
        if (!Directory.Exists(_root))
        {
            return [];
        }

        return
        [
            .. Directory.EnumerateDirectories(_root)
                .Select(folder => Load(Path.GetFileName(folder)))
                .OfType<SavedAccount>()
                .OrderBy(account => account.AddedAt)
                .ThenBy(account => account.Id, StringComparer.Ordinal),
        ];
    }

    public SavedAccount? Load(string id)
    {
        if (!IsId(id) || Read(Path.Combine(_root, id, AccountFileName)) is not { } data)
        {
            return null;
        }

        try
        {
            var file = JsonSerializer.Deserialize(data, StoreJsonContext.Default.AccountFile);
            return file?.ToAccount(id);
        }
        catch (Exception error) when (error is JsonException or UriFormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes the account, keeping its place in the list and its avatar, then checks that it can be read back.
    /// </summary>
    /// <exception cref="AccountStoreException">The files could not be written.</exception>
    public void Save(SavedAccount account)
    {
        lock (_gate)
        {
            _erased.Remove(account.Id);
            Replace(account);
        }
    }

    /// <summary>
    /// Keeps the new key and key settings of an account that is saved here. Unlike <see cref="Save"/>, it never brings
    /// back an account that was logged out meanwhile.
    /// </summary>
    /// <returns>False when the account was logged out.</returns>
    /// <exception cref="AccountStoreException">The files could not be written.</exception>
    public bool SaveKey(SavedAccount account)
    {
        lock (_gate)
        {
            if (_erased.Contains(account.Id))
            {
                return false;
            }

            Replace(account);
            return true;
        }
    }

    /// <summary>True once the account was logged out here, until it is signed in to again.</summary>
    public bool IsErased(string id)
    {
        lock (_gate)
        {
            return _erased.Contains(id);
        }
    }

    private void Replace(SavedAccount account)
    {
        if (Load(account.Id) is { } existing)
        {
            account = account with
            {
                AddedAt = existing.AddedAt,
                BadgeLabel = existing.BadgeLabel,
                BadgeColor = existing.BadgeColor,
                AutoLockMinutes = existing.AutoLockMinutes,
                TimeoutAction = existing.TimeoutAction,
            };
        }

        Write(account);
        if (Load(account.Id)?.ProtectedUserKey != account.ProtectedUserKey)
        {
            throw new AccountStoreException();
        }
    }

    /// <summary>Sets, or with null resets to automatic, the letters and tint of the avatar.</summary>
    public void SetBadge(string id, string? label, string? color)
    {
        if (Load(id) is { } account)
        {
            Write(account with { BadgeLabel = label, BadgeColor = color });
        }
    }

    /// <summary>Sets this account's own timeout; null follows the app's setting.</summary>
    public void SetTimeouts(string id, int? minutes, TimeoutAction? action)
    {
        if (Load(id) is { } account)
        {
            Write(account with { AutoLockMinutes = minutes, TimeoutAction = action });
        }
    }

    /// <summary>Removes everything kept for every account, also for one whose files cannot be read.</summary>
    public async Task EraseAllAsync(CancellationToken cancel = default)
    {
        if (!Directory.Exists(_root)) return;
        foreach (var folder in Directory.GetDirectories(_root)) await EraseAsync(Path.GetFileName(folder), cancel);
    }

    /// <summary>Removes everything kept for this account.</summary>
    public async Task EraseAsync(string id, CancellationToken cancel = default)
    {
        if (!IsId(id))
        {
            return;
        }

        lock (_gate)
        {
            _erased.Add(id);
        }

        try
        {
            await secrets.RemoveAsync(TokenKey(id), cancel);
            await secrets.RemoveAsync(HeadersKey(id), cancel);
            var folder = Path.Combine(_root, id);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch
        {
            // Still here, so still in use.
            lock (_gate)
            {
                _erased.Remove(id);
            }

            throw;
        }
    }

    /// <summary>
    /// Opens the user key with the master password, without the network: the MAC on the protected user key proves the
    /// password. Null when it is wrong. The derivation is slow on purpose: call it off the UI thread.
    /// </summary>
    public SymmetricKeyPair? Unlock(string id, string password)
    {
        if (Load(id) is not { } account)
        {
            return null;
        }

        byte[]? masterKey = null;
        byte[]? raw = null;
        try
        {
            masterKey = Kdf.MasterKey(password, account.Email, account.Kdf, account.PasswordSalt);
            using var stretched = SymmetricKeyPair.Stretched(masterKey);
            raw = EncString.Parse(account.ProtectedUserKey).Decrypt(stretched);
            return SymmetricKeyPair.FromCombined(raw);
        }
        catch (CryptoException)
        {
            return null;
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(masterKey);
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(raw);
        }
    }

    /// <summary>The cached sync payload, or null when there is none.</summary>
    public byte[]? LoadCache(string id) => IsId(id) ? Read(Path.Combine(_root, id, VaultFileName)) : null;

    /// <summary>
    /// Keeps the sync payload. A failure leaves the previous one in place and is reported, not thrown: the vault in
    /// memory is current either way.
    /// </summary>
    public bool SaveCache(byte[] payload, string id)
    {
        try
        {
            AtomicFile.Write(Path.Combine(Folder(id), VaultFileName), payload);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public Task<string?> RefreshTokenAsync(string id, CancellationToken cancel = default) => secrets.GetAsync(TokenKey(id), cancel);

    /// <summary>Keeps the token, or with null removes it. Nothing is kept for an account that was logged out.</summary>
    public Task SetRefreshTokenAsync(string? token, string id, CancellationToken cancel = default) => token is null
        ? secrets.RemoveAsync(TokenKey(id), cancel)
        : KeepAsync(TokenKey(id), token, id, cancel);

    /// <summary>The extra headers of this account's server.</summary>
    public async Task<IReadOnlyList<CustomHeader>> HeadersAsync(string id, CancellationToken cancel = default)
    {
        if (await secrets.GetAsync(HeadersKey(id), cancel) is not { } json)
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize(json, StoreJsonContext.Default.CustomHeaderArray) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public Task SetHeadersAsync(IEnumerable<CustomHeader> headers, string id, CancellationToken cancel = default)
    {
        CustomHeader[] named = [.. headers.Where(header => !string.IsNullOrWhiteSpace(header.Name))];
        return named.Length == 0
            ? secrets.RemoveAsync(HeadersKey(id), cancel)
            : KeepAsync(HeadersKey(id), JsonSerializer.Serialize(named, StoreJsonContext.Default.CustomHeaderArray), id, cancel);
    }

    private async Task KeepAsync(string key, string value, string id, CancellationToken cancel)
    {
        if (IsErased(id))
        {
            return;
        }

        await secrets.SetAsync(key, value, cancel);
        // Logged out while it was being written: the removal may have come first.
        if (IsErased(id))
        {
            await secrets.RemoveAsync(key, CancellationToken.None);
        }
    }

    private static string TokenKey(string id) => "refresh." + id;

    private static string HeadersKey(string id) => "headers." + id;

    /// <summary>An id as <see cref="SavedAccount.MakeId"/> writes it, so that it can never name another path.</summary>
    internal static bool IsId(string id) => id.Length == 16 && id.All(char.IsAsciiHexDigitLower);

    private string Folder(string id)
    {
        if (!IsId(id))
        {
            throw new ArgumentException("Not an account id.", nameof(id));
        }

        return Directory.CreateDirectory(Path.Combine(_root, id)).FullName;
    }

    private void Write(SavedAccount account)
    {
        try
        {
            var data = JsonSerializer.SerializeToUtf8Bytes(AccountFile.From(account), StoreJsonContext.Default.AccountFile);
            AtomicFile.Write(Path.Combine(Folder(account.Id), AccountFileName), data);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new AccountStoreException(error);
        }
    }

    private static byte[]? Read(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>The shape of <c>account.json</c>.</summary>
internal sealed record AccountFile(
    string Email,
    string Server,
    string? ServerUrl,
    CustomUrlsFile? CustomUrls,
    int KdfType,
    int KdfIterations,
    int? KdfMemory,
    int? KdfParallelism,
    string? PasswordSalt,
    string ProtectedUserKey,
    DateTimeOffset AddedAt,
    string? BadgeLabel,
    string? BadgeColor,
    int? AutoLockMinutes = null,
    string? TimeoutAction = null)
{
    public static AccountFile From(SavedAccount account)
    {
        var (server, url, custom) = account.Environment switch
        {
            ServerEnvironment.BitwardenUs => ("bitwardenUS", null, null),
            ServerEnvironment.BitwardenEu => ("bitwardenEU", null, null),
            ServerEnvironment.SelfHosted own => ("selfHosted", own.Base.AbsoluteUri, (CustomUrlsFile?)null),
            ServerEnvironment.Custom other => ("custom", (string?)null, CustomUrlsFile.From(other.Urls)),
        };
        var (type, iterations, memory, parallelism) = account.Kdf switch
        {
            KdfConfig.Pbkdf2 pbkdf2 => (0, pbkdf2.Iterations, (int?)null, (int?)null),
            KdfConfig.Argon2Id argon => (1, argon.Iterations, argon.MemoryMiB, argon.Parallelism),
        };
        return new AccountFile(
            account.Email, server, url, custom, type, iterations, memory, parallelism, account.PasswordSalt,
            account.ProtectedUserKey, account.AddedAt, account.BadgeLabel, account.BadgeColor,
            account.AutoLockMinutes, account.TimeoutAction?.ToString());
    }

    /// <summary>Null when the file does not describe an account.</summary>
    public SavedAccount? ToAccount(string id)
    {
        ServerEnvironment? environment = Server switch
        {
            "bitwardenUS" => ServerEnvironment.Us,
            "bitwardenEU" => ServerEnvironment.Eu,
            "selfHosted" when ServerUrl is not null => new ServerEnvironment.SelfHosted(new Uri(ServerUrl)),
            "custom" when CustomUrls is not null => new ServerEnvironment.Custom(CustomUrls.ToUrls()),
            _ => null,
        };
        KdfConfig? kdf = KdfType switch
        {
            0 => new KdfConfig.Pbkdf2(KdfIterations),
            1 => new KdfConfig.Argon2Id(KdfIterations, KdfMemory ?? 0, KdfParallelism ?? 0),
            _ => null,
        };
        if (environment is null || kdf is null || Email is null || ProtectedUserKey is null)
        {
            return null;
        }

        return new SavedAccount
        {
            Id = id,
            Email = Email,
            Environment = environment,
            Kdf = kdf,
            PasswordSalt = PasswordSalt,
            ProtectedUserKey = ProtectedUserKey,
            AddedAt = AddedAt,
            BadgeLabel = BadgeLabel,
            BadgeColor = BadgeColor,
            AutoLockMinutes = AutoLockMinutes,
            TimeoutAction = Enum.TryParse<TimeoutAction>(TimeoutAction, out var action) ? action : null,
        };
    }
}

internal sealed record CustomUrlsFile(string? Base, string? WebVault, string? Api, string? Identity, string? Icons, string? Notifications)
{
    public static CustomUrlsFile From(CustomUrls urls) => new(
        urls.Base?.AbsoluteUri, urls.WebVault?.AbsoluteUri, urls.Api?.AbsoluteUri, urls.Identity?.AbsoluteUri,
        urls.Icons?.AbsoluteUri, urls.Notifications?.AbsoluteUri);

    public CustomUrls ToUrls() => new(
        Url(Base), Url(WebVault), Url(Api), Url(Identity), Url(Icons), Url(Notifications));

    private static Uri? Url(string? text) => text is null ? null : new Uri(text);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(AccountFile))]
[JsonSerializable(typeof(CustomHeader[]))]
[JsonSerializable(typeof(SettingsFile))]
[JsonSerializable(typeof(PinFile))]
internal sealed partial class StoreJsonContext : JsonSerializerContext;

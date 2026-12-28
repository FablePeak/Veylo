using System.Collections.Concurrent;
using System.Security.Cryptography;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// Finds the key of each item: the user key, an organization key, or the item's own key wrapped by either. Dispose it
/// when the vault locks: that clears every key it opened. The user key stays the caller's.
/// </summary>
public sealed class Keyring : IDisposable
{
    private readonly Dictionary<string, SymmetricKeyPair> _organizationKeys = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failedOrganizations = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(string? Organization, string ItemKey), SymmetricKeyPair> _itemKeys = new();

    /// <summary>The account's RSA private key, for what others wrapped for it; null when it does not open.</summary>
    public static RsaPrivateKey? PrivateKey(SyncResponse.ProfileData profile, SymmetricKeyPair userKey)
    {
        var wrapped = profile.PrivateKey ?? (userKey.IsV2 ? profile.AccountKeys?.WrappedPrivateKey : null);
        return wrapped is null ? null : OpenPrivateKey(wrapped, userKey);
    }

    public Keyring(SymmetricKeyPair userKey, SyncResponse.ProfileData profile)
    {
        UserKey = userKey;
        var organizations = profile.Organizations ?? [];
        using var privateKey = PrivateKey(profile, userKey);
        foreach (var organization in organizations)
        {
            if (privateKey is not null && organization.Key is { } wrapped && OpenOrganizationKey(wrapped, privateKey) is { } key)
            {
                _organizationKeys[organization.Id] = key;
            }
            else
            {
                _failedOrganizations.Add(organization.Id);
            }
        }
    }

    public SymmetricKeyPair UserKey { get; }

    /// <summary>Organizations whose key could not be opened: their items stay hidden.</summary>
    public IReadOnlySet<string> FailedOrganizations => _failedOrganizations;

    /// <summary>Whether there is a user or organization key for this item. Its own key may still not open.</summary>
    public bool HasOwner(SyncResponse.Cipher cipher) =>
        cipher.OrganizationId is not { } organization || _organizationKeys.ContainsKey(organization);

    /// <summary>The key for the fields of this item, or null when there is none. Do not dispose it.</summary>
    public SymmetricKeyPair? Key(SyncResponse.Cipher cipher) => Key(cipher.OrganizationId, cipher.Key);

    /// <summary>The same from the two encrypted fields it needs, so that the decoded item need not be kept.</summary>
    public SymmetricKeyPair? Key(string? organizationId, string? itemKey)
    {
        var owner = organizationId is null ? UserKey : _organizationKeys.GetValueOrDefault(organizationId);
        if (owner is null || itemKey is null)
        {
            return owner;
        }

        if (_itemKeys.TryGetValue((organizationId, itemKey), out var known))
        {
            return known;
        }

        if (OpenKey(itemKey, owner) is not { } opened) return null;
        var kept = _itemKeys.GetOrAdd((organizationId, itemKey), opened);
        // Another thread opened the same key first.
        if (!ReferenceEquals(kept, opened)) opened.Dispose();
        return kept;
    }

    public void Dispose()
    {
        foreach (var key in _organizationKeys.Values.Concat(_itemKeys.Values))
        {
            key.Dispose();
        }

        _organizationKeys.Clear();
        _itemKeys.Clear();
    }

    private static SymmetricKeyPair? OpenKey(string wrapped, SymmetricKeyPair owner)
    {
        byte[]? raw = null;
        try
        {
            raw = EncString.Parse(wrapped).Decrypt(owner);
            return SymmetricKeyPair.FromCombined(raw);
        }
        catch (CryptoException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    private static RsaPrivateKey? OpenPrivateKey(string wrapped, SymmetricKeyPair userKey)
    {
        byte[]? der = null;
        try
        {
            der = EncString.Parse(wrapped).Decrypt(userKey);
            return new RsaPrivateKey(der);
        }
        catch (CryptoException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(der);
        }
    }

    private static SymmetricKeyPair? OpenOrganizationKey(string wrapped, RsaPrivateKey privateKey)
    {
        byte[]? raw = null;
        try
        {
            raw = privateKey.Decrypt(wrapped);
            return SymmetricKeyPair.FromCombined(raw);
        }
        catch (CryptoException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }
}

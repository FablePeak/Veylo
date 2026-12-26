using System.Security.Cryptography;
using Veylo.Crypto;
using Veylo.Vault;

namespace Veylo.Sessions;

public sealed partial class AccountSession
{
    /// <summary>Organizations whose vault this account may import into and export.</summary>
    public IReadOnlyList<Grouping> TransferOrganizations
    {
        get
        {
            var allowed = (_profile?.Organizations ?? []).Where(organization => organization.CanImportExport)
                .Select(organization => organization.Id).ToHashSet(StringComparer.Ordinal);
            return [.. Organizations.Where(organization => allowed.Contains(organization.Id))];
        }
    }

    /// <summary>
    /// The personal vault, or an organization's, as a file. It is made from the synced, still encrypted payload, so
    /// that it holds what the server holds. Attachments and the Trash are left out.
    /// </summary>
    public Task<ExportFile> ExportAsync(ExportFormat format, string? filePassword = null, string? organizationId = null)
    {
        _closed.ThrowIfCancellationRequested();
        var data = _payload;
        return data.Length == 0
            ? Task.FromException<ExportFile>(new SessionException(SessionError.Offline))
            : WithKeyCopyAsync(_userKey, key => VaultExport.File(data, key, format, filePassword, organizationId));
    }

    /// <summary>Reads an import file. An account-encrypted export of this account is opened with its key.</summary>
    /// <exception cref="ImportException">The file cannot be imported.</exception>
    public Task<ImportPreview> PreviewImportAsync(byte[] data, string? password = null)
    {
        _closed.ThrowIfCancellationRequested();
        return WithKeyCopyAsync(_userKey, key => VaultImport.Preview(data, password, key));
    }

    /// <summary>
    /// Encrypts the items, sends each request once and then syncs. Into an organization, the folders of the file
    /// become its collections.
    /// </summary>
    /// <returns>False when everything was confirmed but the sync after it failed.</returns>
    /// <exception cref="ImportDeliveryException">A request was not confirmed; nothing after it was sent.</exception>
    public async Task<bool> ImportAsync(
        IReadOnlyList<ImportedItem> items, IReadOnlyList<string> folders, string? organizationId = null)
    {
        var client = Client();
        var target = organizationId is null
            ? _userKey
            : _keyring?.Key(organizationId, null) ?? throw new SessionException(SessionError.NotAllowed);
        var bodies = await WithKeyCopyAsync(target, key => VaultImport.Bodies(items, folders, key, organizationId));
        // Locked while it was being encrypted: nothing is sent.
        _closed.ThrowIfCancellationRequested();
        await ImportDelivery.SendAsync(bodies, body => organizationId is null
            ? client.ImportCiphersAsync(body, _closed)
            : client.ImportOrganizationCiphersAsync(body, organizationId, _closed));
        try
        {
            await RefreshAsync();
            return true;
        }
        catch (Exception error) when (error is ApiException or SessionException or OperationCanceledException
            or HttpRequestException or IOException or ObjectDisposedException)
        {
            // Everything arrived. A failed read must not invite a second import.
            return false;
        }
    }

    /// <summary>Runs slow work on another thread with a copy of a key: locking meanwhile clears the session's own.</summary>
    private static async Task<T> WithKeyCopyAsync<T>(SymmetricKeyPair key, Func<SymmetricKeyPair, T> work)
    {
        var combined = key.Combined();
        try
        {
            return await Task.Run(() =>
            {
                using var copy = SymmetricKeyPair.FromCombined(combined);
                return work(copy);
            });
        }
        finally
        {
            CryptographicOperations.ZeroMemory(combined);
        }
    }
}

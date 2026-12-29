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
    public async Task<ExportFile> ExportAsync(ExportFormat format, string? filePassword = null, string? organizationId = null)
    {
        CheckTransfer(organizationId);
        var data = _payload;
        if (data.Length == 0) throw new SessionException(SessionError.Offline);
        var file = await WithKeyCopyAsync(_userKey, key => VaultExport.File(data, key, format, filePassword, organizationId));
        try
        {
            CheckTransfer(organizationId);
            return file;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(file.Data);
            throw;
        }
    }

    // A sync can revoke permission while the dialog is open or the background work is running.
    private void CheckTransfer(string? organizationId)
    {
        _closed.ThrowIfCancellationRequested();
        if (organizationId is not null && !TransferOrganizations.Any(group => group.Id == organizationId))
        {
            throw new SessionException(SessionError.NotAllowed);
        }
    }

    /// <summary>Reads an import file. An account-encrypted export of this account is opened with its key.</summary>
    /// <exception cref="ImportException">The file cannot be imported.</exception>
    public async Task<ImportPreview> PreviewImportAsync(byte[] data, string? password = null)
    {
        _closed.ThrowIfCancellationRequested();
        var preview = await WithKeyCopyAsync(_userKey, key => VaultImport.Preview(data, password, key));
        _closed.ThrowIfCancellationRequested();
        return preview;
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
        CheckTransfer(organizationId);
        var client = Client();
        var target = organizationId is null
            ? _userKey
            : _vault?.Keyring.Key(organizationId, null) ?? throw new SessionException(SessionError.NotAllowed);
        IReadOnlyList<Grouping> existing = organizationId is null
            ? Folders
            : [.. Organizations.Where(group => group.Id == organizationId)
                .SelectMany(group => group.Children).Where(collection => collection.CanManage)];
        var bodies = await WithKeyCopyAsync(target, key => VaultImport.Bodies(items, folders, key, organizationId, existing));
        await ImportDelivery.SendAsync(bodies, body => organizationId is null
            ? client.ImportCiphersAsync(body, _closed)
            : client.ImportOrganizationCiphersAsync(body, organizationId, _closed),
            beforeSend: () => CheckTransfer(organizationId));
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

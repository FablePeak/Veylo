using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.Services;

/// <summary>One account's decoded vault: a signed-in session, or the made-up sample data.</summary>
public interface IVaultSource : IAsyncDisposable
{
    SavedAccount Account { get; }

    IReadOnlyList<VaultItem> Items { get; }

    IReadOnlyList<Grouping> Folders { get; }

    IReadOnlyList<Grouping> Organizations { get; }

    IReadOnlyList<SendItem> Sends { get; }

    int HiddenCount { get; }

    /// <summary>Sites that share sign-ins, as the account's server says.</summary>
    EquivalentDomains Equivalents => EquivalentDomains.None;

    DateTimeOffset? LastSynced { get; }

    /// <summary>The time at the account's server, once an answer told it.</summary>
    ServerClock? Clock => null;

    bool IsSyncing { get; }

    SyncProblem Problem { get; }

    /// <summary>False while changes cannot reach the server: offline, or signed out by it.</summary>
    bool CanWrite { get; }

    event Action? Changed;

    Task RefreshAsync();

    // Writing. Each call brings the items up to date before it returns.

    Task<string> CreateAsync(
        CipherKind kind, CipherEdit edit, string? organizationId = null, IReadOnlyList<string>? collectionIds = null);

    /// <exception cref="CompatibilityException">The item is read-only here.</exception>
    Task UpdateAsync(string id, CipherEdit edit);

    Task<string> CreateFolderAsync(string name);

    /// <summary>Folder ids to their new full names.</summary>
    Task RenameFoldersAsync(IReadOnlyDictionary<string, string> names);

    Task DeleteFolderAsync(string id);

    Task TrashAsync(string id);

    Task RestoreAsync(string id);

    Task ArchiveAsync(string id);

    Task UnarchiveAsync(string id);

    Task DeleteForeverAsync(string id);

    Task MoveAsync(IReadOnlyList<string> ids, string? folderId);

    Task TrashAsync(IReadOnlyList<string> ids);

    Task RestoreAsync(IReadOnlyList<string> ids);

    Task ArchiveAsync(IReadOnlyList<string> ids);

    Task DeleteForeverAsync(IReadOnlyList<string> ids);

    Task ShareAsync(string id, string organizationId, IReadOnlyList<string> collectionIds);

    Task SetCollectionsAsync(string id, IReadOnlyList<string> collectionIds);

    Task LeaveOrganizationAsync(string id);

    Task<Stream> OpenAttachmentAsync(string itemId, VaultAttachment attachment);

    Task AddStagedAttachmentAsync(string itemId, string name, StagedFile file);

    Task AddAttachmentAsync(string itemId, string name, byte[] contents);

    Task DeleteAttachmentAsync(string itemId, string attachmentId);

    // Import and export

    /// <summary>Organizations whose vault this account may import into and export.</summary>
    IReadOnlyList<Grouping> TransferOrganizations => [];

    /// <summary>The personal vault, or an organization's, as a file.</summary>
    Task<ExportFile> ExportAsync(ExportFormat format, string? filePassword = null, string? organizationId = null);

    /// <exception cref="ImportException">The file cannot be imported.</exception>
    Task<ImportPreview> PreviewImportAsync(byte[] data, string? password = null);

    /// <summary>Sends the items to the vault, each request once.</summary>
    /// <returns>False when everything was confirmed but the sync after it failed.</returns>
    /// <exception cref="ImportDeliveryException">A request was not confirmed; nothing after it was sent.</exception>
    Task<bool> ImportAsync(IReadOnlyList<ImportedItem> items, IReadOnlyList<string> folders, string? organizationId = null);

    // Sends

    /// <summary>The link that opens a Send, or null when the server has no web vault address.</summary>
    Uri? SendLink(SendItem send);

    /// <summary>Creates a Send and returns its link.</summary>
    Task<Uri?> CreateSendAsync(SendDraft draft);

    /// <summary>Changes a Send, keeping its link.</summary>
    Task UpdateSendAsync(SendItem send, SendDraft draft, bool removePassword);

    Task DeleteSendAsync(string id);

    /// <summary>A file Send's contents. The server counts this as one view, and checks the password.</summary>
    Task<Stream> OpenSendFileAsync(SendItem send, string? password);
}

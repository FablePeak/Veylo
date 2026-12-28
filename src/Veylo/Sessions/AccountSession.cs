using Veylo.Services;
using System.Text;
using Veylo.Crypto;
using Veylo.Vault;

namespace Veylo.Sessions;

/// <summary>Why the last sync did not work. The app words it.</summary>
public enum SyncProblem
{
    None,

    /// <summary>No connection has been set up: the saved vault is shown.</summary>
    Offline,

    /// <summary>The server no longer accepts the sign-in. The saved vault is still available.</summary>
    SignInExpired,

    /// <summary>The server could not be reached or understood; the saved vault is unchanged.</summary>
    Failed,
}

/// <summary>A change was asked for that the session cannot make.</summary>
public sealed class SessionException(SessionError error) : Exception($"Refused: {error}")
{
    public SessionError Error => error;
}

public enum SessionError
{
    Offline,

    /// <summary>The item, organization or collection is not there, or not this account's to write.</summary>
    NotAllowed,

    /// <summary>The master password does not open this account.</summary>
    WrongPassword,
}

/// <summary>What sessions need from outside.</summary>
public sealed class SessionServices
{
    public required AccountStore Store { get; init; }

    /// <summary>A client for a server, with the account's extra headers.</summary>
    public required Func<ServerEnvironment, IReadOnlyList<CustomHeader>, VaultClient> MakeClient { get; init; }

    /// <summary>How to reach the live-update hub, or null for no live updates.</summary>
    public Func<ServerEnvironment, string, IReadOnlyList<CustomHeader>, SocketConnector>? MakeSocket { get; init; }

    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>How long changes are gathered before they are fetched.</summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(800);

    /// <summary>How often the server is asked whether anything changed.</summary>
    public TimeSpan Period { get; init; } = TimeSpan.FromSeconds(300);
}

/// <summary>
/// One unlocked account: its key, decrypted vault, server connection and live sync. Use it from the thread that made
/// it (the UI thread); <see cref="Changed"/> is raised there.
/// </summary>
public sealed partial class AccountSession : IVaultSource
{
    /// <summary>Beyond this many changed items, one full sync is cheaper than fetching each.</summary>
    private const int MaxSingleReloads = 20;

    private readonly SessionServices _services;
    private readonly SymmetricKeyPair _userKey;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly SingleFlight _fullSync = new();
    private readonly CancellationTokenSource _closing = new();
    private readonly CancellationToken _closed;
    private readonly HashSet<string> _pendingIds = new(StringComparer.Ordinal);

    private VaultClient? _client;
    private IReadOnlyList<CustomHeader>? _headers;
    private Keyring? _keyring;
    private SyncResponse.ProfileData? _profile;
    private byte[] _payload = [];

    /// <summary>Whether the store has <see cref="_payload"/> too.</summary>
    private bool _isStored;

    private Dictionary<string, CipherMeta> _ciphers = [with(StringComparer.Ordinal)];
    private IReadOnlyDictionary<string, CipherFingerprint> _fingerprints = new Dictionary<string, CipherFingerprint>();

    /// <summary>The server's revision date at the last sync: while it is the same, there is nothing new.</summary>
    private string? _knownRevision;

    private bool _pendingFull;
    private CancellationTokenSource? _debounce;
    private LiveSync? _live;
    private ITimer? _periodic;

    /// <param name="userKey">The session owns it from now on and clears it when it closes.</param>
    /// <param name="client">The client that just signed in, or null to make one from the stored token.</param>
    public AccountSession(SavedAccount account, SymmetricKeyPair userKey, SessionServices services, VaultClient? client = null)
    {
        Account = account;
        _userKey = userKey;
        _services = services;
        _client = client;
        _closed = _closing.Token;
    }

    public string Id => Account.Id;

    public SavedAccount Account { get; private set; }

    public IReadOnlyList<VaultItem> Items { get; private set; } = [];

    public IReadOnlyList<Grouping> Folders { get; private set; } = [];

    public IReadOnlyList<Grouping> Organizations { get; private set; } = [];

    public IReadOnlyList<SendItem> Sends { get; private set; } = [];

    public int HiddenCount { get; private set; }

    public EquivalentDomains Equivalents { get; private set; } = EquivalentDomains.None;

    public DomainRules? DomainRules { get; private set; }

    public DateTimeOffset? LastSynced { get; private set; }

    public ServerClock? Clock => _client?.Clock;

    public bool IsSyncing { get; private set; }

    public SyncProblem Problem { get; private set; }

    public bool CanWrite => _client is not null && Problem == SyncProblem.None && !_closed.IsCancellationRequested;

    /// <summary>Raised when the items or the state of syncing change.</summary>
    public event Action? Changed;

    /// <summary>The work that changes scheduled, for tests to wait on.</summary>
    internal Task Pending { get; private set; } = Task.CompletedTask;

    /// <summary>Shows the saved vault, if there is one and it opens. No network is needed.</summary>
    public void OpenCache()
    {
        if (_services.Store.LoadCache(Id, _userKey) is not { } cache)
        {
            return;
        }

        try
        {
            Load(cache, changed: null);
            _isStored = true;
        }
        catch (ApiException)
        {
            // A cache that does not open is replaced by the next sync.
        }
    }

    // Sync

    /// <summary>
    /// Pulls the whole vault, saves the (still encrypted) payload, rebuilds, then listens for live changes. While a
    /// full sync is already downloading, a new call waits for that one instead of starting a second download.
    /// </summary>
    public Task RefreshAsync()
    {
        _closed.ThrowIfCancellationRequested();
        if (_client is not { } client)
        {
            Report(SyncProblem.Offline);
            return Task.FromException(new SessionException(SessionError.Offline));
        }

        return _fullSync.RunAsync(async flight =>
        {
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(flight, _closed);
            IsSyncing = true;
            Changed?.Invoke();
            try
            {
                // Asked first: a change landing during the sync then shows up as a newer revision next time.
                string? revision = null;
                try
                {
                    revision = await client.RevisionDateAsync(cancel.Token);
                }
                catch (ApiException)
                {
                    // Without it, the next check syncs again.
                }

                var data = await client.SyncDataAsync(cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                // Mostly nothing changed, above all after unlocking: then there is nothing to decrypt or to save.
                if (_payload.Length == 0 || !_payload.AsSpan().SequenceEqual(data)) Load(data, changed: null);
                Saved(revision);
                await StartLiveSyncAsync(client);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                Problem = Classify(error);
                throw;
            }
            finally
            {
                IsSyncing = false;
                Changed?.Invoke();
            }
        });
    }

    /// <summary>
    /// Brings just these items up to date: each is fetched on its own and put into the saved payload, and only they are
    /// decrypted again. <paramref name="removed"/> were deleted for good and are dropped without asking. Falls back to a
    /// full sync for many items, or if anything goes wrong, so that the vault never ends up stale.
    /// </summary>
    public async Task ReloadAsync(IReadOnlyCollection<string> ids, IReadOnlyCollection<string>? removed = null)
    {
        removed ??= [];
        var client = Client();
        if (ids.Count == 0 && removed.Count == 0)
        {
            return;
        }

        if (ids.Count > MaxSingleReloads || _payload.Length == 0)
        {
            await RefreshAsync();
            return;
        }

        // A full sync already downloading would replace the payload under us; let it land first.
        await _fullSync.WaitAsync();
        try
        {
            var revision = await client.RevisionDateAsync(_closed);
            var changes = new Dictionary<string, byte[]?>(StringComparer.Ordinal);
            foreach (var id in removed)
            {
                changes[id] = null;
            }

            foreach (var id in ids)
            {
                if (!removed.Contains(id))
                {
                    changes[id] = await client.CipherDataAsync(id, _closed);
                }
            }

            _closed.ThrowIfCancellationRequested();
            var data = SyncPayload.ReplacingCiphers(_payload, changes)
                ?? throw new ApiException(new ApiError.UnexpectedResponse(-1, "cipher"));
            Load(data, new HashSet<string>([.. ids, .. removed], StringComparer.Ordinal));
            Saved(revision);
            Changed?.Invoke();
        }
        catch (ApiException error) when (error.Error is ApiError.Http { Status: -1 })
        {
            // No connection: a full sync would fail the same way, only after downloading far more.
            Report(SyncProblem.Failed);
            throw;
        }
        catch (ApiException)
        {
            // An item gone or out of reach, say.
            await RefreshAsync();
        }
    }

    /// <summary>A full sync only if the server's revision moved since the last one.</summary>
    public async Task SyncIfChangedAsync()
    {
        if (_client is not { } client)
        {
            return;
        }

        // A sync is already downloading: it brings everything this check would.
        if (_fullSync.IsRunning)
        {
            await _fullSync.WaitAsync();
            return;
        }

        if (_knownRevision is not { } known)
        {
            await RefreshAsync();
            return;
        }

        string now;
        try
        {
            now = await client.RevisionDateAsync(_closed);
        }
        catch (ApiException error)
        {
            // The cheap check failed (offline, slow, signed out): do not fall back to downloading the whole vault.
            Report(Classify(error));
            throw;
        }

        if (now != known)
        {
            await RefreshAsync();
            return;
        }

        LastSynced = _services.Time.GetUtcNow();
        Report(SyncProblem.None);
        await StartLiveSyncAsync(client);
    }

    /// <summary>Reconnects with the stored refresh token, then syncs. A failure keeps the saved vault.</summary>
    public async Task ResumeAsync()
    {
        try
        {
            if (await _services.Store.RefreshTokenAsync(Id, _userKey, _closed) is not { } token)
            {
                Report(SyncProblem.SignInExpired);
                return;
            }

            _headers ??= await _services.Store.HeadersAsync(Id, _closed);
            var client = _client ??= _services.MakeClient(Account.Environment, _headers);
            client.Restore(token);
            await RenewAsync(client);
            await RefreshAsync();
        }
        catch (ApiException error)
        {
            Report(Classify(error));
        }
    }

    /// <summary>Gets a new access token and keeps the refresh token that came with it.</summary>
    private async Task RenewAsync(VaultClient client)
    {
        var token = await client.RefreshAccessTokenAsync(_closed);
        // Closing clears the key that seals the token.
        _closed.ThrowIfCancellationRequested();
        await _services.Store.SetRefreshTokenAsync(token, Id, _userKey, _closed);
    }

    /// <summary>Checks for changes soon: several calls in a row make one check.</summary>
    public void ScheduleSync()
    {
        if (_closed.IsCancellationRequested)
        {
            return;
        }

        _debounce?.Cancel();
        var debounce = CancellationTokenSource.CreateLinkedTokenSource(_closed);
        _debounce = debounce;
        Pending = RunPendingAsync(debounce);
    }

    /// <summary>What live notifications said: one item each, or something that needs a full sync.</summary>
    internal void Received(IReadOnlyList<LiveChange> changes)
    {
        foreach (var change in changes)
        {
            switch (change)
            {
                case LiveChange.Item item:
                    _pendingIds.Add(item.Id);
                    break;
                case LiveChange.Other:
                    _pendingFull = true;
                    break;
            }
        }

        ScheduleSync();
    }

    // Writing

    public async Task<string> CreateAsync(
        CipherKind kind, CipherEdit edit, string? organizationId = null, IReadOnlyList<string>? collectionIds = null)
    {
        var client = Client();
        var now = _services.Time.GetUtcNow();
        string id;
        if (organizationId is null)
        {
            id = await client.CreateCipherAsync(CipherEditor.NewCipher(kind, edit, _userKey, now), _closed);
        }
        else
        {
            var organization = Organizations.FirstOrDefault(candidate => candidate.Id == organizationId);
            if (organization is null || collectionIds is not { Count: > 0 }
                || !collectionIds.All(wanted => organization.Children.Any(collection => collection.Id == wanted && collection.CanWrite))
                || _keyring?.Key(organizationId, null) is not { } key)
            {
                throw new SessionException(SessionError.NotAllowed);
            }

            var cipher = System.Text.Json.Nodes.JsonNode.Parse(CipherEditor.NewCipher(kind, edit, key, now))!.AsObject();
            cipher["organizationId"] = organizationId;
            cipher["folderId"] = null;
            id = await client.CreateOrganizationCipherAsync(Encoding.UTF8.GetBytes(cipher.ToJsonString()), collectionIds, _closed);
        }

        await ReloadAsync([id]);
        return id;
    }

    /// <summary>Checks every id before any request, so that a mixed batch cannot change part of a vault.</summary>
    /// <exception cref="CompatibilityException">One of the items is read-only here.</exception>
    public void RequireWritable(IEnumerable<string> ids)
    {
        foreach (var id in ids)
        {
            var cipher = Meta(id);
            CipherEditor.RequireSupportedType(cipher.Type, cipher.HasFieldData);
        }
    }

    public async Task UpdateAsync(string id, CipherEdit edit)
    {
        RequireWritable([id]);
        var client = Client();
        var body = CipherEditor.UpdatedCipher(Raw(id), edit, ItemKey(id), _services.Time.GetUtcNow());
        await client.UpdateCipherAsync(id, body, _closed);
        await ReloadAsync([id]);
    }

    public async Task<string> CreateFolderAsync(string name)
    {
        var id = await Client().CreateFolderAsync(Encrypted(name), _closed);
        await RefreshAsync();
        return id;
    }

    /// <summary>Renames folders (id to new full name), then syncs once.</summary>
    public async Task RenameFoldersAsync(IReadOnlyDictionary<string, string> names)
    {
        var client = Client();
        foreach (var (id, name) in names)
        {
            await client.RenameFolderAsync(id, Encrypted(name), _closed);
        }

        await RefreshAsync();
    }

    public async Task DeleteFolderAsync(string id)
    {
        await Client().DeleteFolderAsync(id, _closed);
        await RefreshAsync();
    }

    public Task TrashAsync(string id) => ChangeOneAsync(id, static (client, id, cancel) => client.TrashCipherAsync(id, cancel));

    public Task RestoreAsync(string id) => ChangeOneAsync(id, static (client, id, cancel) => client.RestoreCipherAsync(id, cancel));

    public Task ArchiveAsync(string id) => ChangeOneAsync(id, static (client, id, cancel) => client.ArchiveCipherAsync(id, cancel));

    public Task UnarchiveAsync(string id) => ChangeOneAsync(id, static (client, id, cancel) => client.UnarchiveCipherAsync(id, cancel));

    public async Task DeleteForeverAsync(string id)
    {
        RequireWritable([id]);
        await Client().DeleteCipherAsync(id, _closed);
        await ReloadAsync([], [id]);
    }

    /// <summary>One request for many items: moves them into a folder, or out of any with null.</summary>
    public Task MoveAsync(IReadOnlyList<string> ids, string? folderId) =>
        ChangeManyAsync(ids, (client, batch, cancel) => client.MoveCiphersAsync(batch, folderId, cancel));

    public Task TrashAsync(IReadOnlyList<string> ids) =>
        ChangeManyAsync(ids, static (client, batch, cancel) => client.TrashCiphersAsync(batch, cancel));

    public Task RestoreAsync(IReadOnlyList<string> ids) =>
        ChangeManyAsync(ids, static (client, batch, cancel) => client.RestoreCiphersAsync(batch, cancel));

    public Task ArchiveAsync(IReadOnlyList<string> ids) =>
        ChangeManyAsync(ids, static (client, batch, cancel) => client.ArchiveCiphersAsync(batch, cancel));

    public Task DeleteForeverAsync(IReadOnlyList<string> ids) =>
        ChangeManyAsync(ids, static (client, batch, cancel) => client.DeleteCiphersAsync(batch, cancel), removes: true);

    /// <summary>Moves a personal item into an organization and its collections.</summary>
    public async Task ShareAsync(string id, string organizationId, IReadOnlyList<string> collectionIds)
    {
        RequireWritable([id]);
        var client = Client();
        var organizationKey = _keyring?.Key(organizationId, null) ?? throw new SessionException(SessionError.NotAllowed);
        var cipher = CipherEditor.SharedCipher(Raw(id), ItemKey(id), organizationKey, organizationId);
        await client.ShareCipherAsync(id, cipher, collectionIds, _closed);
        await ReloadAsync([id]);
    }

    public async Task SetCollectionsAsync(string id, IReadOnlyList<string> collectionIds)
    {
        RequireWritable([id]);
        await Client().SetCollectionsAsync(id, collectionIds, _closed);
        await ReloadAsync([id]);
    }

    public async Task LeaveOrganizationAsync(string id)
    {
        await Client().LeaveOrganizationAsync(id, _closed);
        await RefreshAsync();
    }

    // Attachments

    public async Task<Stream> OpenAttachmentAsync(string itemId, VaultAttachment attachment)
    {
        var file = StagedFile.CreateTemporary();
        try
        {
            await Client().DownloadAttachmentAsync(itemId, attachment.Id, attachment.Url, _closed, file);
            _closed.ThrowIfCancellationRequested();
            var itemKey = ItemKey(itemId);
            if (attachment.WrappedKey is not { } wrapped)
                return await OpenFileAsync(file, itemKey);

            var raw = EncString.Parse(wrapped).Decrypt(itemKey);
            try
            {
                using var key = SymmetricKeyPair.FromCombined(raw);
                return await OpenFileAsync(file, key);
            }
            finally
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(raw);
            }
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    async Task<Stream> OpenFileAsync(Stream file, SymmetricKeyPair key)
    {
        if (!key.IsV2) return await EncryptedFile.OpenAsync(file, key, cancel: _closed);
        // A legacy attachment without a separate file key can use the item's one-shot COSE format.
        var data = new byte[checked((int)file.Length)];
        await file.ReadExactlyAsync(data, _closed);
        file.Dispose();
        return new MemoryStream(EncArrayBuffer.Decrypt(data, key), writable: false);
    }

    public async Task AddStagedAttachmentAsync(string itemId, string name, StagedFile file)
    {
        RequireWritable([itemId]);
        await file.UploadAsync(Client(), itemId, name, ItemKey(itemId), _closed);
        await ReloadAsync([itemId]);
    }

    public async Task AddAttachmentAsync(string itemId, string name, byte[] contents)
    {
        RequireWritable([itemId]);
        var client = Client();
        var sealedFile = SealedAttachment.Seal(name, contents, ItemKey(itemId));
        await client.UploadAttachmentAsync(itemId, sealedFile.FileName, sealedFile.Key, sealedFile.Encrypted, _closed);
        await ReloadAsync([itemId]);
    }

    public async Task DeleteAttachmentAsync(string itemId, string attachmentId)
    {
        RequireWritable([itemId]);
        await Client().DeleteAttachmentAsync(itemId, attachmentId, _closed);
        await ReloadAsync([itemId]);
    }

    // Sends

    public Uri? SendLink(SendItem send) => Account.Environment.SendLink(send.AccessId, send.KeyMaterial);

    /// <summary>Creates a Send and returns its link.</summary>
    public async Task<Uri?> CreateSendAsync(SendDraft draft)
    {
        var client = Client();
        var sealedSend = draft.Seal(_userKey);
        var created = await client.CreateSendAsync(sealedSend, _closed);
        // The Send exists from here on: a sync that fails must not lose its link.
        await SyncAfterSendAsync();
        return created.AccessId is { } accessId ? Account.Environment.SendLink(accessId, sealedSend.KeyMaterial) : null;
    }

    public async Task UpdateSendAsync(SendItem send, SendDraft draft, bool removePassword)
    {
        var client = Client();
        var sealedSend = draft.Seal(_userKey, send.KeyMaterial, send.AuthType);
        await client.UpdateSendAsync(send.Id, sealedSend.Body, _closed);
        if (removePassword)
        {
            await client.RemoveSendPasswordAsync(send.Id, _closed);
        }

        await SyncAfterSendAsync();
    }

    public async Task DeleteSendAsync(string id)
    {
        await Client().DeleteSendAsync(id, _closed);
        // Gone from the list even when the sync that follows fails.
        Sends = [.. Sends.Where(send => send.Id != id)];
        Changed?.Invoke();
        await SyncAfterSendAsync();
    }

    /// <summary>
    /// A file Send's contents. An owner has no download route of their own: this opens it as a recipient, so the
    /// server counts a view and checks the password.
    /// </summary>
    public async Task<Stream> OpenSendFileAsync(SendItem send, string? password)
    {
        var client = Client();
        var fileId = send.FileId ?? throw new SessionException(SessionError.NotAllowed);
        var hash = password is null ? null : SendCrypto.PasswordHash(password, send.KeyMaterial);
        // Bitwarden's route takes the access id; Vaultwarden's takes the Send's UUID.
        var id = Account.Environment.IsOfficialCloud ? send.AccessId : send.Id;
        var file = StagedFile.CreateTemporary();
        try
        {
            await client.AccessSendFileAsync(id, fileId, hash, _closed, file);
            _closed.ThrowIfCancellationRequested();
            using var key = SendCrypto.Key(send.KeyMaterial);
            var contents = await EncryptedFile.OpenAsync(file, key, cancel: _closed);
            try
            {
                // The view count just went up. A failed sync need not prevent saving the file.
                await SyncAfterSendAsync();
                _closed.ThrowIfCancellationRequested();
                return contents;
            }
            catch
            {
                await contents.DisposeAsync();
                throw;
            }
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    /// <summary>Brings a changed Send into the list. A failure shows as the usual sync problem.</summary>
    private async Task SyncAfterSendAsync()
    {
        try
        {
            // A sync already downloading may not have the change.
            await _fullSync.WaitAsync();
            await RefreshAsync();
        }
        catch (ApiException)
        {
        }
    }

    internal Task EnableHelloAsync(HelloStore hello, SavedAccount account, Func<bool> stillOpen) =>
        hello.EnableAsync(account, () =>
        {
            _closed.ThrowIfCancellationRequested();
            if (!stillOpen()) throw new OperationCanceledException();
            return _userKey.Combined();
        });

    /// <summary>Seals this account's key with a PIN. Slow on purpose.</summary>
    public async Task<bool> EnablePinAsync(PinStore pins, SavedAccount account, string pin, bool persistent)
    {
        // A copy: locking meanwhile clears the session's own.
        var combined = _userKey.Combined();
        try
        {
            return await Task.Run(() =>
            {
                using var key = SymmetricKeyPair.FromCombined(combined);
                return pins.Enable(account, pin, key, persistent);
            });
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(combined);
        }
    }

    /// <summary>Stops background work and clears the keys. The session is then discarded.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_closed.IsCancellationRequested)
        {
            return;
        }

        await _closing.CancelAsync();
        _fullSync.Cancel();
        _periodic?.Dispose();
        var live = _live;
        _live = null;
        _keyring?.Dispose();
        _keyring = null;
        _userKey.Dispose();
        Items = [];
        Folders = [];
        Organizations = [];
        Sends = [];
        _closing.Dispose();
        if (live is not null)
        {
            await live.DisposeAsync();
        }
    }

    private static SyncProblem Classify(Exception error) =>
        error is ApiException { Error: ApiError.Http { Status: 401 } } ? SyncProblem.SignInExpired : SyncProblem.Failed;

    private void Report(SyncProblem problem)
    {
        Problem = problem;
        Changed?.Invoke();
    }

    private VaultClient Client()
    {
        _closed.ThrowIfCancellationRequested();
        return _client ?? throw new SessionException(SessionError.Offline);
    }

    private CipherMeta Meta(string id) =>
        _ciphers.TryGetValue(id, out var cipher) ? cipher : throw new SessionException(SessionError.NotAllowed);

    private byte[] Raw(string id) =>
        CipherEditor.RawCipher(id, _payload) ?? throw new SessionException(SessionError.NotAllowed);

    /// <summary>The key of this item's fields: its own, the organization's, or the user key.</summary>
    private SymmetricKeyPair ItemKey(string id)
    {
        var cipher = Meta(id);
        return _keyring?.Key(cipher.OrganizationId, cipher.ItemKey) ?? throw new SessionException(SessionError.NotAllowed);
    }

    private string Encrypted(string text) => EncString.Encrypt(Encoding.UTF8.GetBytes(text), _userKey).ToString();

    private async Task ChangeOneAsync(string id, Func<VaultClient, string, CancellationToken, Task> change)
    {
        RequireWritable([id]);
        await change(Client(), id, _closed);
        await ReloadAsync([id]);
    }

    private async Task ChangeManyAsync(
        IReadOnlyList<string> ids, Func<VaultClient, CipherBatch, CancellationToken, Task> change, bool removes = false)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var batch = CipherBatch.Require(ids.Select(id => (id, Meta(id).Type, Meta(id).HasFieldData)));
        await change(Client(), batch, _closed);
        if (removes)
        {
            await ReloadAsync([], ids);
        }
        else
        {
            await ReloadAsync(ids);
        }
    }

    /// <param name="changed">After a one-item update, the items that changed; the rest are kept as they are.</param>
    private void Load(byte[] data, HashSet<string>? changed)
    {
        Dictionary<string, VaultItem>? unchanged = null;
        Dictionary<string, DecodedItem>? reusable = null;
        if (changed is not null)
        {
            unchanged = new(StringComparer.Ordinal);
            foreach (var item in Items)
            {
                if (!changed.Contains(item.Id))
                {
                    unchanged.TryAdd(item.Id, item);
                }
            }
        }
        else
        {
            reusable = new(StringComparer.Ordinal);
            foreach (var item in Items)
            {
                if (_fingerprints.TryGetValue(item.Id, out var fingerprint))
                {
                    reusable.TryAdd(item.Id, new DecodedItem(fingerprint, item));
                }
            }
        }

        var vault = VaultDecoder.Decode(data, _userKey, Id, unchanged, reusable);
        _keyring?.Dispose();
        _keyring = vault.Keyring;
        _profile = vault.Sync.Profile;
        _payload = data;
        _isStored = false;
        _ciphers = vault.Sync.Ciphers.DistinctBy(cipher => cipher.Id)
            .ToDictionary(cipher => cipher.Id, CipherMeta.Of, StringComparer.Ordinal);
        _fingerprints = vault.Fingerprints;
        Items = vault.Items;
        Folders = vault.Folders;
        Organizations = vault.Organizations;
        Sends = vault.Sends;
        HiddenCount = vault.HiddenCount;
        Equivalents = vault.Equivalents;
        DomainRules = vault.DomainRules;
    }

    private void Saved(string? revision)
    {
        // One that could not be saved is tried again at the next sync.
        if (!_isStored) _isStored = _services.Store.SaveCache(_payload, Id, _userKey);
        _knownRevision = revision;
        LastSynced = _services.Time.GetUtcNow();
        Problem = SyncProblem.None;
    }

    private async Task RunPendingAsync(CancellationTokenSource debounce)
    {
        using (debounce)
        {
            try
            {
                await Task.Delay(_services.Debounce, _services.Time, debounce.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            // From here on the work runs to the end; a newer change waits for its own turn.
            if (ReferenceEquals(_debounce, debounce))
            {
                _debounce = null;
            }
        }

        var full = _pendingFull;
        string[] ids = [.. _pendingIds];
        _pendingFull = false;
        _pendingIds.Clear();

        async Task WorkAsync()
        {
            // A change that needs a full sync may have landed after the running one started: let that one finish, then
            // fetch again, so that the change is not missed until the next check.
            if (full)
            {
                await _fullSync.WaitAsync();
                await RefreshAsync();
            }
            else if (ids.Length > 0)
            {
                await ReloadAsync(ids);
            }
            else
            {
                await SyncIfChangedAsync();
            }
        }

        try
        {
            await WorkAsync();
        }
        catch (ApiException error) when (error.Error is ApiError.Http { Status: 401 })
        {
            // Only an expired access token is worth an immediate second try. A network failure would just repeat the
            // same slow download; the next trigger tries again.
            try
            {
                var client = Client();
                if (await _services.Store.RefreshTokenAsync(Id, _userKey, _closed) is { } stored)
                {
                    client.Restore(stored);
                }

                await RenewAsync(client);
                await WorkAsync();
            }
            catch (Exception retry) when (retry is ApiException or OperationCanceledException)
            {
                if (!_closed.IsCancellationRequested)
                {
                    Report(Classify(retry));
                }
            }
        }
        catch (Exception error) when (error is ApiException or OperationCanceledException or SessionException)
        {
            // Reported by the step that failed.
        }
    }

    private async Task StartLiveSyncAsync(VaultClient client)
    {
        if (_closed.IsCancellationRequested)
        {
            return;
        }

        _periodic ??= _services.Time.CreateTimer(_ => Post(ScheduleSync), null, _services.Period, _services.Period);
        if (_live is not null || _services.MakeSocket is not { } makeSocket || client.CurrentAccessToken is not { } token)
        {
            return;
        }

        _headers ??= await _services.Store.HeadersAsync(Id, _closed);
        var live = new LiveSync(
            makeSocket(Account.Environment, token, _headers), changes => Post(() => Received(changes)), _services.Time);
        _live = live;
        try
        {
            await live.StartAsync(_closed);
        }
        catch (Exception error) when (error is System.Net.WebSockets.WebSocketException or HttpRequestException or OperationCanceledException)
        {
            // Without live updates the periodic check still finds changes.
            if (ReferenceEquals(_live, live))
            {
                _live = null;
            }

            await live.DisposeAsync();
        }
    }

    /// <summary>Runs <paramref name="action"/> on the session's own thread.</summary>
    private void Post(Action action)
    {
        if (_context is null)
        {
            action();
        }
        else
        {
            _context.Post(static state => ((Action)state!)(), action);
        }
    }

    /// <summary>What a write needs to know of an item, without keeping its encrypted fields a second time.</summary>
    private sealed record CipherMeta(int Type, bool HasFieldData, string? OrganizationId, string? ItemKey)
    {
        public static CipherMeta Of(SyncResponse.Cipher cipher) =>
            new(cipher.Type, cipher.HasFieldData, cipher.OrganizationId, cipher.Key);
    }
}

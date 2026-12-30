using Veylo.Services;
using Veylo.Sessions;
using Veylo.Vault;

// Headless windows and AwAUI state are tied to the thread that made them.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Veylo.Tests;

sealed class FixedTimeProvider : TimeProvider
{
    public static readonly DateOnly Today = new(2026, 6, 15);

    public override DateTimeOffset GetUtcNow() => new(Today, new TimeOnly(12, 0), TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

/// <summary>A vault whose contents a test sets and changes.</summary>
sealed class FakeVaultSource(string id = "one", string email = "alex@example.com", ServerEnvironment? environment = null)
    : IVaultSource
{
    public SavedAccount Account { get; } = new()
    {
        Id = id,
        Email = email,
        Environment = environment ?? ServerEnvironment.Us,
        Kdf = new Veylo.Crypto.KdfConfig.Pbkdf2(600_000),
        ProtectedUserKey = "",
    };

    public List<VaultItem> Entries { get; } = [];

    public IReadOnlyList<VaultItem> Items => Entries;

    public ServerClock? Clock { get; set; }

    public IReadOnlyList<Grouping> Folders { get; set; } = [];

    public IReadOnlyList<Grouping> Organizations { get; set; } = [];

    public int HiddenCount => 0;

    public List<SendItem> SendList { get; } = [];

    public IReadOnlyList<SendItem> Sends => SendList;

    /// <summary>The Sends asked for: the draft, and for a change the Send and whether to remove its password.</summary>
    public List<(SendItem? Send, SendDraft Draft, bool RemovePassword)> SendWrites { get; } = [];

    public List<(string Id, string? Password)> SendDownloads { get; } = [];

    public Uri? SendLink(SendItem send) => new($"https://send.example/#{send.AccessId}");

    public Task<Uri?> CreateSendAsync(SendDraft draft)
    {
        if (WriteFailure is { } failure) return Task.FromException<Uri?>(failure);
        SendWrites.Add((null, draft, false));
        var send = AddSend(draft.Name, "send-" + SendWrites.Count);
        SendList[^1] = send = send with
        {
            Kind = draft.Content is SendContent.FileSend ? SendKind.File : SendKind.Text,
            Text = draft.Content is SendContent.TextSend text ? text.Value : null,
            HasPassword = draft.Password is not null,
            DeletionDate = draft.DeletionDate,
        };
        Change();
        return Task.FromResult(SendLink(send));
    }

    public Task UpdateSendAsync(SendItem send, SendDraft draft, bool removePassword)
    {
        if (WriteFailure is { } failure) return Task.FromException(failure);
        SendWrites.Add((send, draft, removePassword));
        var index = SendList.FindIndex(existing => existing.Id == send.Id);
        SendList[index] = SendList[index] with
        {
            Name = draft.Name,
            Text = draft.Content is SendContent.TextSend text ? text.Value : null,
        };
        Change();
        return Task.CompletedTask;
    }

    public Task DeleteSendAsync(string id)
    {
        if (WriteFailure is { } failure) return Task.FromException(failure);
        Calls.Add("delete-send " + id);
        SendList.RemoveAll(send => send.Id == id);
        Change();
        return Task.CompletedTask;
    }

    public Task<Stream> OpenSendFileAsync(SendItem send, string? password)
    {
        SendDownloads.Add((send.Id, password));
        return WriteFailure is { } failure ? Task.FromException<Stream>(failure)
            : Task.FromResult<Stream>(new MemoryStream(Files[send.Id], writable: false));
    }

    public SendItem AddSend(string name, string id, string? text = "made-up text")
    {
        var send = new SendItem
        {
            Id = id,
            AccountId = Account.Id,
            AccessId = id + "-access",
            Kind = SendKind.Text,
            Name = name,
            Text = text,
            KeyMaterial = new byte[16],
            DeletionDate = FixedTimeProvider.Today.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).AddDays(7),
        };
        SendList.Add(send);
        return send;
    }

    public IReadOnlyList<Grouping> TransferOrganizations { get; set; } = [];

    /// <summary>The exports asked for.</summary>
    public List<(ExportFormat Format, string? FilePassword, string? Organization)> Exports { get; } = [];

    public ExportFile ExportResult { get; set; } = new("made-up export"u8.ToArray(), 2, 0, 0);

    public Exception? ExportFailure { get; set; }

    public Task<ExportFile> ExportAsync(ExportFormat format, string? filePassword = null, string? organizationId = null)
    {
        if (ExportFailure is { } failure) return Task.FromException<ExportFile>(failure);
        Exports.Add((format, filePassword, organizationId));
        return Task.FromResult(ExportResult with { Data = [.. ExportResult.Data] });
    }

    public byte[]? PreviewBuffer { get; private set; }

    public Task<ImportPreview> PreviewImportAsync(byte[] data, string? password = null)
    {
        PreviewBuffer = data;
        try
        {
            return Task.FromResult(VaultImport.Preview(data, password));
        }
        catch (ImportException error)
        {
            return Task.FromException<ImportPreview>(error);
        }
    }

    /// <summary>The imports sent: how many items, the folders of the file and the organization.</summary>
    public List<(IReadOnlyList<ImportedItem> Items, IReadOnlyList<string> Folders, string? Organization)> Imports { get; } = [];

    /// <summary>What an import fails with, or null when it works.</summary>
    public Exception? ImportFailure { get; set; }

    /// <summary>False makes the sync after an import fail.</summary>
    public bool ImportSyncs { get; set; } = true;

    /// <summary>Holds an import until it is completed.</summary>
    public TaskCompletionSource? ImportHold { get; set; }

    public async Task<bool> ImportAsync(
        IReadOnlyList<ImportedItem> items, IReadOnlyList<string> folders, string? organizationId = null)
    {
        Imports.Add((items, folders, organizationId));
        if (ImportHold is { } hold) await hold.Task;
        return ImportFailure is { } failure ? throw failure : ImportSyncs;
    }

    public DateTimeOffset? LastSynced => null;

    public bool IsSyncing => false;

    public SyncProblem Problem { get; set; }

    public int Refreshes { get; private set; }

    /// <summary>What a refresh fails with, or null when it works.</summary>
    public Exception? Failure { get; init; }

    public event Action? Changed;

    public bool CanWrite { get; set; } = true;

    /// <summary>What every change fails with, or null when changes work.</summary>
    public Exception? WriteFailure { get; set; }

    /// <summary>Holds a new item, or the change of one, until it is completed.</summary>
    public TaskCompletionSource? WriteHold { get; set; }

    /// <summary>Items whose change fails, for the requests made one item at a time.</summary>
    public HashSet<string> FailingIds { get; } = [];

    /// <summary>The changes asked for, in order, such as "trash a,b".</summary>
    public List<string> Calls { get; } = [];

    public List<(CipherKind Kind, CipherEdit Edit, string? Organization, IReadOnlyList<string>? Collections)> Created { get; } = [];

    public List<(string Id, CipherEdit Edit)> Updated { get; } = [];

    public Dictionary<string, byte[]> Files { get; } = [];

    public VaultItem Add(string name, string id, string? password = null) =>
        Add(new VaultItem
        {
            Id = id,
            AccountId = Account.Id,
            Name = name,
            Username = name.ToLowerInvariant() + "@example.com",
            Fields = password is null
                ? []
                : [ItemField.Of(FieldLabel.Password, password, secret: true, monospaced: true)],
        });

    public VaultItem Add(VaultItem item)
    {
        Entries.Add(item);
        return item;
    }

    public void Change() => Changed?.Invoke();

    public Task RefreshAsync()
    {
        Refreshes++;
        Change();
        return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
    }

    public async Task<string> CreateAsync(
        CipherKind kind, CipherEdit edit, string? organizationId = null, IReadOnlyList<string>? collectionIds = null)
    {
        if (WriteHold is { } hold) await hold.Task;
        if (WriteFailure is { } failure) throw failure;
        Created.Add((kind, edit, organizationId, collectionIds));
        var id = "created-" + Created.Count;
        Entries.Add(new VaultItem
        {
            Id = id,
            AccountId = Account.Id,
            Kind = (ItemKind)kind,
            Name = edit.Name ?? "",
            FolderId = edit.Folder?.Id,
            OrganizationId = organizationId,
            CollectionIds = collectionIds ?? [],
        });
        Change();
        return id;
    }

    public async Task UpdateAsync(string id, CipherEdit edit)
    {
        if (WriteHold is { } hold) await hold.Task;
        if (Refused(id) is { } refused) await refused;
        Updated.Add((id, edit));
        await Edit([id], item => item with
        {
            Name = edit.Name ?? item.Name,
            Favorite = edit.Favorite ?? item.Favorite,
            Password = edit.Password ?? item.Password,
            Totp = edit.Totp is null ? item.Totp : Veylo.Crypto.Totp.Parse(edit.Totp),
            TotpSecret = edit.Totp ?? item.TotpSecret,
        });
    }

    public Task<string> CreateFolderAsync(string name)
    {
        Calls.Add("create-folder " + name);
        var id = "folder-" + Calls.Count;
        Folders = [.. Folders, new Grouping(id, name) { AccountId = Account.Id, CanWrite = true }];
        Change();
        return Task.FromResult(id);
    }

    public Task RenameFoldersAsync(IReadOnlyDictionary<string, string> names)
    {
        if (WriteFailure is { } failure) return Task.FromException(failure);
        Calls.Add("rename-folders " + string.Join(",", names.OrderBy(n => n.Key).Select(n => n.Key + "=" + n.Value)));
        Folders = [.. Folders.Select(f => names.TryGetValue(f.Id, out var name) ? f with { Name = name } : f)];
        Change();
        return Task.CompletedTask;
    }

    public Task DeleteFolderAsync(string id)
    {
        if (WriteFailure is { } failure) return Task.FromException(failure);
        Calls.Add("delete-folder " + id);
        Folders = [.. Folders.Where(f => f.Id != id)];
        Change();
        return Task.CompletedTask;
    }

    public Task TrashAsync(string id) => TrashAsync([id]);

    public Task RestoreAsync(string id) => RestoreAsync([id]);

    public Task ArchiveAsync(string id) => ArchiveAsync([id]);

    public Task UnarchiveAsync(string id)
    {
        if (Refused(id) is { } refused) return refused;
        Calls.Add("unarchive " + id);
        return Edit([id], item => item with { Archived = null });
    }

    public Task DeleteForeverAsync(string id) => DeleteForeverAsync([id]);

    public Task MoveAsync(IReadOnlyList<string> ids, string? folderId) => Bulk(
        "move " + (folderId ?? "none"), ids,
        item => item with { FolderId = folderId, FolderName = Folders.FirstOrDefault(f => f.Id == folderId)?.Name });

    public Task TrashAsync(IReadOnlyList<string> ids) =>
        Bulk("trash", ids, item => item with { IsDeleted = true });

    public Task RestoreAsync(IReadOnlyList<string> ids) =>
        Bulk("restore", ids, item => item with { IsDeleted = false });

    public Task ArchiveAsync(IReadOnlyList<string> ids) =>
        Bulk("archive", ids, item => item with { Archived = DateTimeOffset.UnixEpoch });

    public Task DeleteForeverAsync(IReadOnlyList<string> ids)
    {
        if (WriteFailure is { } failure) return Task.FromException(failure);
        Calls.Add("delete " + string.Join(",", ids));
        Entries.RemoveAll(item => ids.Contains(item.Id));
        Change();
        return Task.CompletedTask;
    }

    public Task ShareAsync(string id, string organizationId, IReadOnlyList<string> collectionIds)
    {
        if (Refused(id) is { } refused) return refused;
        Calls.Add($"share {id} {organizationId} {string.Join(",", collectionIds)}");
        return Edit([id], item => item with { OrganizationId = organizationId, CollectionIds = collectionIds });
    }

    public Task SetCollectionsAsync(string id, IReadOnlyList<string> collectionIds)
    {
        if (Refused(id) is { } refused) return refused;
        Calls.Add($"collections {id} {string.Join(",", collectionIds)}");
        return Edit([id], item => item with { CollectionIds = collectionIds });
    }

    public Task LeaveOrganizationAsync(string id)
    {
        if (WriteFailure is { } failure) return Task.FromException(failure);
        Calls.Add("leave " + id);
        Organizations = [.. Organizations.Where(o => o.Id != id)];
        Change();
        return Task.CompletedTask;
    }

    public Task<Stream> OpenAttachmentAsync(string itemId, VaultAttachment attachment) =>
        Task.FromResult<Stream>(new MemoryStream(Files[attachment.Id], writable: false));

    public async Task AddStagedAttachmentAsync(string itemId, string name, StagedFile file)
    {
        await using var input = await file.OpenAsync();
        using var bytes = new MemoryStream();
        await input.CopyToAsync(bytes);
        await AddAttachmentAsync(itemId, name, bytes.ToArray());
    }

    public Task AddAttachmentAsync(string itemId, string name, byte[] contents)
    {
        if (Refused(itemId) is { } refused) return refused;
        Calls.Add($"add-file {itemId} {name}");
        var id = "file-" + Calls.Count;
        Files[id] = contents;
        return Edit([itemId], item => item with
        {
            Attachments = [.. item.Attachments, new VaultAttachment(id, name, contents.Length, null, null, null)],
        });
    }

    public Task DeleteAttachmentAsync(string itemId, string attachmentId)
    {
        if (Refused(itemId) is { } refused) return refused;
        Calls.Add($"delete-file {itemId} {attachmentId}");
        return Edit([itemId], item => item with
        {
            Attachments = [.. item.Attachments.Where(a => a.Id != attachmentId)],
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    Task? Refused(string id) =>
        WriteFailure is { } failure ? Task.FromException(failure)
        : FailingIds.Contains(id) ? Task.FromException(new SessionException(SessionError.NotAllowed))
        : null;

    Task Bulk(string name, IReadOnlyList<string> ids, Func<VaultItem, VaultItem> change)
    {
        if (WriteFailure is { } failure) return Task.FromException(failure);
        Calls.Add(name + " " + string.Join(",", ids));
        return Edit(ids, change);
    }

    Task Edit(IReadOnlyList<string> ids, Func<VaultItem, VaultItem> change)
    {
        for (var i = 0; i < Entries.Count; i++)
        {
            if (ids.Contains(Entries[i].Id)) Entries[i] = change(Entries[i]);
        }

        Change();
        return Task.CompletedTask;
    }
}

/// <summary>A clipboard in memory that says whether what it holds was kept out of clipboard history.</summary>
sealed class FakeClipboard : IClipboardAccess
{
    public string? Text { get; set; }

    public bool Concealed { get; private set; }

    /// <summary>True while another program holds the clipboard: it can be neither read nor cleared.</summary>
    public bool Busy { get; set; }

    public Task<bool> WriteSecretAsync(string text)
    {
        Text = text;
        Concealed = true;
        return Task.FromResult(true);
    }

    public Task<string?> ReadTextAsync() => Task.FromResult(Busy ? null : Text);

    public Task<bool> ClearAsync()
    {
        if (Busy) return Task.FromResult(false);
        Text = null;
        return Task.FromResult(true);
    }

    /// <summary>Another program puts its own text there.</summary>
    public void CopyElsewhere(string text)
    {
        Text = text;
        Concealed = false;
    }
}

using AwAUI.Mvvm;
using Veylo.Services;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>A question or a small form over the vault.</summary>
public closed record VaultDialog
{
    private VaultDialog()
    {
    }

    public sealed record Confirm(string Title, string Message, string Button, Func<Task> Action) : VaultDialog
    {
        /// <summary>Whether agreeing takes something away: the button for it is red.</summary>
        public bool Deletes { get; init; }
    }

    /// <summary>The master password, asked for again before <see cref="Then"/>.</summary>
    public sealed record Reprompt(VaultItem Item, Action Then) : VaultDialog;

    /// <summary>With a parent, the new folder goes into that one; else into the one the list shows.</summary>
    public sealed record NewFolder(string? Parent = null) : VaultDialog;

    public sealed record RenameFolder(string Path) : VaultDialog;

    /// <summary>Items of one account on their way into an organization.</summary>
    public sealed record Share(IReadOnlyList<VaultItem> Items) : VaultDialog;

    public sealed record Collections(VaultItem Item) : VaultDialog;

    /// <summary>A secret, large enough to read across the room or type by hand.</summary>
    public sealed record LargeType(string Value) : VaultDialog
    {
        protected override bool PrintMembers(System.Text.StringBuilder builder) => false;
    }

    /// <summary>The link of a new Send, and its passphrase, which can be shown only now.</summary>
    public sealed record SendCreated(Uri? Link, string? Passphrase) : VaultDialog
    {
        protected override bool PrintMembers(System.Text.StringBuilder builder) => false;
    }

    /// <summary>What a Send's file download needs first: its password, or a word on the views it counts.</summary>
    public sealed record SendDownload(SendItem Send) : VaultDialog;
}

/// <summary>A short word on what just happened, with a way back when there is one.</summary>
public sealed record Toast(string Message, bool CanUndo);

/// <summary>
/// Everything that changes the vault from the list and the detail pane: items, folders, organizations and
/// attachments, with their questions, the one level of undo and the editor.
/// </summary>
public sealed class VaultActions : ObservableObject, IDisposable
{
    static readonly TimeSpan ToastTime = TimeSpan.FromSeconds(2.2);
    static readonly TimeSpan UndoToastTime = TimeSpan.FromSeconds(5);

    readonly AppModel _app;
    readonly VaultViewModel _vault;
    readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    HashSet<string> _accounts;
    readonly HashSet<string> _downloading = [with(comparer: StringComparer.Ordinal)];
    Func<Task>? _undo;
    ITimer? _toastTimer;

    public VaultActions(AppModel app, VaultViewModel vault)
    {
        _app = app;
        _vault = vault;
        _accounts = OpenAccounts();
        app.SourcesChanged += OnSourcesChanged;
        app.ClipboardChanged += Touch;
    }

    public int Revision { get; private set; }

    public EditorViewModel? Editor { get; private set; }

    /// <summary>The form of a new or changed Send, or null.</summary>
    public SendEditorViewModel? Composer { get; private set; }

    public ImportViewModel? Importer { get; private set; }

    /// <summary>The import of a Google Authenticator export, while its dialog is open.</summary>
    public CodeImportViewModel? CodeImporter { get; private set; }

    public ExportViewModel? Exporter { get; private set; }

    public VaultDialog? Dialog { get; private set; }

    public Toast? Toast { get; private set; }

    /// <summary>What was just copied, by the key given with it, while the message about it stands.</summary>
    public string? JustCopied { get; private set; }

    public string? Error { get; private set; }

    /// <summary>True when the error is that something changed elsewhere, which a sync brings in.</summary>
    public bool CanReload { get; private set; }

    public bool Busy { get; private set; }

    public bool CanUndo => _undo is not null;

    AppText Text => _app.Text;

    IVaultSource? Source(string accountId) => _app.Sources.FirstOrDefault(source => source.Account.Id == accountId);

    /// <summary>Why these items cannot be changed now, or null when they can.</summary>
    public string? Blocked(IEnumerable<VaultItem> items) =>
        items.Select(item => Source(item.AccountId)).Any(source => source is not { CanWrite: true })
            ? Text.ChangesNeedConnection
            : null;

    /// <summary>Why nothing can be changed now, or null when at least one account can be.</summary>
    public string? Blocked() => _app.Sources.Any(source => source.CanWrite) ? null : Text.ChangesNeedConnection;

    // The editor

    public void OpenEditor(EditorMode mode, string? folderPath = null)
    {
        // A copy or an edit of an item that asks for the master password shows its secrets.
        var shown = mode switch
        {
            EditorMode.Edit edit => edit.Item,
            EditorMode.Copy copy => copy.Item,
            EditorMode.Create => null,
        };
        if (shown is null) ShowEditor(mode, folderPath);
        else Guard(shown, () => ShowEditor(mode, folderPath));
    }

    /// <summary>
    /// A new password for one of the logins that share one: the editor opens with the generator showing, and the
    /// login then waits on the Watchtower page until its site has the password too.
    /// </summary>
    public void ChangeReused(VaultItem item) => Guard(item, () =>
    {
        ShowEditor(new EditorMode.Edit(item), null, generating: true);
        _app.AddReuseFollowUp(item);
    });

    void ShowEditor(EditorMode mode, string? folderPath, bool generating = false)
    {
        ReleaseEditor();
        var accountId = _vault.AccountId;
        Editor = new EditorViewModel(_app, mode, accountId, folderPath) { StartsGenerating = generating };
        Editor.PropertyChanged += OnEditorChanged;
        ClearError();
        Touch();
    }

    /// <summary>Closes the editor, asking first when that would lose what was typed.</summary>
    public void CancelEditor()
    {
        if (Editor is not { } editor) return;
        if (!editor.IsDirty)
        {
            CloseEditor();
            return;
        }

        Ask(new VaultDialog.Confirm(Text.DiscardTitle, Text.DiscardMessage, Text.DiscardChanges, () =>
        {
            CloseEditor();
            return Task.CompletedTask;
        }));
    }

    public async Task SaveEditorAsync()
    {
        if (Editor is not { } editor) return;
        var created = editor.Original is null;
        if (!await editor.SaveAsync() || Editor != editor)
        {
            Touch();
            return;
        }

        var (account, id) = (editor.AccountId, editor.SavedId);
        CloseEditor();
        if (_vault.Find(account!, id!) is { } saved) _vault.Selected = saved;
        if (editor.AttachmentProblem is { } problem) Fail(problem);
        Say(created ? Text.ItemCreated : Text.ItemSaved);
    }

    /// <summary>Closes the editor and syncs, after a save that found the item changed elsewhere.</summary>
    public async Task ReloadEditorAsync()
    {
        if (Editor is not { Source: { } source }) return;
        CloseEditor();
        await TryAsync(source.RefreshAsync);
    }

    void CloseEditor()
    {
        ReleaseEditor();
        Touch();
    }

    void ReleaseEditor()
    {
        if (Editor is not { } editor) return;
        editor.PropertyChanged -= OnEditorChanged;
        foreach (var row in editor.Attachments) row.Staged?.Dispose();
        Editor = null;
    }

    // Dialogs

    public void Ask(VaultDialog dialog)
    {
        Dialog = dialog;
        Touch();
    }

    public void CloseDialog()
    {
        Dialog = null;
        Touch();
    }

    // Secrets

    /// <summary>Does it now, or after the master password when the item asks for that.</summary>
    public void Guard(VaultItem item, Action action)
    {
        if (_app.NeedsConfirmation(item)) Ask(new VaultDialog.Reprompt(item, action));
        else action();
    }

    /// <returns>False when the password is wrong.</returns>
    public async Task<bool> ConfirmRepromptAsync(string password)
    {
        if (Dialog is not VaultDialog.Reprompt reprompt) return true;
        if (!await _app.ConfirmAsync(reprompt.Item, password)) return false;

        // A lock or a cancel meanwhile drops the question, and with it the action.
        if (Dialog != reprompt) return true;
        CloseDialog();
        reprompt.Then();
        return true;
    }

    /// <returns>False when the clipboard did not take it.</returns>
    public async Task<bool> CopyAsync(string value, string name, string? key = null)
    {
        if (!await _app.CopyAsync(value))
        {
            Fail(Text.CouldNotCopy);
            return false;
        }

        Say(_app.ClipboardSeconds > 0 ? Text.CopiedClears(name, _app.ClipboardSeconds) : Text.Copied(name), copied: key);
        return true;
    }

    public async Task ClearClipboardAsync()
    {
        await _app.ClearClipboardAsync();
        // Another program holds the clipboard: it is tried again, and the button stays until then.
        if (!_app.HasPendingClear) Say(Text.ClipboardCleared);
    }

    /// <summary>Closes the question, then does what it asked about.</summary>
    public async Task ConfirmAsync()
    {
        if (Dialog is not VaultDialog.Confirm confirm) return;
        CloseDialog();
        await confirm.Action();
    }

    // Items

    public async Task ToggleFavoriteAsync(VaultItem item)
    {
        if (Source(item.AccountId) is not { } source) return;
        var favorite = !item.Favorite;
        if (await TryAsync(() => source.UpdateAsync(item.Id, new CipherEdit { Favorite = favorite })))
        {
            Say(favorite ? Text.AddedToFavorites : Text.RemovedFromFavorites);
        }
    }

    public void AskTrash(IReadOnlyList<VaultItem> items) =>
        Ask(new VaultDialog.Confirm(
            Text.TrashTitle(items.Count), Text.TrashMessage, Text.MoveToTrash, () => TrashAsync(items)) { Deletes = true });

    public async Task TrashAsync(IReadOnlyList<VaultItem> items)
    {
        var done = await PerAccountAsync(items, (source, ids) => source.TrashAsync(ids));
        if (done.Count > 0)
        {
            Say(Text.MovedToTrash(done.Count), () => PerAccountAsync(done, (source, ids) => source.RestoreAsync(ids)));
        }
    }

    public async Task RestoreAsync(IReadOnlyList<VaultItem> items)
    {
        var done = await PerAccountAsync(items, (source, ids) => source.RestoreAsync(ids));
        if (done.Count > 0) Say(Text.RestoredItems(done.Count));
    }

    public void AskDeleteForever(IReadOnlyList<VaultItem> items) =>
        Ask(new VaultDialog.Confirm(
            Text.DeleteTitle(items.Count), Text.CantUndo, Text.DeleteForever, () => DeleteForeverAsync(items)) { Deletes = true });

    public async Task DeleteForeverAsync(IReadOnlyList<VaultItem> items)
    {
        var done = await PerAccountAsync(items, (source, ids) => source.DeleteForeverAsync(ids));
        if (done.Count > 0) Say(Text.DeletedItems(done.Count));
    }

    public async Task ArchiveAsync(IReadOnlyList<VaultItem> items)
    {
        var done = await PerAccountAsync(items, (source, ids) => source.ArchiveAsync(ids), archiving: true);
        if (done.Count > 0)
        {
            Say(Text.ArchivedItems(done.Count), () => UnarchiveQuietlyAsync(done));
        }
    }

    public async Task UnarchiveAsync(IReadOnlyList<VaultItem> items)
    {
        var done = await UnarchiveQuietlyAsync(items);
        if (done.Count > 0) Say(Text.UnarchivedItems(done.Count));
    }

    /// <summary>
    /// Moves the items into the folder of that path, or out of any folder. A folder belongs to one account: items of an
    /// account without it stay, and so do items of an organization, as upstream does.
    /// </summary>
    public async Task MoveAsync(IReadOnlyList<VaultItem> items, string? path)
    {
        var moving = items
            .Where(item => item.OrganizationId is null && !item.IsDeleted)
            .Where(item => path is null ? item.FolderId is not null : item.FolderName != path)
            .ToList();
        var without = moving.Where(item => path is not null && FolderId(item.AccountId, path) is null).ToList();
        moving = [.. moving.Except(without)];

        var done = await PerAccountAsync(
            moving, (source, ids) => source.MoveAsync(ids, path is null ? null : FolderId(source.Account.Id, path)));
        if (without.Count > 0) Fail(Text.SomeNotChanged(without.Count, Text.FolderNotInAccount));
        if (done.Count > 0) Say(Text.MovedItems(done.Count), () => MoveBackAsync(done));
    }

    public async Task ShareAsync(IReadOnlyList<VaultItem> items, string organizationId, IReadOnlyList<string> collections)
    {
        if (Dialog is VaultDialog.Share) CloseDialog();
        var name = items.Count > 0
            ? Source(items[0].AccountId)?.Organizations.FirstOrDefault(o => o.Id == organizationId)?.Name ?? ""
            : "";
        var done = await OneByOneAsync(items, (source, item) => source.ShareAsync(item.Id, organizationId, collections));
        if (done.Count > 0) Say(Text.SharedItems(done.Count, name));
    }

    public async Task SetCollectionsAsync(VaultItem item, IReadOnlyList<string> collections)
    {
        CloseDialog();
        if (Source(item.AccountId) is not { } source) return;
        if (await TryAsync(() => source.SetCollectionsAsync(item.Id, collections))) Say(Text.CollectionsUpdated);
    }

    public async Task UndoAsync()
    {
        if (_undo is not { } undo) return;
        _undo = null;
        Dismiss();
        await undo();
    }

    // Folders and organizations

    public async Task CreateFolderAsync(string accountId, string name)
    {
        name = name.Trim().Trim('/');
        if (name.Length == 0 || Source(accountId) is not { } source) return;
        CloseDialog();
        if (await TryAsync(() => source.CreateFolderAsync(name)))
        {
            _vault.Unfold(name);
            Say(Text.FolderCreated);
        }
    }

    /// <summary>Renames a folder and every folder below it, in each account that has them.</summary>
    public async Task RenameFolderAsync(string path, string newName)
    {
        newName = newName.Trim();
        if (newName.Length == 0) return;
        if (newName.Contains('/'))
        {
            Fail(Text.FolderNameWithoutSlash);
            return;
        }

        CloseDialog();
        var parent = path.LastIndexOf('/');
        var renamed = parent < 0 ? newName : path[..(parent + 1)] + newName;
        if (renamed == path) return;

        var all = true;
        foreach (var source in _app.Sources.ToList())
        {
            var names = source.Folders
                .Where(folder => folder.Name == path || folder.Name.StartsWith(path + "/", StringComparison.Ordinal))
                .ToDictionary(folder => folder.Id, folder => renamed + folder.Name[path.Length..], StringComparer.Ordinal);
            if (names.Count > 0) all &= await TryAsync(() => source.RenameFoldersAsync(names), keepError: !all);
        }

        if (all) _vault.FolderMoved(path, renamed);
        if (_vault.Filter is VaultFilter.InFolder folder && folder.Path == path) _vault.Filter = new VaultFilter.InFolder(renamed);
        if (all) Say(Text.FolderRenamed);
    }

    /// <summary>
    /// Asks about one level of the folders. The folders below it stay and move up into its place: with their old names
    /// they would keep the deleted one in the sidebar.
    /// </summary>
    public void AskDeleteFolder(string path) =>
        Ask(new VaultDialog.Confirm(
            Text.DeleteFolderTitle(path),
            _app.Sources.SelectMany(source => source.Folders).Any(folder => IsBelow(path, folder.Name))
                ? Text.DeleteFolderLevelMessage
                : Text.DeleteFolderMessage,
            Text.DeleteFolder,
            () => DeleteFolderAsync(path)) { Deletes = true });

    async Task DeleteFolderAsync(string path)
    {
        var all = true;
        var any = false;
        foreach (var source in _app.Sources.ToList())
        {
            var moved = source.Folders.Where(folder => IsBelow(path, folder.Name))
                .ToDictionary(folder => folder.Id, folder => MovedUp(path, folder.Name), StringComparer.Ordinal);
            if (moved.Count > 0)
            {
                any = true;
                // The level stays where the folders below it could not be moved out of it.
                if (!await TryAsync(() => source.RenameFoldersAsync(moved), keepError: !all))
                {
                    all = false;
                    continue;
                }
            }

            foreach (var folder in source.Folders.Where(folder => folder.Name == path).ToList())
            {
                any = true;
                all &= await TryAsync(() => source.DeleteFolderAsync(folder.Id), keepError: !all);
            }
        }

        if (any && all) Say(Text.FolderDeleted);
        if (!all || _vault.Filter is not VaultFilter.InFolder shown) return;
        if (shown.Path == path) _vault.Filter = new VaultFilter.AllItems();
        else if (IsBelow(path, shown.Path)) _vault.Filter = new VaultFilter.InFolder(MovedUp(path, shown.Path));
    }

    static bool IsBelow(string path, string name) => name.StartsWith(path + "/", StringComparison.Ordinal);

    /// <summary>The name of a folder below the path once that level is gone: "A/B/C" without "A/B" is "A/C".</summary>
    static string MovedUp(string path, string name) => path[..(path.LastIndexOf('/') + 1)] + name[(path.Length + 1)..];

    public void AskLeave(Grouping organization) =>
        Ask(new VaultDialog.Confirm(
            Text.LeaveTitle(organization.Name), Text.LeaveMessage, Text.LeaveOrganization, async () =>
            {
                if (Source(organization.AccountId ?? "") is not { } source) return;
                if (await TryAsync(() => source.LeaveOrganizationAsync(organization.Id)))
                {
                    _vault.Filter = new VaultFilter.AllItems();
                    Say(Text.LeftOrganization(organization.Name));
                }
            }) { Deletes = true });

    // Attachments and SSH

    /// <summary>A decrypted copy to open, or null. Only documents and pictures are opened.</summary>
    public async Task<string?> OpenableCopyAsync(VaultItem item, VaultAttachment attachment)
    {
        if (_app.Services.Attachments is not { } copies || Source(item.AccountId) is not { } source) return null;
        if (!TempAttachments.CanOpen(attachment.FileName))
        {
            Fail(Text.CanOnlyBeSaved);
            return null;
        }

        string? path = null;
        await TryAsync(async () =>
        {
            await using var input = await source.OpenAttachmentAsync(item.Id, attachment);
            path = await copies.WriteAsync(attachment.FileName, input);
        });
        return path;
    }

    /// <summary>Writes the attachment to the file the user chose.</summary>
    public async Task SaveAttachmentAsync(VaultItem item, VaultAttachment attachment, Func<Stream, Task> write)
    {
        if (Source(item.AccountId) is not { } source) return;
        if (await TryAsync(async () =>
        {
            await using var input = await source.OpenAttachmentAsync(item.Id, attachment);
            await write(input);
        }))
        {
            Say(Text.SavedFile(attachment.FileName));
        }
    }

    public void ConnectSsh(string address)
    {
        if (SshCommand.Arguments(address) is not { } arguments) return;
        if (_app.Services.Ssh?.Start(arguments) != true) Fail(Text.NoSshClient);
    }

    // Import and export

    public void OpenImport()
    {
        if (Blocked() is { } reason)
        {
            Fail(reason);
            return;
        }

        CloseTransfer();
        Importer = new ImportViewModel(_app, _vault.AccountId);
        Importer.PropertyChanged += OnEditorChanged;
        ClearError();
    }

    public void OpenCodeImport()
    {
        if (Blocked() is { } reason)
        {
            Fail(reason);
            return;
        }

        CloseTransfer();
        CodeImporter = new CodeImportViewModel(_app, _vault.AccountId);
        CodeImporter.PropertyChanged += OnEditorChanged;
        ClearError();
    }

    public void OpenExport()
    {
        CloseTransfer();
        Exporter = new ExportViewModel(_app, _vault.AccountId);
        Exporter.PropertyChanged += OnEditorChanged;
        ClearError();
    }

    /// <summary>Closes the import or export dialog. An import that is under way cannot be closed.</summary>
    public void CancelTransfer()
    {
        if (Importer is { Stage: ImportStage.Importing } || CodeImporter is { Stage: CodeImportStage.Importing }) return;
        CloseTransfer();
        Touch();
    }

    /// <param name="pick">Asks where to save a file of this name and extension; null when the user gave up.</param>
    public async Task ExportAsync(Func<string, string, Task<Func<byte[], Task>?>> pick)
    {
        if (Exporter is not { } exporter || await exporter.ExportAsync(pick) is not { } file) return;
        if (Exporter == exporter) CloseTransfer();
        Say(Text.Exported(file.Count, file.Skipped, file.Unreadable));
    }

    void CloseTransfer()
    {
        if (Importer is { } importer)
        {
            importer.PropertyChanged -= OnEditorChanged;
            importer.Close();
        }

        if (CodeImporter is { } codes)
        {
            codes.PropertyChanged -= OnEditorChanged;
            codes.Close();
        }

        if (Exporter is { } exporter)
        {
            exporter.PropertyChanged -= OnEditorChanged;
            exporter.Close();
        }

        Importer = null;
        CodeImporter = null;
        Exporter = null;
    }

    // Sends

    public void NewSend(SendPrefill? prefill = null)
    {
        var writable = prefill is null
            ? Blocked() is null
            : Source(prefill.AccountId) is { CanWrite: true };
        if (!writable)
        {
            Fail(Text.ChangesNeedConnection);
            return;
        }

        ShowComposer(new SendEditorViewModel(_app, null, prefill, _vault.AccountId));
    }

    public void EditSend(SendItem send)
    {
        if (Source(send.AccountId) is not { CanWrite: true })
        {
            Fail(Text.ChangesNeedConnection);
            return;
        }

        ShowComposer(new SendEditorViewModel(_app, send));
    }

    /// <summary>A Send with an item's fields. It shows the item's secrets, so a protected item asks first.</summary>
    public void ShareByLink(VaultItem item) => Guard(item, () =>
    {
        var text = ShareText.Of(item, Text);
        if (text.Length == 0) Say(Text.NothingToShare);
        else NewSend(new SendPrefill(item.AccountId, item.Name, text));
    });

    public void CloseComposer()
    {
        ReleaseComposer();
        Touch();
    }

    void ReleaseComposer()
    {
        if (Composer is not { } composer) return;
        composer.PropertyChanged -= OnEditorChanged;
        composer.Staged?.Dispose();
        Composer = null;
    }

    public async Task SaveSendAsync()
    {
        if (Composer is not { CanSave: true } composer) return;
        var request = composer.Request();
        if (Source(request.AccountId) is not { } source) return;
        composer.SetSaving(true);
        Uri? link = null;
        try
        {
            if (request.Original is { } original) await source.UpdateSendAsync(original, request.Draft, request.RemovePassword);
            else link = await source.CreateSendAsync(request.Draft);
        }
        catch (Exception error)
        {
            composer.SetSaving(false);
            composer.Fail(Text.Failure(error));
            return;
        }

        // Locked or cancelled while it was being saved: nothing of it is shown.
        if (Composer != composer) return;
        CloseComposer();
        if (request.Original is not null)
        {
            Say(Text.SendUpdated);
            return;
        }

        // Uri equality ignores the fragment, which distinguishes Sends on the same server.
        var created = link is null ? null : source.Sends.FirstOrDefault(send =>
            source.SendLink(send)?.AbsoluteUri == link.AbsoluteUri);
        _vault.SelectedSend = created is null ? null : (created.AccountId, created.Id);

        Ask(new VaultDialog.SendCreated(link, request.Draft.Password));
    }

    public void AskDeleteSend(SendItem send) =>
        Ask(new VaultDialog.Confirm(
            Text.DeleteSendTitle(send.Name), Text.DeleteSendMessage, Text.DeleteSend, async () =>
            {
                if (Source(send.AccountId) is not { } source) return;
                if (await TryAsync(() => source.DeleteSendAsync(send.Id))) Say(Text.SendDeleted(send.Name));
            }) { Deletes = true });

    public bool IsDownloading(string sendId) => _downloading.Contains(sendId);

    /// <summary>Writes a file Send's contents to the file the user chose. The server counts it as a view.</summary>
    public async Task SaveSendFileAsync(SendItem send, string? password, Func<Stream, Task> write)
    {
        if (Source(send.AccountId) is not { } source) return;
        // A sync may have changed the restrictions while the confirmation or file picker was open.
        var current = source.Sends.FirstOrDefault(item => item.Id == send.Id);
        if (current is null || !current.CanDownloadFile(_app.Services.Time.GetUtcNow())
            || current.FileId != send.FileId || current.HasPassword != send.HasPassword
            || current.MaxAccessCount != send.MaxAccessCount)
        {
            Fail(Text.SendDownloadUnavailable);
            return;
        }

        if (!_downloading.Add(send.Id)) return;
        Touch();
        try
        {
            if (await TryAsync(async () =>
            {
                await using var input = await source.OpenSendFileAsync(current, password);
                await write(input);
            }))
            {
                Say(Text.SavedFile(send.FileName ?? send.Name));
            }
        }
        finally
        {
            _downloading.Remove(send.Id);
            Touch();
        }
    }

    void ShowComposer(SendEditorViewModel composer)
    {
        CloseComposer();
        Composer = composer;
        composer.PropertyChanged += OnEditorChanged;
        ClearError();
    }

    // Messages

    public void Fail(string message)
    {
        Error = message;
        CanReload = false;
        Touch();
    }

    public void ClearError()
    {
        Error = null;
        CanReload = false;
        Touch();
    }

    public async Task ReloadAsync()
    {
        ClearError();
        await TryAsync(() => SyncBatch.RunAsync(_app.Sources.ToList(), source => source.RefreshAsync()));
    }

    /// <summary>Drops everything that holds vault contents, as a lock requires.</summary>
    public void Clear()
    {
        ReleaseEditor();
        ReleaseComposer();
        CloseTransfer();
        Dialog = null;
        _undo = null;
        Error = null;
        CanReload = false;
        Dismiss();
    }

    public void Dispose()
    {
        ReleaseEditor();
        ReleaseComposer();
        _app.SourcesChanged -= OnSourcesChanged;
        _app.ClipboardChanged -= Touch;
        _toastTimer?.Dispose();
    }

    void Say(string message, Func<Task>? undo = null, string? copied = null)
    {
        _undo = undo;
        JustCopied = copied;
        Toast = new Toast(message, undo is not null);
        _toastTimer?.Dispose();
        var shown = Toast;
        _toastTimer = _app.Services.Time.CreateTimer(
            _ => Post(() =>
            {
                if (ReferenceEquals(Toast, shown)) Dismiss();
            }),
            null, undo is null ? ToastTime : UndoToastTime, Timeout.InfiniteTimeSpan);
        Touch();
    }

    void Dismiss()
    {
        Toast = null;
        JustCopied = null;
        _toastTimer?.Dispose();
        _toastTimer = null;
        Touch();
    }

    void Post(Action action)
    {
        if (_ui is null) action();
        else _ui.Post(_ => action(), null);
    }

    string? FolderId(string accountId, string path) =>
        Source(accountId)?.Folders.FirstOrDefault(folder => folder.Name == path)?.Id;

    async Task MoveBackAsync(IReadOnlyList<VaultItem> moved)
    {
        // The items as they were before the move still name their old folders.
        foreach (var folder in moved.GroupBy(item => (item.AccountId, item.FolderId)))
        {
            await PerAccountAsync([.. folder], (source, ids) => source.MoveAsync(ids, folder.Key.FolderId));
        }
    }

    Task<List<VaultItem>> UnarchiveQuietlyAsync(IReadOnlyList<VaultItem> items) =>
        OneByOneAsync(items, (source, item) => source.UnarchiveAsync(item.Id), archiving: true);

    /// <summary>One request per account; an account that fails does not stop the others.</summary>
    /// <returns>The items that were changed.</returns>
    async Task<List<VaultItem>> PerAccountAsync(
        IReadOnlyList<VaultItem> items, Func<IVaultSource, IReadOnlyList<string>, Task> change, bool archiving = false)
    {
        List<VaultItem> done = [];
        var failed = 0;
        Exception? failure = null;
        Start();
        foreach (var account in items.GroupBy(item => item.AccountId).ToList())
        {
            if (Source(account.Key) is not { } source) continue;
            try
            {
                await change(source, [.. account.Select(item => item.Id)]);
                done.AddRange(account);
            }
            catch (Exception error)
            {
                failed += account.Count();
                failure = error;
            }
        }

        Finish(items.Count, failed, failure, archiving);
        return done;
    }

    /// <summary>One request per item, for what the server only does that way.</summary>
    async Task<List<VaultItem>> OneByOneAsync(
        IReadOnlyList<VaultItem> items, Func<IVaultSource, VaultItem, Task> change, bool archiving = false)
    {
        List<VaultItem> done = [];
        var failed = 0;
        Exception? failure = null;
        Start();
        foreach (var item in items)
        {
            if (Source(item.AccountId) is not { } source) continue;
            try
            {
                await change(source, item);
                done.Add(item);
            }
            catch (Exception error)
            {
                failed++;
                failure = error;
            }
        }

        Finish(items.Count, failed, failure, archiving);
        return done;
    }

    async Task<bool> TryAsync(Func<Task> change, bool keepError = false)
    {
        if (!keepError) Start();
        try
        {
            await change();
            return true;
        }
        catch (Exception error)
        {
            Error = Text.Failure(error);
            CanReload = error is ApiException { Error.IsRevisionConflict: true };
            return false;
        }
        finally
        {
            Busy = false;
            Touch();
        }
    }

    void Start()
    {
        Busy = true;
        Error = null;
        CanReload = false;
        Touch();
    }

    void Finish(int asked, int failed, Exception? failure, bool archiving)
    {
        Busy = false;
        if (failure is not null)
        {
            // A server without the archive answers as if there were no such address.
            var reason = archiving && failure is ApiException { Error: ApiError.Http { Status: 404 or 405 } }
                ? Text.ArchiveNotSupported
                : Text.Failure(failure);
            Error = asked == 1 ? reason : Text.SomeNotChanged(failed, reason);
            CanReload = failure is ApiException { Error.IsRevisionConflict: true };
        }

        Touch();
    }

    HashSet<string> OpenAccounts() => [.. _app.Sources.Select(source => source.Account.Id)];

    void OnSourcesChanged()
    {
        var open = OpenAccounts();
        // An account was closed: nothing that came from it stays here.
        if (!_accounts.IsSubsetOf(open)) Clear();
        _accounts = open;
        Touch();
    }

    void OnEditorChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => Touch();

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}

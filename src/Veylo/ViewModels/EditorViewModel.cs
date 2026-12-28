using System.Text;
using AwAUI.Mvvm;
using Veylo.Crypto;
using Veylo.Services;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.ViewModels;

public closed record EditorMode
{
    private EditorMode()
    {
    }

    public sealed record Create(ItemKind Kind) : EditorMode;

    public sealed record Edit(VaultItem Item) : EditorMode;

    /// <summary>A new item filled from another one.</summary>
    public sealed record Copy(VaultItem Item) : EditorMode;
}

public sealed class WebsiteRow
{
    public required int Key { get; init; }

    public string Website { get; set; } = "";

    public UriMatch? Match { get; set; }

    /// <summary>What "Site only" trimmed, so that it can be undone.</summary>
    public string? BeforeTrim { get; set; }
}

public sealed class CustomFieldRow
{
    public required int Key { get; init; }

    public string Name { get; set; } = "";

    public string Value { get; set; } = "";

    public CustomFieldKind Kind { get; set; }
}

public sealed class AttachmentRow
{
    public required int Key { get; init; }

    /// <summary>The attachment as it is on the item, or null for a file that is new.</summary>
    public VaultAttachment? Existing { get; init; }

    public string Name { get; set; } = "";

    /// <summary>A new file, or the replacement of <see cref="Existing"/>.</summary>
    public byte[]? Contents { get; set; }
    public StagedFile? Staged { get; set; }
    public bool HasFile => Contents is not null || Staged is not null;
}

/// <summary>The draft of one item being made or changed. It holds secrets and is dropped when the editor closes.</summary>
public sealed class EditorViewModel : ObservableObject
{
    /// <summary>The largest attachment the server accepts.</summary>
    public const long MaxAttachmentBytes = StagedFile.MaxBytes;

    public const int MaxSshKeyBytes = 1_048_576;

    static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    readonly AppModel _app;
    readonly List<string?> _original;
    int _keys;

    /// <summary>The form opens with the password generator showing.</summary>
    public bool StartsGenerating { get; init; }

    public EditorViewModel(AppModel app, EditorMode mode, string? accountId = null, string? folderPath = null)
    {
        _app = app;
        Mode = mode;
        var item = mode switch
        {
            EditorMode.Create => null,
            EditorMode.Edit edit => edit.Item,
            EditorMode.Copy copy => copy.Item,
        };
        Kind = mode is EditorMode.Create create ? create.Kind : item!.Kind;
        AccountId = item?.AccountId ?? accountId ?? (app.Sources.Count == 1 ? app.Sources[0].Account.Id : null);

        if (item is null)
        {
            if (folderPath is not null) FolderId = Source?.Folders.FirstOrDefault(f => f.Name == folderPath)?.Id;
            if (Kind == ItemKind.Login) Websites.Add(Row(""));
        }
        else
        {
            Load(item);
        }

        _original = Snapshot();
    }

    public int Revision { get; private set; }

    public EditorMode Mode { get; }

    public ItemKind Kind { get; }

    public VaultItem? Original => (Mode as EditorMode.Edit)?.Item;

    public string? AccountId { get; private set; }

    public IVaultSource? Source => _app.Sources.FirstOrDefault(source => source.Account.Id == AccountId);

    public string Name { get; set; } = "";

    public string Notes { get; set; } = "";

    public string Username { get; set; } = "";

    public string Password { get; set; } = "";

    public string Totp { get; set; } = "";

    public string? FolderId { get; set; }

    /// <summary>The name of a folder being made from the editor, or null when none is.</summary>
    public string? NewFolderName { get; set; }

    public bool Favorite { get; set; }

    public bool Reprompt { get; set; }

    public bool ShowSecrets { get; set; }

    public List<WebsiteRow> Websites { get; } = [];

    public Dictionary<string, string> Properties { get; } = [with(comparer: StringComparer.Ordinal)];

    public List<CustomFieldRow> Fields { get; } = [];

    public List<AttachmentRow> Attachments { get; } = [];

    /// <summary>The organization the item goes into; null keeps it in the user's own vault.</summary>
    public string? OrganizationId { get; private set; }

    public HashSet<string> CollectionIds { get; } = [with(comparer: StringComparer.Ordinal)];

    public bool Saving { get; private set; }

    /// <summary>What went wrong in this editor, in the user's language.</summary>
    public string? Problem { get; private set; }

    public bool IsDirty => !Snapshot().SequenceEqual(_original);

    /// <summary>An item that already belongs to an organization stays there.</summary>
    public bool IsShared => Original?.OrganizationId is not null;

    public bool IsMoving => Original is { OrganizationId: null } && OrganizationId is not null;

    public Grouping? Organization => Source?.Organizations.FirstOrDefault(o => o.Id == OrganizationId);

    public IReadOnlyList<Grouping> WritableCollections =>
        Organization is { } organization ? [.. organization.Children.Where(c => c.CanWrite)] : [];

    public bool CanSave =>
        !Saving && Source is { CanWrite: true } && !string.IsNullOrWhiteSpace(Name) && NewFolderName is null
        && Attachments.TrueForAll(a => !string.IsNullOrWhiteSpace(a.Name))
        && (OrganizationId is null || CollectionIds.Count > 0);

    public bool HasInvalidTotp => Totp.Trim().Length > 0 && Veylo.Crypto.Totp.Parse(Totp.Trim()) is null;

    /// <summary>Every change of the draft ends here, to draw it again.</summary>
    public void Changed()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }

    public void ChooseAccount(string? accountId)
    {
        if (AccountId == accountId) return;
        AccountId = accountId;
        FolderId = null;
        NewFolderName = null;
        OrganizationId = null;
        CollectionIds.Clear();
        Changed();
    }

    public void ChooseOrganization(string? organizationId)
    {
        if (OrganizationId == organizationId) return;
        OrganizationId = organizationId;
        CollectionIds.Clear();
        // With one folder to choose from, it is chosen.
        if (WritableCollections.SoleWritableCollection() is { } only) CollectionIds.Add(only);
        Changed();
    }

    public void SetCollection(string id, bool chosen)
    {
        if (chosen ? CollectionIds.Add(id) : CollectionIds.Remove(id)) Changed();
    }

    public async Task CreateFolderAsync()
    {
        var name = NewFolderName?.Trim();
        if (string.IsNullOrEmpty(name) || Source is not { CanWrite: true } source) return;
        try
        {
            FolderId = await source.CreateFolderAsync(name);
            NewFolderName = null;
            Problem = null;
        }
        catch (Exception error)
        {
            Problem = _app.Text.Failure(error);
        }

        Changed();
    }

    public void AddWebsite()
    {
        Websites.Add(Row(""));
        Changed();
    }

    public void RemoveWebsite(WebsiteRow row)
    {
        Websites.Remove(row);
        Changed();
    }

    public void MoveWebsiteUp(WebsiteRow row)
    {
        var index = Websites.IndexOf(row);
        if (index < 1) return;
        (Websites[index - 1], Websites[index]) = (row, Websites[index - 1]);
        Changed();
    }

    public void TrimWebsite(WebsiteRow row)
    {
        if (row.BeforeTrim is { } before)
        {
            row.Website = before;
            row.BeforeTrim = null;
        }
        else if (WebsiteSiteOnly.Trimmed(row.Website) is { } site)
        {
            row.BeforeTrim = row.Website;
            row.Website = site;
        }

        Changed();
    }

    public void SetPassword(string password)
    {
        Password = password;
        Changed();
    }

    /// <summary>Takes a scanned link, and the name and user name too while they are still empty.</summary>
    public void UseScanned(string link)
    {
        var (issuer, account) = QrScanner.Details(link);
        Totp = link;
        if (string.IsNullOrWhiteSpace(Name) && issuer is not null) Name = issuer;
        if (Username.Length == 0 && account is not null) Username = account;
        Problem = null;
        Changed();
    }

    /// <summary>Fills a new login from what was typed elsewhere.</summary>
    public void Prefill(string name, string? website)
    {
        Name = name;
        if (website is not null && Websites is [var first, ..]) first.Website = website;
        Changed();
    }

    public void SetProperty(string key, string value)
    {
        Properties[key] = value;
        Changed();
    }

    public string Property(string key) => Properties.GetValueOrDefault(key, "");

    public void AddField()
    {
        Fields.Add(new CustomFieldRow { Key = _keys++ });
        Changed();
    }

    public void RemoveField(CustomFieldRow row)
    {
        Fields.Remove(row);
        Changed();
    }

    public void SetFieldKind(CustomFieldRow row, CustomFieldKind kind)
    {
        if (row.Kind == kind) return;
        row.Kind = kind;
        row.Value = kind == CustomFieldKind.Boolean ? "false" : "";
        Changed();
    }

    /// <summary>A file to add, or to put in place of <paramref name="replaced"/>.</summary>
    public void AddFile(string name, byte[] contents, AttachmentRow? replaced = null) =>
        SelectFile(name, contents, null, replaced);

    public void AddStagedFile(string name, StagedFile file, AttachmentRow? replaced = null) =>
        SelectFile(name, null, file, replaced);

    void SelectFile(string name, byte[]? contents, StagedFile? file, AttachmentRow? replaced)
    {
        if (contents?.LongLength > MaxAttachmentBytes)
        {
            Problem = _app.Text.FileTooLarge(name);
        }
        else if (replaced is not null)
        {
            replaced.Staged?.Dispose();
            replaced.Staged = file;
            replaced.Contents = contents;
            Problem = null;
        }
        else
        {
            Attachments.Add(new AttachmentRow { Key = _keys++, Name = name, Contents = contents, Staged = file });
            Problem = null;
        }

        Changed();
    }

    public void RemoveFile(AttachmentRow row)
    {
        if (Attachments.Remove(row)) row.Staged?.Dispose();
        Changed();
    }

    public void Fail(string problem)
    {
        Problem = problem;
        Changed();
    }

    public void GenerateSshKey()
    {
        var pair = SshKeyPair.GenerateEd25519(Name.Trim());
        UseSshKey(pair.PrivateKey, pair.PublicKey, pair.Fingerprint);
    }

    /// <summary>Takes a private key file: UTF-8, not encrypted, at most 1 MiB.</summary>
    public void ImportSshKey(byte[] file)
    {
        if (file.Length is 0 or > MaxSshKeyBytes)
        {
            Fail(_app.Text.InvalidSshKey);
            return;
        }

        try
        {
            var text = StrictUtf8.GetString(file);
            var key = SshPrivateKey.Parse(text);
            UseSshKey(text, key.AuthorizedKey, key.Fingerprint);
        }
        catch (Exception error) when (error is SshKeyException or DecoderFallbackException)
        {
            Fail(_app.Text.InvalidSshKey);
        }
    }

    /// <summary>Saves the draft.</summary>
    /// <returns>False when the item was not saved; <see cref="Problem"/> then says why.</returns>
    /// <remarks>
    /// An item that was saved but whose attachments were not counts as saved, so that saving again does not make it
    /// twice: <see cref="AttachmentProblem"/> says what is missing.
    /// </remarks>
    public async Task<bool> SaveAsync()
    {
        if (!CanSave || Source is not { } source) return false;
        Saving = true;
        Problem = null;
        Changed();
        try
        {
            if (Original is { } item) await UpdateAsync(source, item);
            else await CreateAsync(source);
            return true;
        }
        catch (Exception error)
        {
            Problem = _app.Text.Failure(error);
            Conflict = error is ApiException { Error.IsRevisionConflict: true };
            return false;
        }
        finally
        {
            Saving = false;
            Changed();
        }
    }

    /// <summary>True when the server refused the save because the item changed elsewhere.</summary>
    public bool Conflict { get; private set; }

    public string? AttachmentProblem { get; private set; }

    /// <summary>The id of the saved item.</summary>
    public string? SavedId { get; private set; }

    async Task CreateAsync(IVaultSource source)
    {
        var fields = CleanFields();
        // A secret pasted into the name by mistake must not become the item's readable title.
        var name = IsHiddenValue(Name, fields) ? _app.Text.DefaultItemName : Name.Trim();
        var (uris, matches) = WebsiteValues(siteOnly: _app.NewItemSiteOnly);
        var login = Kind == ItemKind.Login;
        var edit = new CipherEdit
        {
            Name = name,
            Notes = Notes,
            Folder = new FolderChoice(OrganizationId is null ? FolderId : null),
            Reprompt = Reprompt,
            Favorite = Favorite,
            Username = login ? Username : null,
            Password = login ? Password : null,
            Totp = login ? Totp.Trim() : null,
            Uris = login ? uris : null,
            UriMatches = login ? matches : null,
            Properties = Properties.Where(p => p.Value.Length > 0).ToDictionary(StringComparer.Ordinal),
            CustomFields = fields.Count > 0 ? fields : null,
        };
        SavedId = await source.CreateAsync(
            (CipherKind)Kind, edit, OrganizationId,
            OrganizationId is null ? null : [.. CollectionIds]);
        await SaveAttachmentsAsync(source, SavedId);
    }

    async Task UpdateAsync(IVaultSource source, VaultItem item)
    {
        var fields = CleanFields();
        var edit = new CipherEdit
        {
            Name = Name.Trim() != item.Name && !IsHiddenValue(Name, fields) ? Name.Trim() : null,
            Notes = Notes != (item.Notes ?? "") ? Notes : null,
            Folder = IsMoving && item.FolderId is not null
                ? new FolderChoice(null)
                : FolderId != item.FolderId && !IsMoving ? new FolderChoice(FolderId) : null,
            Reprompt = Reprompt != item.Reprompt ? Reprompt : null,
            Favorite = Favorite != item.Favorite ? Favorite : null,
            Properties = Properties
                .Where(p => item.Properties.GetValueOrDefault(p.Key, "") != p.Value)
                .ToDictionary(StringComparer.Ordinal),
            CustomFields = fields.SequenceEqual(item.CustomFields.Where(f => f.Kind != CustomFieldKind.Linked))
                ? null
                : fields,
        };

        if (Kind == ItemKind.Login)
        {
            var (uris, matches) = WebsiteValues(siteOnly: false);
            var sameSites = uris.SequenceEqual(item.Websites)
                && matches.Count == item.UriMatches.Count
                && matches.All(m => item.UriMatches.TryGetValue(m.Key, out var old) && old == m.Value);
            edit = edit with
            {
                Username = Username != (item.Username ?? "") ? Username : null,
                Password = Password != (item.Password ?? "") ? Password : null,
                Totp = Totp.Trim() != (item.TotpSecret ?? "") ? Totp.Trim() : null,
                Uris = sameSites ? null : uris,
                UriMatches = sameSites ? null : matches,
            };
        }

        // The fields first, then the move: sharing encrypts the server's copy again, so it must hold the new values.
        if (edit != new CipherEdit()) await source.UpdateAsync(item.Id, edit);
        if (IsMoving)
        {
            await source.ShareAsync(item.Id, OrganizationId!, [.. CollectionIds]);
        }
        else if (IsShared && !CollectionIds.SetEquals(item.CollectionIds))
        {
            await source.SetCollectionsAsync(item.Id, [.. CollectionIds]);
        }

        SavedId = item.Id;
        await SaveAttachmentsAsync(source, item.Id);
    }

    /// <summary>
    /// Adds and replaces before anything is removed. A replaced or renamed file is uploaded first and the old one
    /// deleted after, so that a failure loses nothing.
    /// </summary>
    async Task SaveAttachmentsAsync(IVaultSource source, string itemId)
    {
        try
        {
            var existing = Original?.Attachments ?? [];
            foreach (var row in Attachments)
            {
                if (row.Staged is { } file)
                {
                    await source.AddStagedAttachmentAsync(itemId, row.Name.Trim(), file);
                    if (row.Existing is { } replaced) await source.DeleteAttachmentAsync(itemId, replaced.Id);
                }
                else if (row.Existing is not { } old)
                {
                    await source.AddAttachmentAsync(itemId, row.Name.Trim(), row.Contents!);
                }
                else if (row.Contents is not null || row.Name.Trim() != old.FileName)
                {
                    if (row.Contents is { } contents)
                    {
                        await source.AddAttachmentAsync(itemId, row.Name.Trim(), contents);
                    }
                    else
                    {
                        await using var original = await source.OpenAttachmentAsync(itemId, old);
                        using var renamed = await StagedFile.CreateAsync(original);
                        await source.AddStagedAttachmentAsync(itemId, row.Name.Trim(), renamed);
                    }
                    await source.DeleteAttachmentAsync(itemId, old.Id);
                }
            }

            foreach (var old in existing.Where(a => Attachments.TrueForAll(row => row.Existing?.Id != a.Id)))
            {
                await source.DeleteAttachmentAsync(itemId, old.Id);
            }
        }
        catch (Exception error)
        {
            AttachmentProblem = _app.Text.AttachmentNotSaved(_app.Text.Failure(error));
        }
    }

    void Load(VaultItem item)
    {
        var clone = Mode is EditorMode.Copy;
        Name = clone ? _app.Text.CloneName(item.Name) : item.Name;
        Username = item.Kind == ItemKind.Login ? item.Username ?? "" : "";
        Password = item.Password ?? "";
        Totp = item.TotpSecret ?? "";
        Notes = item.Notes ?? "";
        // A copy of a shared item is the user's own, which has no folder yet.
        FolderId = clone && item.OrganizationId is not null ? null : item.FolderId;
        Reprompt = item.Reprompt;
        Favorite = !clone && item.Favorite;
        if (item.Kind == ItemKind.Login)
        {
            Websites.AddRange(item.Websites.Count == 0
                ? [Row("")]
                : item.Websites.Select(site => Row(site, item.UriMatches.TryGetValue(site, out var match) ? match : null)));
        }

        foreach (var (key, value) in item.Properties) Properties[key] = value;
        Fields.AddRange(item.CustomFields
            .Where(field => field.Kind != CustomFieldKind.Linked)
            .Select(field => new CustomFieldRow { Key = _keys++, Name = field.Name, Value = field.Value, Kind = field.Kind }));
        if (clone) return;

        Attachments.AddRange(item.Attachments.Select(a => new AttachmentRow { Key = _keys++, Existing = a, Name = a.FileName }));
        if (item.OrganizationId is { } organization)
        {
            OrganizationId = organization;
            CollectionIds.UnionWith(item.CollectionIds);
        }
    }

    WebsiteRow Row(string website, UriMatch? match = null) => new() { Key = _keys++, Website = website, Match = match };

    void UseSshKey(string privateKey, string publicKey, string fingerprint)
    {
        Properties["privateKey"] = privateKey;
        Properties["publicKey"] = publicKey;
        Properties["keyFingerprint"] = fingerprint;
        Problem = null;
        Changed();
    }

    List<CustomField> CleanFields() =>
        [.. Fields.Where(f => !string.IsNullOrWhiteSpace(f.Name)).Select(f => new CustomField(f.Name, f.Value, f.Kind))];

    static bool IsHiddenValue(string name, IEnumerable<CustomField> fields) =>
        fields.Any(f => f.Kind == CustomFieldKind.Hidden && f.Value.Length > 0 && f.Value == name.Trim());

    (List<string> Uris, Dictionary<string, UriMatch> Matches) WebsiteValues(bool siteOnly)
    {
        List<string> uris = [];
        Dictionary<string, UriMatch> matches = [with(comparer: StringComparer.Ordinal)];
        foreach (var row in Websites)
        {
            if (row.Website.Trim().Length == 0) continue;
            var site = siteOnly && row.Match?.UsesFullAddress() != true ? WebsiteSiteOnly.Apply(row.Website) : row.Website;
            // Two pages of one site become the same address.
            if (siteOnly && uris.Contains(site)) continue;
            uris.Add(site);
            if (row.Match is { } match) matches.TryAdd(site, match);
        }

        return (uris, matches);
    }

    /// <summary>Everything the user can change, to tell whether anything was.</summary>
    List<string?> Snapshot()
    {
        List<string?> all =
        [
            AccountId, Name, Notes, Username, Password, Totp, FolderId, NewFolderName,
            Favorite ? "1" : "0", Reprompt ? "1" : "0", OrganizationId,
        ];
        all.AddRange(CollectionIds.Order(StringComparer.Ordinal));
        all.Add("\0websites");
        all.AddRange(Websites.SelectMany(w => new[] { w.Website, w.Match?.ToString() }));
        all.Add("\0properties");
        all.AddRange(Properties.Where(p => p.Value.Length > 0).OrderBy(p => p.Key, StringComparer.Ordinal)
            .SelectMany(p => new[] { p.Key, p.Value }));
        all.Add("\0fields");
        all.AddRange(Fields.SelectMany(f => new[] { f.Name, f.Value, f.Kind.ToString() }));
        all.Add("\0files");
        all.AddRange(Attachments.SelectMany(a => new[] { a.Existing?.Id, a.Name, a.HasFile ? "new" : "" }));
        return all;
    }
}

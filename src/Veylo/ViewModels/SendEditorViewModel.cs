using AwAUI.Mvvm;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>What a new Send starts with when it shares an item. It does not print the item's content.</summary>
public sealed record SendPrefill(string AccountId, string Name, string Text)
{
    private bool PrintMembers(System.Text.StringBuilder builder) => false;
}

/// <summary>What a finished form asks for.</summary>
/// <param name="Original">The Send being changed, or null for a new one.</param>
public sealed record SendRequest(string AccountId, SendItem? Original, SendDraft Draft, bool RemovePassword)
{
    private bool PrintMembers(System.Text.StringBuilder builder) => false;
}

/// <summary>The form for a new Send, or for changes to one.</summary>
public sealed class SendEditorViewModel : ObservableObject
{
    public const long MaxFileBytes = EditorViewModel.MaxAttachmentBytes;

    public static IReadOnlyList<int> DeleteAfterChoices { get; } = [1, 2, 3, 7, 14, 30];

    readonly AppModel _app;

    public SendEditorViewModel(AppModel app, SendItem? original = null, SendPrefill? prefill = null, string? accountId = null)
    {
        _app = app;
        Original = original;
        SharesItem = prefill is not null;
        var now = app.Services.Time.GetUtcNow();
        // Only an account that can be written to can take a new Send.
        Accounts = [.. app.Sources.Where(source => source.CanWrite).Select(source => source.Account.Id)];
        AccountId = original?.AccountId
            ?? Accounts.FirstOrDefault(id => id == (prefill?.AccountId ?? accountId))
            ?? (Accounts.Count == 1 ? Accounts[0] : null);
        DeletesOn = original?.DeletionDate ?? now.AddDays(7);
        Expires = original?.ExpirationDate is not null;
        ExpiresAt = original?.ExpirationDate ?? now.AddDays(1);
        if (original is not null)
        {
            IsFile = original.Kind == SendKind.File;
            Name = original.Name;
            Text = original.Text ?? "";
            HideText = original.HideText;
            FileName = original.FileName;
            Notes = original.Notes ?? "";
            HideEmail = original.HideEmail;
            Disabled = original.Disabled;
            LimitViews = original.MaxAccessCount is not null;
            MaxViews = original.MaxAccessCount ?? 1;
        }
        else if (prefill is not null)
        {
            Name = prefill.Name;
            Text = prefill.Text;
            // Hidden until the recipient reveals it: what an item holds is secret.
            HideText = true;
        }
    }

    public int Revision { get; private set; }

    public SendItem? Original { get; }

    /// <summary>True for a Send made to share an item.</summary>
    public bool SharesItem { get; }

    public IReadOnlyList<string> Accounts { get; }

    public string? AccountId { get; private set; }

    public bool IsFile { get; private set; }

    public string Name { get; private set; } = "";

    public string Text { get; private set; } = "";

    public bool HideText { get; private set; }

    public string? FileName { get; private set; }

    public byte[]? FileContents { get; private set; }

    public StagedFile? Staged { get; private set; }

    public int DeleteAfterDays { get; private set; } = 7;

    /// <summary>When an existing Send is deleted.</summary>
    public DateTimeOffset DeletesOn { get; private set; }

    public bool Expires { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public bool LimitViews { get; private set; }

    public int MaxViews { get; private set; } = 1;

    public string Password { get; private set; } = "";

    public bool RemovePassword { get; private set; }

    public bool HideEmail { get; private set; }

    public bool Disabled { get; private set; }

    public string Notes { get; private set; } = "";

    public string? Problem { get; private set; }

    public bool Saving { get; private set; }

    public bool CanSave => !Saving && AccountId is not null && Name.Trim().Length > 0
        && (IsFile ? Original is not null || FileContents is not null || Staged is not null : Text.Length > 0);

    /// <summary>When the Send is deleted, as the form stands.</summary>
    public DateTimeOffset Deletion =>
        Original is null ? _app.Services.Time.GetUtcNow().AddDays(DeleteAfterDays) : DeletesOn;

    public void SetAccount(string id) => Set(() => AccountId = id);

    public void SetFileKind(bool file) => Set(() => IsFile = file);

    public void SetName(string value) => Set(() => Name = value);

    public void SetText(string value) => Set(() => Text = value);

    public void SetHideText(bool value) => Set(() => HideText = value);

    public void SetDeleteAfter(int days) => Set(() => DeleteAfterDays = days);

    public void SetDeletesOn(DateTimeOffset value) => Set(() => DeletesOn = value);

    public void SetExpires(bool value) => Set(() => Expires = value);

    public void SetExpiresAt(DateTimeOffset value) => Set(() => ExpiresAt = value);

    public void SetLimitViews(bool value) => Set(() => LimitViews = value);

    public void SetMaxViews(int value) => Set(() => MaxViews = Math.Clamp(value, 1, 100));

    public void SetPassword(string value) => Set(() => Password = value);

    public void SetRemovePassword(bool value) => Set(() =>
    {
        RemovePassword = value;
        if (value) Password = "";
    });

    public void SetHideEmail(bool value) => Set(() => HideEmail = value);

    public void SetDisabled(bool value) => Set(() => Disabled = value);

    public void SetNotes(string value) => Set(() => Notes = value);

    public void SetFile(string name, byte[] contents) => SelectFile(name, contents, null);

    public void SetStagedFile(string name, StagedFile file) => SelectFile(name, null, file);

    void SelectFile(string name, byte[]? contents, StagedFile? file)
    {
        if (contents?.LongLength > MaxFileBytes)
        {
            Fail(_app.Text.FileTooLarge(name));
            return;
        }

        Set(() =>
        {
            // A name that only repeats the file's goes along with another file. One the user wrote stays.
            if (Name.Length == 0 || Name == FileName) Name = name;
            FileName = name;
            Staged?.Dispose();
            Staged = file;
            FileContents = contents;
        });
    }

    /// <summary>Takes the chosen file away again.</summary>
    public void ClearFile() => Set(() =>
    {
        if (Name == FileName) Name = "";
        FileName = null;
        Staged?.Dispose();
        Staged = null;
        FileContents = null;
    });

    public void Fail(string problem)
    {
        Problem = problem;
        Touch();
    }

    /// <summary>The request the form stands for. Call only when <see cref="CanSave"/>.</summary>
    public SendRequest Request()
    {
        var now = _app.Services.Time.GetUtcNow();
        var deletion = Deletion;
        SendContent content = IsFile
            // The file of an existing Send stays on the server as it is: only its name is sent again.
            ? new SendContent.FileSend(FileName ?? "", Original is null ? FileContents ?? [] : []) { Staged = Staged }
            : new SendContent.TextSend(Text, HideText);
        // The link cannot outlive the Send.
        var latest = deletion > now.AddMinutes(1) ? deletion : now.AddMinutes(1);
        var draft = new SendDraft(Name.Trim(), content, deletion)
        {
            Notes = Notes,
            ExpirationDate = Expires ? ExpiresAt > latest ? latest : ExpiresAt : null,
            MaxAccessCount = LimitViews ? MaxViews : null,
            Password = RemovePassword || Password.Length == 0 ? null : Password,
            HideEmail = HideEmail,
            Disabled = Disabled,
        };
        return new SendRequest(AccountId!, Original, draft, Original is not null && RemovePassword);
    }

    public void SetSaving(bool saving)
    {
        Saving = saving;
        if (saving) Problem = null;
        Touch();
    }

    void Set(Action change)
    {
        change();
        Problem = null;
        Touch();
    }

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}

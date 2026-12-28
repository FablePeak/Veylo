using System.Security.Cryptography;
using AwAUI.Mvvm;
using Veylo.Services;
using Veylo.State;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.ViewModels;

public enum ImportStage
{
    Choose,
    Preview,
    Importing,
    Done,

    /// <summary>A request was not confirmed. Nothing is sent again.</summary>
    Interrupted,
}

/// <summary>
/// One import: the file, what was read from it, where it goes and what came of it. It holds secrets until it is closed.
/// </summary>
public sealed class ImportViewModel : ObservableObject
{
    readonly AppModel _app;
    readonly HashSet<ImportedItem> _duplicates = [];
    byte[]? _data;

    public ImportViewModel(AppModel app, string? accountId)
    {
        _app = app;
        AccountId = app.Sources.Count == 1
            ? app.Sources[0].Account.Id
            : app.Sources.FirstOrDefault(source => source.Account.Id == accountId)?.Account.Id;
    }

    AppText Text => _app.Text;

    public int Revision { get; private set; }

    public ImportStage Stage { get; private set; }

    public IReadOnlyList<IVaultSource> Accounts => _app.Sources;

    public string? AccountId { get; private set; }

    /// <summary>The organization the items go into, or null for the personal vault.</summary>
    public string? OrganizationId { get; private set; }

    public IVaultSource? Source => _app.Sources.FirstOrDefault(source => source.Account.Id == AccountId);

    public IReadOnlyList<Grouping> Organizations => Source?.TransferOrganizations ?? [];

    public string? FileName { get; private set; }

    public bool NeedsPassword { get; private set; }

    public string FilePassword { get; private set; } = "";

    public ImportPreview? Preview { get; private set; }

    public bool SkipDuplicates { get; private set; } = true;

    public int DuplicateCount => _duplicates.Count;

    /// <summary>Logins that are there with another password. They are not duplicates: they come in beside the old ones.</summary>
    public int OtherPasswordCount { get; private set; }

    /// <summary>The items that will be sent.</summary>
    public IReadOnlyList<ImportedItem> Included { get; private set; } = [];

    public int Imported { get; private set; }

    public string? Error { get; private set; }

    /// <summary>What an interrupted import, or a failed sync after a good one, leaves to say.</summary>
    public string? Report { get; private set; }

    public bool Busy { get; private set; }

    public bool Closed { get; private set; }

    public void ChooseAccount(string id)
    {
        if (Busy || AccountId == id) return;
        AccountId = id;
        OrganizationId = null;
        Error = null;
        Count();
    }

    public void ChooseVault(string? organizationId)
    {
        if (Busy || OrganizationId == organizationId) return;
        OrganizationId = organizationId;
        Count();
    }

    public void SetSkipDuplicates(bool skip)
    {
        SkipDuplicates = skip;
        Include();
        Touch();
    }

    public void SetFilePassword(string password)
    {
        FilePassword = password;
        Error = null;
        Touch();
    }

    /// <summary>Reads the chosen file, and then what is in it.</summary>
    public async Task LoadAsync(string name, Func<Task<Stream>> open)
    {
        if (Busy || Closed) return;
        Reset();
        FileName = name;
        Busy = true;
        Touch();
        try
        {
            await using var stream = await open();
            if (!Closed)
            {
                var data = await ReadAsync(stream);
                if (Closed) CryptographicOperations.ZeroMemory(data);
                else _data = data;
            }
        }
        catch (ImportException refused)
        {
            Error = Text.ImportRefused(refused.Error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Error = Text.CouldNotOpenFile;
        }

        Busy = false;
        Touch();
        if (_data is not null) await ReadPreviewAsync();
    }

    /// <summary>Reads the loaded file again, with the file password that was typed.</summary>
    public async Task ReadPreviewAsync()
    {
        if (_data is not { } data || Source is not { } source || Busy || Closed) return;
        if (NeedsPassword && FilePassword.Length == 0) return;
        Busy = true;
        Error = null;
        Touch();
        // Taken over while it is read: closing the dialog meanwhile must not clear it, and a second copy costs memory.
        _data = null;
        try
        {
            var preview = await source.PreviewImportAsync(data, NeedsPassword ? FilePassword : null);
            if (!Closed)
            {
                Preview = preview;
                Stage = ImportStage.Preview;
                NeedsPassword = false;
                FilePassword = "";
            }
        }
        catch (ImportException refused) when (refused.Error == ImportError.PasswordRequired)
        {
            if (!Closed) NeedsPassword = true;
        }
        catch (ImportException refused)
        {
            if (!Closed) Error = Text.ImportRefused(refused.Error);
        }
        catch (Exception error)
        {
            if (!Closed) Error = Text.Failure(error);
        }
        finally
        {
            // Kept only for another try, with the right password.
            if (NeedsPassword && !Closed) _data = data;
            else CryptographicOperations.ZeroMemory(data);
            Busy = false;
        }

        Count();
    }

    public async Task ImportAsync()
    {
        if (Stage != ImportStage.Preview || Busy || Included.Count == 0 || Preview is not { } preview
            || Source is not { CanWrite: true } source)
        {
            return;
        }

        var items = Included;
        Stage = ImportStage.Importing;
        Busy = true;
        Error = null;
        Report = null;
        Touch();
        try
        {
            var synced = await source.ImportAsync(items, preview.Folders, OrganizationId);
            Imported = items.Count;
            Report = synced ? null : Text.ImportSavedNotSynced;
            Stage = ImportStage.Done;
        }
        catch (ImportDeliveryException stopped)
        {
            Stage = ImportStage.Interrupted;
            Report = Text.DeliveryReport(stopped.Confirmed, stopped.Uncertain, stopped.NotSent);
            Error = stopped.InnerException is { } cause ? Text.Failure(cause) : null;
        }
        catch (Exception error)
        {
            Stage = ImportStage.Preview;
            Error = Text.ImportFailed(Text.Failure(error));
        }

        Busy = false;
        Touch();
    }

    public async Task SyncAsync()
    {
        if (Source is not { } source || Busy) return;
        Busy = true;
        Touch();
        try
        {
            await source.RefreshAsync();
            Error = null;
        }
        catch (Exception)
        {
            Error = Text.CouldNotSyncAfterImport;
        }

        Busy = false;
        Touch();
    }

    /// <summary>Back to choosing a file.</summary>
    public void Back()
    {
        if (Busy) return;
        Reset();
        Touch();
    }

    /// <summary>The dialog is gone: what was read from the file goes with it.</summary>
    public void Close()
    {
        Closed = true;
        Reset();
    }

    void Reset()
    {
        Forget();
        _duplicates.Clear();
        OtherPasswordCount = 0;
        Included = [];
        Preview = null;
        FileName = null;
        NeedsPassword = false;
        FilePassword = "";
        Error = null;
        Report = null;
        Stage = ImportStage.Choose;
    }

    void Forget()
    {
        if (_data is { } data) CryptographicOperations.ZeroMemory(data);
        _data = null;
    }

    void Count()
    {
        _duplicates.Clear();
        OtherPasswordCount = 0;
        if (Preview is { } preview && Source is { } source)
        {
            _duplicates.UnionWith(VaultImport.Repeated(preview.Items, preview.Folders));
            var match = VaultImport.MatchIn(source.Items.Where(item => item.OrganizationId == OrganizationId));
            foreach (var item in preview.Items)
            {
                switch (match(item))
                {
                    case ImportMatch.Held:
                        _duplicates.Add(item);
                        break;
                    case ImportMatch.OtherPassword when !_duplicates.Contains(item):
                        OtherPasswordCount++;
                        break;
                }
            }
        }

        Include();
        Touch();
    }

    void Include() => Included = Preview is not { } preview || Source is null ? []
        : SkipDuplicates ? [.. preview.Items.Where(item => !_duplicates.Contains(item))]
        : preview.Items;

    static async Task<byte[]> ReadAsync(Stream stream)
    {
        if (stream.CanSeek && stream.Length > VaultImport.MaxFileBytes) throw new ImportException(ImportError.TooLarge);
        // Of the right size from the start, so that no smaller copies of the secrets stay behind.
        using var contents = new MemoryStream(stream.CanSeek ? (int)stream.Length : 0);
        byte[]? result = null;
        var buffer = new byte[81_920];
        try
        {
            int read;
            while ((read = await stream.ReadAsync(buffer)) > 0)
            {
                if (contents.Length + read > VaultImport.MaxFileBytes) throw new ImportException(ImportError.TooLarge);
                contents.Write(buffer, 0, read);
            }

            result = contents.GetBuffer().Length == contents.Length ? contents.GetBuffer() : contents.ToArray();
            return result;
        }
        finally
        {
            if (result != contents.GetBuffer()) CryptographicOperations.ZeroMemory(contents.GetBuffer());
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}

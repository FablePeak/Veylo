using AwAUI.Mvvm;
using Veylo.Services;
using Veylo.State;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.ViewModels;

public enum CodeImportStage
{
    Scan,
    Review,
    Importing,
    Done,

    /// <summary>The new logins were sent and not confirmed. Nothing is sent again.</summary>
    Interrupted,
}

/// <summary>Where the codes of one account go.</summary>
public closed record CodeTarget
{
    private CodeTarget()
    {
    }

    public sealed record NewLogin : CodeTarget;

    public sealed record Existing(VaultItem Item) : CodeTarget;

    public sealed record Nowhere : CodeTarget;
}

/// <summary>One account of the export, and where its codes go.</summary>
public sealed record ImportedCode(AuthenticatorAccount Account, IReadOnlyList<VaultItem> Candidates, CodeTarget Target);

/// <summary>
/// The import of a Google Authenticator export: its QR codes, the accounts in them and the login each one goes to. It
/// holds secrets until it is closed.
/// </summary>
public sealed class CodeImportViewModel : ObservableObject
{
    readonly AppModel _app;
    readonly Dictionary<(int Batch, int Index), AuthenticatorPart> _parts = [];

    public CodeImportViewModel(AppModel app, string? accountId)
    {
        _app = app;
        AccountId = app.Sources.Count == 1
            ? app.Sources[0].Account.Id
            : app.Sources.FirstOrDefault(source => source.Account.Id == accountId)?.Account.Id;
    }

    AppText Text => _app.Text;

    public int Revision { get; private set; }

    public CodeImportStage Stage { get; private set; }

    public IReadOnlyList<IVaultSource> Accounts => _app.Sources;

    public string? AccountId { get; private set; }

    public IVaultSource? Source => _app.Sources.FirstOrDefault(source => source.Account.Id == AccountId);

    /// <summary>How many QR codes were read.</summary>
    public int PartsRead => _parts.Count;

    /// <summary>How many QR codes the exports have that were read so far.</summary>
    public int PartsExpected => _parts.Values.GroupBy(part => part.BatchId).Sum(batch => batch.Max(part => part.Size));

    public IReadOnlyList<ImportedCode> Codes { get; private set; } = [];

    /// <summary>Accounts that are left out because an item of the vault has the same key already.</summary>
    public int AlreadyHeld { get; private set; }

    public IReadOnlyList<UnsupportedAccount> Unsupported { get; private set; } = [];

    public int ChosenCount => Codes.Count(code => code.Target is not CodeTarget.Nowhere);

    /// <summary>How many existing logins got their codes.</summary>
    public int Attached { get; private set; }

    /// <summary>How many logins were made.</summary>
    public int Created { get; private set; }

    public string? Error { get; private set; }

    /// <summary>What an interrupted import, or a failed sync after a good one, leaves to say.</summary>
    public string? Report { get; private set; }

    public bool Busy { get; private set; }

    public bool Closed { get; private set; }

    public void ChooseAccount(string id)
    {
        if (Busy || AccountId == id) return;
        AccountId = id;
        Error = null;
        Match();
    }

    /// <summary>Takes what the QR codes of a picture say. The review opens by itself once every code was read.</summary>
    /// <param name="problem">What went wrong with a picture, when there were several.</param>
    public void Add(IReadOnlyList<string> payloads, string? problem = null)
    {
        if (Closed || Busy || Stage != CodeImportStage.Scan) return;
        var (added, repeated, damaged) = (0, 0, 0);
        foreach (var payload in payloads.Where(AuthenticatorExport.IsExport))
        {
            if (AuthenticatorExport.Parse(payload) is not { } part) damaged++;
            else if (_parts.TryAdd((part.BatchId, part.Index), part)) added++;
            else repeated++;
        }

        Error = problem
            ?? (damaged > 0 ? Text.DamagedExportCode
                : added > 0 ? null
                : repeated > 0 ? Text.ExportCodeReadAlready
                : payloads.Count > 0 ? Text.NotAnExportCode
                : Text.NoQrCode);
        if (added > 0 && Error is null && PartsRead == PartsExpected) Review();
        else Touch();
    }

    public void Fail(string message)
    {
        if (Closed) return;
        Error = message;
        Touch();
    }

    /// <summary>Shows the accounts read so far, also when some QR codes of the export are missing.</summary>
    public void Review()
    {
        if (Busy || _parts.Count == 0) return;
        Stage = CodeImportStage.Review;
        Error = null;
        Match();
    }

    /// <summary>Back to reading QR codes. Those that were read stay.</summary>
    public void Back()
    {
        if (Busy || Stage != CodeImportStage.Review) return;
        Stage = CodeImportStage.Scan;
        Error = null;
        Touch();
    }

    public void Choose(ImportedCode code, CodeTarget target)
    {
        if (Busy) return;
        Codes =
        [
            .. Codes.Select(other =>
                ReferenceEquals(other, code) ? other with { Target = target }
                // One login holds one key: the account that had it before becomes a login of its own.
                : target is CodeTarget.Existing chosen && IsSame(other.Target, chosen.Item) ? other with { Target = new CodeTarget.NewLogin() }
                : other),
        ];
        Error = null;
        Touch();
    }

    public async Task ImportAsync()
    {
        if (Stage != CodeImportStage.Review || Busy || ChosenCount == 0 || Source is not { CanWrite: true } source) return;

        // A sync may have changed or removed a login since it was chosen. A key that it has now is not replaced.
        var open = Targets(source).Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        if (Codes.Any(code => code.Target is CodeTarget.Existing existing && !open.Contains(existing.Item.Id)))
        {
            Match();
            Fail(Text.CodeTargetsChanged);
            return;
        }

        Stage = CodeImportStage.Importing;
        Busy = true;
        Error = null;
        Report = null;
        Touch();
        try
        {
            foreach (var code in Codes)
            {
                // A lock closes the dialog and forgets the keys: nothing more is sent.
                if (Closed) return;
                if (code.Target is not CodeTarget.Existing existing) continue;
                await source.UpdateAsync(existing.Item.Id, new CipherEdit { Totp = code.Account.Link });
                // What was saved leaves the list, so that trying again after a failure does not send it twice.
                Codes = [.. Codes.Where(other => !ReferenceEquals(other, code))];
                Attached++;
            }

            var created = Codes.Where(code => code.Target is CodeTarget.NewLogin)
                .Select(code => VaultImport.FromAuthenticator(code.Account)).ToList();
            if (created.Count > 0)
            {
                var synced = await source.ImportAsync(created, []);
                Created = created.Count;
                Report = synced ? null : Text.ImportSavedNotSynced;
            }

            Stage = CodeImportStage.Done;
        }
        catch (ImportDeliveryException stopped)
        {
            Stage = CodeImportStage.Interrupted;
            Report = Text.DeliveryReport(Attached + stopped.Confirmed, stopped.Uncertain, stopped.NotSent);
            Error = stopped.InnerException is { } cause ? Text.Failure(cause) : null;
        }
        catch (Exception error)
        {
            Stage = CodeImportStage.Review;
            Error = Text.ImportFailed(Text.Failure(error));
        }

        Busy = false;
        if (Stage is CodeImportStage.Done or CodeImportStage.Interrupted) Forget();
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

    /// <summary>The dialog is gone: the keys go with it.</summary>
    public void Close()
    {
        Closed = true;
        Forget();
    }

    void Forget()
    {
        _parts.Clear();
        Codes = [];
        Unsupported = [];
    }

    /// <summary>
    /// The logins that can take a key: personal ones without a key. An organization's login would share it with others,
    /// and one that asks for the master password is not changed without it.
    /// </summary>
    IEnumerable<VaultItem> Targets(IVaultSource source) => source.Items.Where(item =>
        item is { Kind: ItemKind.Login, IsDeleted: false, IsArchived: false, OrganizationId: null }
        && string.IsNullOrEmpty(item.TotpSecret)
        && !_app.NeedsConfirmation(item));

    /// <summary>Finds the login of every account again, for the vault as it is now.</summary>
    void Match()
    {
        if (Stage != CodeImportStage.Review || Source is not { } source)
        {
            Codes = [];
            Touch();
            return;
        }

        var parts = _parts.OrderBy(part => part.Key).Select(part => part.Value).ToList();
        Unsupported = [.. parts.SelectMany(part => part.Unsupported)];
        var held = source.Items.Where(item => !item.IsDeleted).Select(item => item.Totp).OfType<Crypto.Totp>()
            .Select(totp => Crypto.Totp.Base32(totp.Secret)).ToHashSet(StringComparer.Ordinal);
        var targets = Targets(source).ToList();
        HashSet<string> taken = [with(comparer: StringComparer.Ordinal)];
        List<ImportedCode> codes = [];
        AlreadyHeld = 0;
        foreach (var account in parts.SelectMany(part => part.Accounts).DistinctBy(account => account.Link))
        {
            if (Crypto.Totp.Parse(account.Link) is { } totp && held.Contains(Crypto.Totp.Base32(totp.Secret)))
            {
                AlreadyHeld++;
                continue;
            }

            var (candidates, sure) = AuthenticatorMatch.Find(account, targets);
            codes.Add(new ImportedCode(account, candidates, sure is not null && taken.Add(sure.Id)
                ? new CodeTarget.Existing(sure)
                : new CodeTarget.NewLogin()));
        }

        Codes = codes;
        Touch();
    }

    static bool IsSame(CodeTarget target, VaultItem item) =>
        target is CodeTarget.Existing existing && existing.Item.Id == item.Id;

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}

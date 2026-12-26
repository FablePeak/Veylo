using System.Security.Cryptography;
using AwAUI.Mvvm;
using Veylo.Services;
using Veylo.State;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>One export: which vault, in which format, and the passwords it asks for.</summary>
public sealed class ExportViewModel : ObservableObject
{
    readonly AppModel _app;

    public ExportViewModel(AppModel app, string? accountId)
    {
        _app = app;
        AccountId = app.Sources.Count == 1
            ? app.Sources[0].Account.Id
            : app.Sources.FirstOrDefault(source => source.Account.Id == accountId)?.Account.Id;
    }

    AppText Text => _app.Text;

    public int Revision { get; private set; }

    public IReadOnlyList<IVaultSource> Accounts => _app.Sources;

    public string? AccountId { get; private set; }

    /// <summary>The organization to export, or null for the personal vault.</summary>
    public string? OrganizationId { get; private set; }

    public IVaultSource? Source => _app.Sources.FirstOrDefault(source => source.Account.Id == AccountId);

    public IReadOnlyList<Grouping> Organizations => Source?.TransferOrganizations ?? [];

    public ExportFormat Format { get; private set; } = ExportFormat.EncryptedJson;

    public string FilePassword { get; private set; } = "";

    public string Confirmation { get; private set; } = "";

    public string MasterPassword { get; private set; } = "";

    public string? Error { get; private set; }

    public bool Busy { get; private set; }

    public bool Closed { get; private set; }

    bool Encrypted => Format == ExportFormat.EncryptedJson;

    public bool Mismatch => Encrypted && Confirmation.Length > 0 && Confirmation != FilePassword;

    public bool CanExport =>
        !Busy && Source is not null && MasterPassword.Length > 0
        && (!Encrypted || (FilePassword.Length > 0 && FilePassword == Confirmation));

    public void ChooseAccount(string id)
    {
        if (Busy || AccountId == id) return;
        AccountId = id;
        OrganizationId = null;
        MasterPassword = "";
        Changed();
    }

    public void ChooseVault(string? organizationId)
    {
        OrganizationId = organizationId;
        Changed();
    }

    public void ChooseFormat(ExportFormat format)
    {
        Format = format;
        Changed();
    }

    public void SetFilePassword(string password)
    {
        FilePassword = password;
        Changed();
    }

    public void SetConfirmation(string password)
    {
        Confirmation = password;
        Changed();
    }

    public void SetMasterPassword(string password)
    {
        MasterPassword = password;
        Changed();
    }

    /// <summary>
    /// Checks the master password, makes the file and writes it where the user says.
    /// </summary>
    /// <param name="pick">
    /// Asks where to save a file of this name and extension; null when the user gave up.
    /// </param>
    /// <returns>The file that was written, or null.</returns>
    public async Task<ExportFile?> ExportAsync(Func<string, string, Task<Func<byte[], Task>?>> pick)
    {
        if (!CanExport || Closed || Source is not { } source) return null;
        var (format, organizationId) = (Format, OrganizationId);
        Busy = true;
        Error = null;
        Touch();
        ExportFile? file = null;
        try
        {
            if (!await _app.CheckPasswordAsync(source.Account.Id, MasterPassword))
            {
                Error = Text.WrongMasterPassword;
                return null;
            }

            try
            {
                if (!Closed)
                {
                    file = await source.ExportAsync(format, Encrypted ? FilePassword : null, organizationId);
                }
            }
            catch (CompatibilityException)
            {
                Error = Text.ExportUnsupportedItem;
                return null;
            }
            catch (Exception)
            {
                Error = Text.ExportCannotRead;
                return null;
            }

            if (file is null) return null;
            var extension = format == ExportFormat.Csv ? "csv" : "json";
            var now = _app.Services.Time.GetLocalNow();
            var name = FormattableString.Invariant($"veylo_export_{now:yyyyMMddHHmmss}.{extension}");
            try
            {
                // Locked while the save window was open: nothing of the vault is written.
                if (await pick(name, extension) is not { } write || Closed) return null;
                await write(file.Data);
                return file;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                Error = Text.CouldNotSaveFile(name);
                return null;
            }
        }
        finally
        {
            if (file is not null) CryptographicOperations.ZeroMemory(file.Data);
            Busy = false;
            Touch();
        }
    }

    public void Close()
    {
        Closed = true;
        FilePassword = "";
        Confirmation = "";
        MasterPassword = "";
    }

    void Changed()
    {
        Error = null;
        Touch();
    }

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}

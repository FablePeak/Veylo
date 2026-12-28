using Veylo.Vault;

namespace Veylo.Text;

public sealed partial class EnglishText
{
    public override string ImportAndExport => "Import and export";
    public override string ImportTitle => "Import";
    public override string ExportTitle => "Export vault";
    public override string ImportSources =>
        "From Bitwarden, 1Password, LastPass, Proton Pass, Dashlane, Apple Passwords or your browser.";
    public override string ChooseImportFile => "Choose a file";
    public override string ImportFileKinds => "JSON, CSV or 1Password .1pux";
    public override string OrDropFile => "You can also drop the file here.";
    public override string ImportFileType => "Import files";
    public override string FileIsProtected(string name) => $"“{name}” is password-protected";
    public override string FilePassword => "File password";
    public override string ConfirmFilePassword => "Confirm file password";
    public override string FilePasswordsDiffer => "The passwords don't match.";
    public override string ImportRefused(ImportError error) => error switch
    {
        ImportError.PasswordRequired => "This file needs its password.",
        ImportError.WrongPassword => "That file password isn't right.",
        ImportError.OtherAccount =>
            "This file is encrypted with another account's key. Import it into that account, or export it again as password-protected.",
        ImportError.Unsupported => "This file isn't in a format Veylo can import.",
        ImportError.Empty => "There's nothing to import in this file.",
        ImportError.KeePass => "KeePass files are not supported yet.",
        ImportError.TooLarge => "This file is too large to import.",
        _ => "",
    };
    public override string CouldNotOpenFile => "Couldn't open that file.";
    public override string ImportInto => "Import into";
    public override string ImportFormatName(ImportFormat format) => format switch
    {
        ImportFormat.BitwardenJson => "Bitwarden JSON",
        ImportFormat.BitwardenPasswordProtected => "Bitwarden JSON, password-protected",
        ImportFormat.BitwardenAccountEncrypted => "Bitwarden JSON, encrypted with your account",
        ImportFormat.BitwardenCsv => "Bitwarden CSV",
        ImportFormat.ChromeCsv => "Chrome, Edge, Brave or Arc CSV",
        ImportFormat.SafariCsv => "Safari or Apple Passwords CSV",
        ImportFormat.FirefoxCsv => "Firefox CSV",
        ImportFormat.OnePassword1Pux => "1Password (.1pux)",
        ImportFormat.OnePasswordCsv => "1Password CSV",
        ImportFormat.LastPassCsv => "LastPass CSV",
        ImportFormat.ProtonPassCsv => "Proton Pass CSV",
        ImportFormat.DashlaneCsv => "Dashlane CSV",
        _ => "",
    };
    public override string CountOfKind(ItemKind kind, int count) => $"{ItemTypeName(kind)}: {count}";
    public override string PasskeyCount(int count) => $"Passkeys: {count}";
    public override string FolderCount(int count) => $"Folders: {count}";
    public override string CollectionCount(int count) => $"Collections: {count}";
    public override string SkipDuplicates(int count) =>
        count == 1 ? "Skip 1 likely duplicate" : $"Skip {count} likely duplicates";
    public override string DuplicatesExplanation => "Same type, name, username, website and password as an item you already have, or an exact copy of another item in the file.";
    public override string OtherPasswords(int count) => count == 1
        ? "1 login is in your vault with another password. It is imported as a separate item, so that you can keep the right one."
        : $"{count} logins are in your vault with another password. They are imported as separate items, so that you can keep the right ones.";
    public override string CannotImport(int count) =>
        count == 1 ? "1 entry can't be imported" : $"{count} entries can't be imported";
    public override string ImportProblemText(ImportProblem problem) => problem switch
    {
        ImportProblem.UnknownType unknown => $"Item {unknown.Item}: unknown item type",
        ImportProblem.UnsupportedRow row => $"Row {row.Row}: “{row.Type}” items can't be imported from CSV",
    };
    public override string EncryptedBeforeSending => "Encrypted on this computer before anything is sent.";
    public override string ImportCount(int count) => count == 1 ? "Import 1 item" : $"Import {count} items";
    public override string Importing => "Encrypting and importing…";
    public override string ImportedCount(int count) => count == 1 ? "Imported 1 item" : $"Imported {count} items";
    public override string ImportSavedNotSynced => "Import saved. Sync failed; do not import the file again.";
    public override string ImportStopped => "Import stopped. Sync and inspect your vault before importing again.";
    public override string DeliveryReport(int confirmed, int uncertain, int notSent) =>
        $"Confirmed: {confirmed}. Unconfirmed: {uncertain}. Not sent: {notSent}.";
    public override string ImportFailed(string reason) => $"The import didn't go through: {reason}";
    public override string CouldNotSyncAfterImport => "Couldn't sync. The vault on this computer is unchanged.";

    public override string ExportVaultChoice => "Vault";
    public override string ExportFormatLabel => "Format";
    public override string ExportFormatName(ExportFormat format) => format switch
    {
        ExportFormat.EncryptedJson => "Bitwarden password-protected (recommended)",
        ExportFormat.Json => "Bitwarden JSON",
        ExportFormat.Csv => "Bitwarden CSV",
        _ => "",
    };
    public override string NotEncrypted => "Not encrypted";
    public override string NotEncryptedWarning =>
        "Anyone who gets this file can read every password in it. Keep it off shared and synced folders, and delete it when you're done. To keep a backup, choose Bitwarden password-protected.";
    public override string ProtectedExportHint =>
        "Choose a password for the file. Any Bitwarden app can open it with that password.";
    public override string ExportLeavesOut => "Attachments and items in Trash are not exported.";
    public override string ExportUnsupportedItem =>
        "This vault contains an unsupported item type. Export it with an updated Bitwarden client to preserve all data.";
    public override string ExportCannotRead => "Couldn't read the vault. Sync, then try again.";
    public override string Export => "Export";
    public override string Exported(int count, int skipped, int unreadable)
    {
        var text = count == 1 ? "Exported 1 item" : $"Exported {count} items";
        if (skipped > 0) text += $" · {skipped} not supported by CSV";
        if (unreadable > 0) text += $" · {unreadable} could not be read";
        return text;
    }
}

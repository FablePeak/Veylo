using Veylo.Vault;

namespace Veylo.Text;

public abstract partial class AppText
{
    public abstract string ImportAndExport { get; }
    public abstract string ImportTitle { get; }
    public abstract string ExportTitle { get; }
    public abstract string ImportSources { get; }
    public abstract string ChooseImportFile { get; }
    public abstract string ImportFileKinds { get; }
    public abstract string OrDropFile { get; }
    public abstract string ImportFileType { get; }
    public abstract string FileIsProtected(string name);
    public abstract string FilePassword { get; }
    public abstract string ConfirmFilePassword { get; }
    public abstract string FilePasswordsDiffer { get; }
    public abstract string ImportRefused(ImportError error);
    public abstract string CouldNotOpenFile { get; }
    public abstract string ImportInto { get; }
    public abstract string ImportFormatName(ImportFormat format);
    public abstract string CountOfKind(ItemKind kind, int count);
    public abstract string PasskeyCount(int count);
    public abstract string FolderCount(int count);
    public abstract string CollectionCount(int count);
    public abstract string SkipDuplicates(int count);
    public abstract string DuplicatesExplanation { get; }
    public abstract string OtherPasswords(int count);
    public abstract string CannotImport(int count);
    public abstract string ImportProblemText(ImportProblem problem);
    public abstract string EncryptedBeforeSending { get; }
    public abstract string ImportCount(int count);
    public abstract string Importing { get; }
    public abstract string ImportedCount(int count);
    public abstract string ImportSavedNotSynced { get; }
    public abstract string ImportStopped { get; }
    public abstract string DeliveryReport(int confirmed, int uncertain, int notSent);
    public abstract string ImportFailed(string reason);
    public abstract string CouldNotSyncAfterImport { get; }

    public abstract string ExportVaultChoice { get; }
    public abstract string ExportFormatLabel { get; }
    public abstract string ExportFormatName(ExportFormat format);
    public abstract string NotEncrypted { get; }
    public abstract string NotEncryptedWarning { get; }
    public abstract string ProtectedExportHint { get; }
    public abstract string ExportLeavesOut { get; }
    public abstract string ExportUnsupportedItem { get; }
    public abstract string ExportCannotRead { get; }
    public abstract string Export { get; }

    /// <param name="count">How many items the file holds.</param>
    /// <param name="skipped">How many the format cannot carry.</param>
    /// <param name="unreadable">How many could not be decrypted.</param>
    public abstract string Exported(int count, int skipped, int unreadable);
}

using Veylo.Services;
using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.Text;

/// <summary>The texts of changing the vault: the editor, the item and folder commands and their dialogs.</summary>
public abstract partial class AppText
{
    // Kinds and titles
    public abstract string NewItem { get; }
    public abstract string ItemTypeName(ItemKind kind);
    public abstract string NewItemOfKind(ItemKind kind);
    public abstract string EditItem { get; }
    public abstract string CloneItem { get; }
    public abstract string CloneName(string name);
    public abstract string DefaultItemName { get; }

    // Commands
    public abstract string Edit { get; }
    public abstract string Clone { get; }
    public abstract string Save { get; }
    public abstract string Create { get; }
    public abstract string Remove { get; }
    public abstract string RemoveNamed(string name);
    public abstract string Rename { get; }
    public abstract string Undo { get; }
    public abstract string Move { get; }
    public abstract string Restore { get; }
    public abstract string Unarchive { get; }
    public abstract string ArchiveItem { get; }
    public abstract string MoveToTrash { get; }
    public abstract string DeleteForever { get; }
    public abstract string AddToFavorites { get; }
    public abstract string RemoveFromFavorites { get; }
    public abstract string OpenWebsite { get; }
    public abstract string ConnectSsh { get; }
    public abstract string NoSshClient { get; }
    public abstract string SelectedCount(int count);
    public abstract string ClearSelection { get; }
    public abstract string Actions { get; }

    // Editor
    public abstract string Name { get; }
    public abstract string NamePlaceholder { get; }
    public abstract string UsernamePlaceholder { get; }
    public abstract string ChooseAccount { get; }
    public abstract string Generate { get; }
    public abstract string Strength { get; }
    public abstract string StrengthName(StrengthLevel level);
    public abstract string TotpPlaceholder { get; }
    public abstract string InvalidTotp { get; }
    public abstract string Websites { get; }
    public abstract string WebsiteNumber(int number);
    public abstract string AddWebsite { get; }
    public abstract string MoveUp { get; }
    public abstract string MatchDetection { get; }
    public abstract string MatchName(UriMatch? match);
    public abstract string SiteOnly { get; }
    public abstract string ShowHiddenValues { get; }
    public abstract string Favorite { get; }
    public abstract string Reprompt { get; }
    public abstract string RepromptHelp { get; }
    public abstract string OtherDetails { get; }

    /// <summary>The label of a card or identity property, by its JSON name; documents use <see cref="DocumentField"/>.</summary>
    public abstract string PropertyName(string key);

    public abstract string GenerateSshKey { get; }
    public abstract string ImportSshKey { get; }
    public abstract string ReplaceKey { get; }
    public abstract string HiddenPrivateKey(string type);
    public abstract string InvalidSshKey { get; }

    // Custom fields
    public abstract string CustomFields { get; }
    public abstract string AddField { get; }
    public abstract string CustomFieldName { get; }
    public abstract string CustomFieldValue { get; }
    public abstract string CustomFieldType { get; }
    public abstract string CustomFieldTypeName(CustomFieldKind kind);

    // Attachments
    public abstract string AddFiles { get; }
    public abstract string ReplaceFile { get; }
    public abstract string ReplacementSelected { get; }
    public abstract string AttachmentName { get; }
    public abstract string ChangesAppliedOnSave { get; }
    public abstract string FilesUploadAfterSave { get; }
    public abstract string FilesEncrypted { get; }
    public abstract string FileTooLarge(string name);
    public abstract string CouldNotReadFile(string name);
    public abstract string SaveAs { get; }
    public abstract string SavedFile(string name);
    public abstract string CouldNotSaveFile(string name);
    public abstract string CanOnlyBeSaved { get; }

    // Folders
    public abstract string NewFolder { get; }
    public abstract string NewFolderEllipsis { get; }
    public abstract string FolderName { get; }
    public abstract string NestHint { get; }
    public abstract string ParentFolder { get; }
    public abstract string TopLevel { get; }
    public abstract string RenameFolder { get; }
    public abstract string FolderNameWithoutSlash { get; }
    public abstract string DeleteFolder { get; }
    public abstract string DeleteFolderTitle(string name);
    public abstract string DeleteFolderMessage { get; }
    public abstract string DeleteFolderLevelMessage { get; }
    public abstract string NewFolderInside(string name);
    public abstract string MoveToFolder { get; }
    public abstract string FolderNotInAccount { get; }

    // Organizations
    public abstract string VaultDestination { get; }
    public abstract string MyVault { get; }
    public abstract string MovingIsOneWay { get; }
    public abstract string ChooseCollection { get; }
    public abstract string NoWritableCollections { get; }
    public abstract string MoveToOrganization { get; }
    public abstract string MoveToOrganizationTitle { get; }
    public abstract string ShareExplanation(int count);
    public abstract string Organization { get; }
    public abstract string CollectionsCommand { get; }
    public abstract string WhoCanSee(string organization);
    public abstract string LeaveOrganization { get; }
    public abstract string LeaveTitle(string name);
    public abstract string LeaveMessage { get; }

    // Confirmations
    public abstract string DiscardTitle { get; }
    public abstract string DiscardMessage { get; }
    public abstract string DiscardChanges { get; }
    public abstract string KeepEditing { get; }
    public abstract string TrashTitle(int count);
    public abstract string TrashMessage { get; }
    public abstract string DeleteTitle(int count);
    public abstract string CantUndo { get; }

    // What happened
    public abstract string ItemCreated { get; }
    public abstract string ItemSaved { get; }
    public abstract string MovedItems(int count);
    public abstract string SharedItems(int count, string organization);
    public abstract string MovedToTrash(int count);
    public abstract string RestoredItems(int count);
    public abstract string DeletedItems(int count);
    public abstract string ArchivedItems(int count);
    public abstract string UnarchivedItems(int count);
    public abstract string AddedToFavorites { get; }
    public abstract string RemovedFromFavorites { get; }
    public abstract string FolderCreated { get; }
    public abstract string FolderRenamed { get; }
    public abstract string FolderDeleted { get; }
    public abstract string CollectionsUpdated { get; }
    public abstract string LeftOrganization(string name);

    // What went wrong
    public abstract string SomeNotChanged(int count, string error);
    public abstract string AttachmentNotSaved(string error);
    public abstract string ArchiveNotSupported { get; }
    public abstract string ChangesNeedConnection { get; }
    public abstract string ChangedElsewhere { get; }
    public abstract string Reload { get; }
    public abstract string NotAllowedHere { get; }
    public abstract string Refused(CompatibilityError error);

    // Settings
    public abstract string NewItemSiteOnly { get; }

    /// <summary>The message for a change that failed.</summary>
    public string Failure(Exception error) => error switch
    {
        ApiException { Error.IsRevisionConflict: true } => ChangedElsewhere,
        ApiException api => Error(api.Error),
        SessionException { Error: SessionError.Offline } => ChangesNeedConnection,
        SessionException { Error: SessionError.WrongPassword } => WrongMasterPassword,
        SessionException => NotAllowedHere,
        CompatibilityException refused => Refused(refused.Error),
        IOException or UnauthorizedAccessException => error.Message,
        _ => SomethingWentWrong,
    };
}

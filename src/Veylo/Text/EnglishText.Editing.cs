using Veylo.Services;
using Veylo.Vault;

namespace Veylo.Text;

public sealed partial class EnglishText
{
    string Items(int count) => string.Create(Culture, $"{count:N0} {(count == 1 ? "item" : "items")}");

    public override string NewItem => "New item";
    public override string ItemTypeName(ItemKind kind) => kind switch
    {
        ItemKind.Login => "Login",
        ItemKind.Card => "Card",
        ItemKind.Identity => "Identity",
        ItemKind.Note => "Secure note",
        ItemKind.SshKey => "SSH key",
        ItemKind.BankAccount => "Bank account",
        ItemKind.DriversLicense => "Driver's license",
        ItemKind.Passport => "Passport",
        _ => "Item",
    };
    public override string NewItemOfKind(ItemKind kind) => kind == ItemKind.SshKey
        ? "New SSH key"
        : "New " + ItemTypeName(kind).ToLower(Culture);
    public override string EditItem => "Edit item";
    public override string CloneItem => "Clone item";
    public override string CloneName(string name) => $"{name} - Clone";
    public override string DefaultItemName => "Item";

    public override string Edit => "Edit";
    public override string Clone => "Clone";
    public override string Save => "Save";
    public override string Create => "Create";
    public override string Remove => "Remove";
    public override string RemoveNamed(string name) => $"Remove {name}";
    public override string Rename => "Rename";
    public override string Undo => "Undo";
    public override string Move => "Move";
    public override string Restore => "Restore";
    public override string Unarchive => "Unarchive";
    public override string ArchiveItem => "Archive";
    public override string MoveToTrash => "Move to Trash";
    public override string DeleteForever => "Delete forever";
    public override string AddToFavorites => "Add to favorites";
    public override string RemoveFromFavorites => "Remove from favorites";
    public override string OpenWebsite => "Open website";
    public override string ConnectSsh => "Connect with SSH";
    public override string NoSshClient => "No SSH client was found on this computer.";
    public override string SelectedCount(int count) => string.Create(Culture, $"{count:N0} selected");
    public override string ClearSelection => "Clear selection";
    public override string Actions => "Actions";

    public override string Name => "Name";
    public override string NamePlaceholder => "e.g. GitHub";
    public override string UsernamePlaceholder => "you@example.com";
    public override string ChooseAccount => "Choose an account…";
    public override string Generate => "Generate";
    public override string Strength => "Strength";
    public override string StrengthName(StrengthLevel level) => level switch
    {
        StrengthLevel.Weak => "Weak",
        StrengthLevel.Fair => "Fair",
        StrengthLevel.Strong => "Strong",
        StrengthLevel.VeryStrong => "Very strong",
        _ => "",
    };
    public override string TotpPlaceholder => "otpauth://… or base32 key";
    public override string InvalidTotp => "That doesn't look like a valid one-time code secret.";
    public override string Websites => "Websites";
    public override string WebsiteNumber(int number) => string.Create(Culture, $"Website {number}");
    public override string AddWebsite => "Add website";
    public override string MoveUp => "Move up";
    public override string MatchDetection => "Match detection";
    public override string MatchName(UriMatch? match) => match switch
    {
        null => "Default",
        UriMatch.Domain => "Base domain",
        UriMatch.Host => "Host",
        UriMatch.StartsWith => "Starts with",
        UriMatch.Exact => "Exact",
        UriMatch.RegularExpression => "Regular expression",
        UriMatch.Never => "Never",
        _ => "Default",
    };
    public override string SiteOnly => "Site only";
    public override string ShowHiddenValues => "Show hidden values";
    public override string Favorite => "Favorite";
    public override string Reprompt => "Ask for master password";
    public override string RepromptHelp => "Before showing or copying this item's secrets.";
    public override string OtherDetails => "Other details";
    public override string PropertyName(string key) => key switch
    {
        "cardholderName" => Label(FieldLabel.Cardholder),
        "brand" => "Brand",
        "number" => Label(FieldLabel.CardNumber),
        "expMonth" => "Expiration month",
        "expYear" => "Expiration year",
        "code" => Label(FieldLabel.SecurityCode),
        "title" => "Title",
        "email" => Label(FieldLabel.Email),
        "phone" => Label(FieldLabel.Phone),
        "company" => Label(FieldLabel.Company),
        "username" => Label(FieldLabel.Username),
        "address1" => "Address line 1",
        "address2" => "Address line 2",
        "address3" => "Address line 3",
        "city" => "City",
        "state" => "State or province",
        "postalCode" => "Postal code",
        "country" => "Country",
        "ssn" => Label(FieldLabel.NationalId),
        "privateKey" => Label(FieldLabel.PrivateKey),
        "publicKey" => Label(FieldLabel.PublicKey),
        "keyFingerprint" => Label(FieldLabel.Fingerprint),
        _ => DocumentField(key),
    };
    public override string GenerateSshKey => "Generate Ed25519 key";
    public override string ImportSshKey => "Import SSH key…";
    public override string ReplaceKey => "Replace key";
    public override string HiddenPrivateKey(string type) => $"{type} private key · hidden";
    public override string InvalidSshKey => "Choose a UTF-8, unencrypted private key smaller than 1 MB.";

    public override string CustomFields => "Custom fields";
    public override string AddField => "Add field";
    public override string CustomFieldName => "Field name";
    public override string CustomFieldValue => "Value";
    public override string CustomFieldType => "Field type";
    public override string CustomFieldTypeName(CustomFieldKind kind) => kind switch
    {
        CustomFieldKind.Hidden => "Hidden",
        CustomFieldKind.Boolean => "Yes / No",
        CustomFieldKind.Linked => "Linked",
        _ => "Text",
    };

    public override string AddFiles => "Add files…";
    public override string ReplaceFile => "Replace…";
    public override string ReplacementSelected => "Replacement selected";
    public override string AttachmentName => "File name";
    public override string ChangesAppliedOnSave => "Changes are applied when you save.";
    public override string FilesUploadAfterSave => "Files upload after the item is saved.";
    public override string FilesEncrypted => "Files are encrypted before upload. Each file can be up to 500 MB.";
    public override string FileTooLarge(string name) => $"“{name}” is larger than 500 MB.";
    public override string CouldNotReadFile(string name) => $"“{name}” couldn't be read.";
    public override string SaveAs => "Save…";
    public override string SavedFile(string name) => $"Saved “{name}”";
    public override string CouldNotSaveFile(string name) => $"“{name}” couldn't be saved.";
    public override string CanOnlyBeSaved => "Veylo opens documents and pictures only. Save this file to use it.";

    public override string NewFolder => "New folder";
    public override string NewFolderEllipsis => "New folder…";
    public override string FolderName => "Folder name";
    public override string NestHint => "Use / to nest, for example Work/Servers.";
    public override string ParentFolder => "Inside";
    public override string TopLevel => "Top level";
    public override string RenameFolder => "Rename folder";
    public override string FolderNameWithoutSlash => "The new name can't contain “/”.";
    public override string DeleteFolder => "Delete folder";
    public override string DeleteFolderTitle(string name) => $"Delete the folder “{name}”?";
    public override string DeleteFolderMessage => "Its items aren't deleted; they move out of the folder.";
    public override string DeleteFolderLevelMessage =>
        "Only this level is deleted. The folders inside it move up one level with their items. Items directly in it aren't deleted; they move out of the folder.";
    public override string NewFolderInside(string name) => $"New folder in {name}";
    public override string MoveToFolder => "Move to folder";
    public override string FolderNotInAccount => "That folder is not in their account.";

    public override string VaultDestination => "Vault";
    public override string MyVault => "My vault";
    public override string MovingIsOneWay => "Moving is one way: the organization owns the item afterwards.";
    public override string ChooseCollection => "Choose at least one collection.";
    public override string NoWritableCollections => "This organization has no collection you can add to.";
    public override string MoveToOrganization => "Move to organization…";
    public override string MoveToOrganizationTitle => "Move to organization";
    public override string ShareExplanation(int count) => count == 1
        ? "Share this item with the organization's members."
        : "Share these items with the organization's members.";
    public override string Organization => "Organization";
    public override string CollectionsCommand => "Collections…";
    public override string WhoCanSee(string organization) => $"Who in {organization} can see this item.";
    public override string LeaveOrganization => "Leave organization";
    public override string LeaveTitle(string name) => $"Leave “{name}”?";
    public override string LeaveMessage =>
        "Its items leave this computer. An admin has to invite you again to get them back.";

    public override string DiscardTitle => "Discard your changes?";
    public override string DiscardMessage => "What you've typed here isn't saved yet.";
    public override string DiscardChanges => "Discard changes";
    public override string KeepEditing => "Keep editing";
    public override string TrashTitle(int count) => $"Move {Items(count)} to Trash?";
    public override string TrashMessage => "You can restore them from Trash later.";
    public override string DeleteTitle(int count) => $"Delete {Items(count)} forever?";
    public override string CantUndo => "This can't be undone.";

    public override string ItemCreated => "Item created";
    public override string ItemSaved => "Item saved";
    public override string MovedItems(int count) => $"Moved {Items(count)}";
    public override string SharedItems(int count, string organization) => $"Moved {Items(count)} to {organization}";
    public override string MovedToTrash(int count) => $"Moved {Items(count)} to Trash";
    public override string RestoredItems(int count) => $"Restored {Items(count)}";
    public override string DeletedItems(int count) => $"Deleted {Items(count)} permanently";
    public override string ArchivedItems(int count) => $"Archived {Items(count)}";
    public override string UnarchivedItems(int count) => $"Moved {Items(count)} out of the archive";
    public override string AddedToFavorites => "Added to favorites";
    public override string RemovedFromFavorites => "Removed from favorites";
    public override string FolderCreated => "Folder created";
    public override string FolderRenamed => "Folder renamed";
    public override string FolderDeleted => "Folder deleted";
    public override string CollectionsUpdated => "Collections updated";
    public override string LeftOrganization(string name) => $"Left “{name}”";

    public override string SomeNotChanged(int count, string error) => $"{Items(count)} couldn't be changed: {error}";
    public override string AttachmentNotSaved(string error) =>
        $"The item was saved, but an attachment wasn't: {error}";
    public override string ArchiveNotSupported => "This server doesn't support archiving yet.";
    public override string ChangesNeedConnection => "You're offline — changes need a connection to your server.";
    public override string ChangedElsewhere =>
        "This item was changed somewhere else. Reload the vault, then make your change again.";
    public override string Reload => "Reload";
    public override string NotAllowedHere => "You can't change this here.";
    public override string Refused(CompatibilityError error) => error switch
    {
        CompatibilityError.UnsupportedType =>
            "This item type is not supported yet. Use an updated Bitwarden client to make changes.",
        CompatibilityError.UnavailableFields =>
            "Veylo can't read all of this item's fields, so it won't change it.",
        CompatibilityError.LegacyAttachment =>
            "This item has an old-style attachment; move it from the web vault.",
        CompatibilityError.ProtectedRestriction =>
            "This has a restriction Veylo can't keep. Change it in the web vault.",
    };

    public override string NewItemSiteOnly => "For a new login, save only the site of its website";
}

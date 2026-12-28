using Veylo.Vault;

namespace Veylo.Text;

public sealed partial class EnglishText
{
    public override string CodeImportTitle => "Import from Google Authenticator";
    public override string CodeImportSteps =>
        "On your phone, open Google Authenticator and choose Transfer accounts, then Export accounts. It shows one or more QR codes.";
    public override string CodeImportPictures =>
        "Get a picture of each QR code onto this computer, then scan it here. Each one holds the keys to your codes: don't send it through a chat.";
    public override string FromImageFiles => "From image files";
    public override string ExportCodesRead(int read, int expected) => $"QR codes read: {read} of {expected}";
    public override string ExportCodesMissing => "Scan the other QR codes of this export, or continue with the accounts read so far.";
    public override string DamagedExportCode => "That export code is damaged. Take the picture again.";
    public override string ExportCodeReadAlready => "That QR code was already read. Show the next one.";
    public override string NotAnExportCode =>
        "That QR code isn't a Google Authenticator export. To add one site's own code, edit its login.";
    public override string CodeImportChoose => "Choose where each code goes. A login that already has codes is never changed.";
    public override string CodeGoesTo(string name) => $"Where the codes of {name} go";
    public override string AsNewLogin => "New login";
    public override string DoNotImport => "Don't import";
    public override string CodesAlreadyHeld(int count) =>
        count == 1 ? "1 account is already in your vault." : $"{count} accounts are already in your vault.";
    public override string NoCodesToImport => "There's nothing new to import.";
    public override string UnsupportedCode(UnsupportedAccount account) => account.CounterBased
        ? $"{account.Title}: codes that follow a counter are not supported"
        : $"{account.Title}: this kind of code is not supported";
    public override string CodeTargetsChanged => "A login you chose was changed meanwhile. Check the list, then import again.";
    public override string ImportCodes(int count) => count == 1 ? "Import 1 account" : $"Import {count} accounts";
    public override string ImportedCodes(int attached, int created) =>
        $"Added to existing logins: {attached}. New logins: {created}.";
    public override string DeleteCodePictures =>
        "Sign in once with a code from Veylo before you remove an account from Google Authenticator. Then delete the pictures of the QR codes.";
}

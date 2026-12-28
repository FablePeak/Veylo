using System.Globalization;
using Veylo.Vault;

namespace Veylo.Text;

/// <summary>
/// Every text the app shows. A language is a sealed subclass, so a missing text is a compile error.
/// Not translated: names and values stored in the vault, and messages the server sends.
/// </summary>
public abstract partial class AppText
{
    /// <summary>For dates and numbers on screen. Data on the wire and on disk stays invariant.</summary>
    public abstract CultureInfo Culture { get; }

    public string AppName => "Veylo";

    // General
    public abstract string Cancel { get; }
    public abstract string Done { get; }
    public abstract string Back { get; }
    public abstract string Continue { get; }
    public abstract string Close { get; }
    public abstract string Working { get; }
    public abstract string Settings { get; }
    public abstract string Lock { get; }
    public abstract string LockAll { get; }
    public abstract string LogOut { get; }
    public abstract string AddAccount { get; }
    public abstract string Reveal { get; }
    public abstract string Hide { get; }
    public abstract string Copy { get; }
    public abstract string Open { get; }
    public abstract string RevealNamed(string name);
    public abstract string HideNamed(string name);
    public abstract string CopyNamed(string name);
    public abstract string OpenNamed(string name);
    public abstract string Copied(string name);

    // Signing in
    public abstract string WelcomeBack { get; }
    public abstract string SignInSubtitle { get; }

    /// <summary>Under the name on the sign-in and unlock pages. Only a hash of the password is ever sent.</summary>
    public abstract string PasswordStaysHere { get; }
    public abstract string TwoStepTitle { get; }
    public abstract string TwoStepSubtitle { get; }
    public abstract string VerifyDeviceTitle { get; }
    public abstract string VerifyDeviceSubtitle(string email);
    public abstract string SsoPasswordTitle { get; }
    public abstract string SsoPasswordSubtitle(string email);
    public abstract string Server { get; }
    public string BitwardenUs => "Bitwarden";
    public string BitwardenEu => "Bitwarden EU";
    public abstract string SelfHosted { get; }
    public abstract string ServerUrl { get; }
    public abstract string EnterServerAddress { get; }
    public abstract string CheckingServer { get; }
    public abstract string Reachable(string server);
    public abstract string CantReachServer { get; }
    public abstract string CustomEnvironment { get; }
    public abstract string CustomEnvironmentHelp { get; }
    public abstract string WebVaultUrl { get; }
    public string ApiUrl => "API";
    public abstract string IdentityUrl { get; }
    public abstract string IconsUrl { get; }
    public abstract string NotificationsUrl { get; }
    public abstract string ClearAll { get; }
    public abstract string InvalidUrl(string url);
    public abstract string PlainHttpNotAllowed { get; }
    public abstract string EnterValidServer { get; }
    public abstract string EnterEmailFirst { get; }
    public abstract string EnterMasterPassword { get; }
    public abstract string EnterCode { get; }
    public abstract string EnterPin { get; }
    public abstract string Email { get; }
    public abstract string MasterPassword { get; }
    public abstract string ForgotPassword { get; }
    public abstract string HintTitle { get; }
    public abstract string HintExplanation { get; }
    public abstract string SendHint { get; }
    public abstract string HintSent { get; }
    public abstract string LogIn { get; }
    public abstract string Verify { get; }
    public abstract string VerificationCode { get; }
    public abstract string ResendCode { get; }
    public abstract string Or { get; }
    public abstract string LogInWithSso { get; }
    public abstract string SsoIdentifier { get; }
    public abstract string SsoIdentifierHelp { get; }
    public abstract string SsoLinkNotice { get; }
    public abstract string SsoWaiting { get; }
    public abstract string LogInWithDevice { get; }
    public abstract string ApproveOnDevice { get; }
    public abstract string CheckPhrase { get; }
    public abstract string SignInNotApproved { get; }
    public abstract string DeviceNotKnown { get; }

    // Unlocking
    public abstract string LockedTitle { get; }
    public abstract string Account { get; }
    public abstract string Unlock { get; }
    public abstract string WrongMasterPassword { get; }
    public abstract string LogOutQuestion(string email);
    public abstract string LogOutExplanation { get; }

    // Errors
    public abstract string WrongEmailOrPassword { get; }

    public abstract string WrongCode { get; }
    public abstract string CheckEmailPasswordAndRegion { get; }
    public abstract string CaptchaRequired { get; }
    public abstract string ServerError(int status);
    public abstract string ServerErrorWithMessage(int status, string message);
    public abstract string CouldNotReachServer { get; }
    public abstract string InvalidServerAddress { get; }
    public abstract string InsecureServerAddress { get; }
    public abstract string TwoStepRequired { get; }
    public abstract string NewDeviceRequired { get; }
    public abstract string EncryptionKeysNotVerified { get; }
    public abstract string NewerEncryption { get; }
    public abstract string UnsupportedKdf(int kdf);
    public abstract string MissingUserKey { get; }
    public abstract string UnexpectedResponse(int status);
    public abstract string SsoRejected(string? reason);
    public abstract string SsoStateMismatch { get; }
    public abstract string NoMasterPassword { get; }
    public abstract string CouldNotDecrypt { get; }
    public abstract string UnsafeKeySettings { get; }
    public abstract string SomethingWentWrong { get; }

    // Vault
    public abstract string SearchVault { get; }
    public abstract string AllVaults { get; }
    public abstract string AllItems { get; }
    public abstract string Favorites { get; }
    public abstract string Logins { get; }
    public abstract string Cards { get; }
    public abstract string Identities { get; }
    public abstract string SecureNotes { get; }
    public abstract string SshKeys { get; }
    public abstract string BankAccounts { get; }
    public abstract string DriversLicenses { get; }
    public abstract string Passports { get; }
    public abstract string Folders { get; }
    public abstract string NoFolder { get; }
    public abstract string Collections { get; }
    public abstract string Archive { get; }
    public abstract string Trash { get; }
    public abstract string Sidebar { get; }
    public abstract string ItemList { get; }
    public abstract string ColumnName { get; }
    public abstract string ColumnUserName { get; }
    public abstract string ColumnWebsite { get; }
    public abstract string ColumnFolder { get; }
    public abstract string ColumnChanged { get; }
    public abstract string ItemCount(int shown, int total);
    public abstract string HiddenItems(int count);
    public abstract string SyncNow { get; }
    public abstract string Syncing { get; }
    public abstract string Offline { get; }
    public abstract string SessionExpired { get; }
    public abstract string SyncFailed { get; }
    public abstract string LastSynced(string when);

    // Item detail
    public abstract string NothingSelected { get; }
    public abstract string NothingSelectedHint { get; }
    public abstract string ItemDetails { get; }
    public abstract string Notes { get; }
    public abstract string Attachments { get; }
    public abstract string Passkey { get; }
    public abstract string OneTimeCode { get; }
    public abstract string SecondsLeft(int seconds);
    public abstract string Updated(string when);
    public abstract string Created(string when);
    public abstract string Deleted(string when);
    public abstract string Archived(string when);
    public abstract string Yes { get; }
    public abstract string No { get; }

    // Settings
    public abstract string General { get; }
    public abstract string Appearance { get; }
    public abstract string WebsitesAndLogins { get; }
    public abstract string StartAndBackground { get; }
    public abstract string Locking { get; }
    public abstract string CopiesAndCapture { get; }
    public abstract string SameAsSecurity(string time);
    public abstract string Language { get; }
    public abstract string SystemLanguage { get; }
    public string EnglishLanguage => "English";
    public string VietnameseLanguage => "Tiếng Việt";
    public abstract string ShowWebsiteIcons { get; }
    public abstract string WebsiteIconsHelp { get; }

    public abstract string Label(FieldLabel label);

    /// <summary>The label of a property of a bank account, licence or passport, by its JSON name.</summary>
    public abstract string DocumentField(string key);

    /// <summary>A custom field keeps the name the user gave it.</summary>
    public string Field(FieldName name) => name switch
    {
        FieldName.Known known => Label(known.Label),
        FieldName.Property property => DocumentField(property.Key),
        FieldName.Custom custom => custom.Text,
    };

    /// <summary>The message for a failed request. Server messages are shown as sent.</summary>
    public string Error(ApiError error) => error switch
    {
        ApiError.InvalidServerUrl => InvalidServerAddress,
        ApiError.InsecureServerUrl => InsecureServerAddress,
        ApiError.Http { Certificate: { } problem } => problem == CertificateProblem.OtherServer ? CertificateForOther : CertificateNotTrusted,
        ApiError.Http http => HttpError(http.Status, http.Message?.Trim() ?? ""),
        ApiError.TwoFactorRequired => TwoStepRequired,
        ApiError.NewDeviceVerificationRequired => NewDeviceRequired,
        ApiError.CaptchaRequired => CaptchaRequired,
        ApiError.AccountVerificationFailed => EncryptionKeysNotVerified,
        ApiError.InvalidClientVersion => NewerEncryption,
        ApiError.UnsupportedKdf kdf => UnsupportedKdf(kdf.Kdf),
        ApiError.MissingUserKey => MissingUserKey,
        ApiError.UnexpectedResponse response => UnexpectedResponse(response.Status),
        ApiError.SsoRejected rejected => SsoRejected(rejected.Reason),
        ApiError.SsoStateMismatch => SsoStateMismatch,
        ApiError.NoMasterPassword => NoMasterPassword,
        ApiError.WrongMasterPassword => WrongMasterPassword,
        ApiError.Crypto => CouldNotDecrypt,
    };

    string HttpError(int status, string message) => (status, message.Length) switch
    {
        (-1, 0) => CouldNotReachServer,
        (-1, _) => message,
        (_, 0) => ServerError(status),
        _ => ServerErrorWithMessage(status, message),
    };
}

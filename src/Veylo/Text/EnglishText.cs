using System.Globalization;
using Veylo.Vault;

namespace Veylo.Text;

public sealed partial class EnglishText : AppText
{
    public override CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("en-US");

    public override string Cancel => "Cancel";
    public override string Done => "Done";
    public override string Back => "Back";
    public override string Continue => "Continue";
    public override string Close => "Close";
    public override string Working => "Working";
    public override string Settings => "Settings";
    public override string Lock => "Lock";
    public override string LockAll => "Lock all";
    public override string LogOut => "Log out";
    public override string AddAccount => "Add account";
    public override string Reveal => "Reveal";
    public override string Hide => "Hide";
    public override string Copy => "Copy";
    public override string Open => "Open";
    public override string RevealNamed(string name) => $"Reveal {name}";
    public override string HideNamed(string name) => $"Hide {name}";
    public override string CopyNamed(string name) => $"Copy {name}";
    public override string OpenNamed(string name) => $"Open {name}";
    public override string Copied(string name) => $"Copied: {name}";

    public override string WelcomeBack => "Welcome back";
    public override string SignInSubtitle => "Sign in to your Bitwarden or Vaultwarden vault.";
    public override string PasswordStaysHere => "Your master password never leaves this computer.";
    public override string TwoStepTitle => "Two-step verification";
    public override string TwoStepSubtitle => "Enter the 6-digit code from your authenticator app.";
    public override string VerifyDeviceTitle => "Verify this device";
    public override string VerifyDeviceSubtitle(string email) => $"Bitwarden emailed a verification code to {email}.";
    public override string SsoPasswordTitle => "Unlock your vault";
    public override string SsoPasswordSubtitle(string email) =>
        $"Signed in as {email}. Your master password decrypts the vault on this computer.";
    public override string Server => "Server";
    public override string SelfHosted => "Self-hosted";
    public override string ServerUrl => "Server URL";
    public override string EnterServerAddress => "Enter your server address";
    public override string CheckingServer => "Checking server…";
    public override string Reachable(string server) => $"{server} · reachable";
    public override string CantReachServer => "Can't reach this server";
    public override string CustomEnvironment => "Custom environment";
    public override string CustomEnvironmentHelp =>
        "Only if your services live on different URLs. Leave a field empty to use the server URL.";
    public override string WebVaultUrl => "Web vault";
    public override string IdentityUrl => "Identity";
    public override string IconsUrl => "Icons";
    public override string NotificationsUrl => "Notifications";
    public override string ClearAll => "Clear all";
    public override string InvalidUrl(string url) => $"“{url}” isn't a valid URL.";
    public override string PlainHttpNotAllowed =>
        "Use https:// for servers on the internet. http:// is only allowed on your local network.";
    public override string EnterValidServer => "Enter a valid server URL.";
    public override string EnterEmailFirst => "Enter your email address first.";
    public override string EnterMasterPassword => "Enter your master password.";
    public override string EnterCode => "Enter the verification code.";
    public override string EnterPin => "Enter your PIN.";
    public override string Email => "Email";
    public override string MasterPassword => "Master password";
    public override string ForgotPassword => "Forgot password?";
    public override string HintTitle => "Master password hint";
    public override string HintExplanation =>
        "Your master password can't be recovered — not even by the server. If you set a hint, we can email it to you.";
    public override string SendHint => "Send hint";
    public override string HintSent => "If this account has a hint, it's on its way to your inbox.";
    public override string LogIn => "Log in";
    public override string Verify => "Verify";
    public override string VerificationCode => "Verification code";
    public override string ResendCode => "Resend code";
    public override string Or => "or";
    public override string LogInWithSso => "Log in with single sign-on";
    public override string SsoIdentifier => "SSO identifier";
    public override string SsoIdentifierHelp => "Your organization's SSO identifier. On Vaultwarden any value works.";
    public override string SsoLinkNotice =>
        "While you sign in, Veylo takes over bitwarden:// links, and gives them back afterwards.";
    public override string SsoWaiting => "Finish signing in in your browser.";
    public override string LogInWithDevice => "Log in with another device";
    public override string ApproveOnDevice => "Approve the sign-in on a device where you're signed in";
    public override string CheckPhrase => "Make sure it shows this phrase:";
    public override string SignInNotApproved => "The sign-in wasn't approved.";
    public override string DeviceNotKnown =>
        "No request was sent: this account hasn't logged in on this computer yet. Check the email and the server, then log in with your master password once first.";

    public override string LockedTitle => "Veylo is locked";
    public override string Account => "Account";
    public override string Unlock => "Unlock";
    public override string WrongMasterPassword => "Wrong master password.";
    public override string LogOutQuestion(string email) => $"Log out of {email}?";
    public override string LogOutExplanation => "The saved vault and sign-in on this computer are removed.";

    public override string WrongEmailOrPassword => "Wrong email or master password.";

    public override string WrongCode => "Wrong verification code. Check it and try again.";
    public override string CheckEmailPasswordAndRegion =>
        "Check your email, master password, and server. For Bitwarden, choose the same region as your web vault (bitwarden.com or bitwarden.eu).";
    public override string CaptchaRequired =>
        "Bitwarden asked for a captcha. Log in once at vault.bitwarden.com from this network, then try again.";
    public override string ServerError(int status) => $"Server error ({status}).";
    public override string ServerErrorWithMessage(int status, string message) => $"Server error ({status}): {message}";
    public override string CouldNotReachServer => "Couldn't reach the server.";
    public override string InvalidServerAddress => "The server address isn't valid. Check it and try again.";
    public override string InsecureServerAddress => PlainHttpNotAllowed;
    public override string TwoStepRequired => "This account needs a two-step login code.";
    public override string NewDeviceRequired =>
        "The server emailed a code to verify this device. Enter it to continue.";
    public override string EncryptionKeysNotVerified =>
        "Veylo couldn’t verify this account’s encryption keys. Try signing in again or use the Bitwarden web vault.";
    public override string NewerEncryption =>
        "This account uses newer encryption. Update Veylo or use the Bitwarden web vault.";
    public override string UnsupportedKdf(int kdf) =>
        $"The server uses a key-derivation setting Veylo doesn't support ({kdf}).";
    public override string MissingUserKey => "The server didn't send this account's encryption key.";
    public override string UnexpectedResponse(int status) => $"The server sent an unexpected answer ({status}).";
    public override string SsoRejected(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? "Single sign-on was refused." : $"Single sign-on was refused: {reason}";
    public override string SsoStateMismatch => "The single sign-on answer didn't match this request. Try again.";
    public override string NoMasterPassword => "This account has no master password, which Veylo needs.";
    public override string CouldNotDecrypt => "Couldn't decrypt data from the server.";
    public override string UnsafeKeySettings => "The server sent unsafe key-derivation settings. Login was stopped.";
    public override string SomethingWentWrong => "Something went wrong.";

    public override string SearchVault => "Search vault";
    public override string AllVaults => "All vaults";
    public override string AllItems => "All items";
    public override string Favorites => "Favorites";
    public override string Logins => "Logins";
    public override string Cards => "Cards";
    public override string Identities => "Identities";
    public override string SecureNotes => "Secure notes";
    public override string SshKeys => "SSH keys";
    public override string BankAccounts => "Bank accounts";
    public override string DriversLicenses => "Driver's licenses";
    public override string Passports => "Passports";
    public override string Folders => "Folders";
    public override string NoFolder => "No folder";
    public override string Collections => "Collections";
    public override string Archive => "Archive";
    public override string Trash => "Trash";
    public override string Sidebar => "Filters";
    public override string ItemList => "Items";
    public override string ColumnName => "Name";
    public override string ColumnUserName => "User name";
    public override string ColumnWebsite => "Website";
    public override string ColumnFolder => "Folder";
    public override string ColumnChanged => "Changed";
    public override string ItemCount(int shown, int total) =>
        string.Create(Culture, $"{shown:N0} of {total:N0} {(total == 1 ? "item" : "items")}");
    public override string HiddenItems(int count) =>
        string.Create(Culture, $"{count:N0} {(count == 1 ? "item" : "items")} can't be shown");
    public override string SyncNow => "Sync now";
    public override string Syncing => "Syncing…";
    public override string Offline => "Offline — showing the saved copy";
    public override string SessionExpired => "Your session expired. Log out and log in again.";
    public override string SyncFailed => "Couldn't sync";
    public override string LastSynced(string when) => $"Synced {when}";

    public override string NothingSelected => "Select an item";
    public override string NothingSelectedHint => "Its details show here. Click a value to copy it.";
    public override string ItemDetails => "Item details";
    public override string Notes => "Notes";
    public override string Attachments => "Attachments";
    public override string Passkey => "Passkey";
    public override string OneTimeCode => "One-time code";
    public override string SecondsLeft(int seconds) => seconds == 1 ? "1 second left" : $"{seconds} seconds left";
    public override string Updated(string when) => $"Updated {when}";
    public override string Created(string when) => $"Created {when}";
    public override string Deleted(string when) => $"Deleted {when}";
    public override string Archived(string when) => $"Archived {when}";
    public override string Yes => "Yes";
    public override string No => "No";

    public override string General => "General";
    public override string Appearance => "Appearance";
    public override string WebsitesAndLogins => "Websites and logins";
    public override string StartAndBackground => "Start and background";
    public override string Locking => "Locking";
    public override string CopiesAndCapture => "Copies and screen capture";
    public override string SameAsSecurity(string time) => $"As in Security: {time}";
    public override string Language => "Language";
    public override string SystemLanguage => "System";
    public override string ShowWebsiteIcons => "Show website icons";
    public override string WebsiteIconsHelp =>
        "Icons come from your account's server, which then learns which websites are in your vault.";

    public override string Label(FieldLabel label) => label switch
    {
        FieldLabel.Name => "Name",
        FieldLabel.CardNumber => "Card number",
        FieldLabel.Cardholder => "Cardholder",
        FieldLabel.Expires => "Expires",
        FieldLabel.SecurityCode => "Security code",
        FieldLabel.Email => "Email",
        FieldLabel.Phone => "Phone",
        FieldLabel.Company => "Company",
        FieldLabel.Username => "User name",
        FieldLabel.Address => "Address",
        FieldLabel.NationalId => "National ID",
        FieldLabel.PassportNumber => "Passport number",
        FieldLabel.LicenseNumber => "License number",
        FieldLabel.PublicKey => "Public key",
        FieldLabel.Fingerprint => "Fingerprint",
        FieldLabel.PrivateKey => "Private key",
        FieldLabel.Password => "Password",
        FieldLabel.AuthenticatorKey => "Authenticator key",
        FieldLabel.Website => "Website",
        FieldLabel.Notes => "Notes",
        FieldLabel.CustomField => "Custom field",
        _ => throw new ArgumentOutOfRangeException(nameof(label)),
    };

    public override string DocumentField(string key) => key switch
    {
        "bankName" => "Bank name",
        "nameOnAccount" => "Name on account",
        "accountType" => "Account type",
        "accountNumber" => "Account number",
        "routingNumber" => "Routing number",
        "branchNumber" => "Branch number",
        "pin" => "PIN",
        "swiftCode" => "SWIFT code",
        "iban" => "IBAN",
        "bankContactPhone" => "Bank phone",
        "firstName" => "First name",
        "middleName" => "Middle name",
        "lastName" => "Last name",
        "dateOfBirth" => "Date of birth",
        "licenseNumber" => "License number",
        "issuingCountry" => "Issuing country",
        "issuingState" => "Issuing state",
        "issueDate" => "Issue date",
        "issuingAuthority" => "Issuing authority",
        "expirationDate" => "Expiration date",
        "licenseClass" => "License class",
        "surname" => "Surname",
        "givenName" => "Given name",
        "sex" => "Sex",
        "birthPlace" => "Place of birth",
        "nationality" => "Nationality",
        "passportNumber" => "Passport number",
        "passportType" => "Passport type",
        "nationalIdentificationNumber" => "National ID number",
        _ => key,
    };
}

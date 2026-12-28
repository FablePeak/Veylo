using Veylo.State;
using Veylo.Vault;

namespace Veylo.Text;

public abstract partial class AppText
{
    public abstract string ManageAccount { get; }
    public abstract string ManageAccountNamed(string email);
    public abstract string UnlockToManage { get; }
    public abstract string AccountTitle { get; }
    public abstract string EmergencyAccess { get; }
    public abstract string SharedSites { get; }
    public abstract string EventLog { get; }
    public abstract string Loading { get; }

    public abstract string Fingerprint { get; }
    public abstract string FingerprintHelp { get; }
    public abstract string FingerprintNotReady { get; }
    public abstract string TwoStepLogin { get; }
    public abstract string TwoStepHelp { get; }
    public abstract string TwoStepWebOnly { get; }
    public abstract string TwoStepMethod(int provider);
    public abstract string On { get; }
    public abstract string TurnOff { get; }
    public abstract string TurnOffNamed(string name);
    public abstract string SetUp { get; }
    public abstract string SetUpNamed(string name);
    public abstract string Change { get; }
    public abstract string ManageInWebVault { get; }
    public abstract string ManageInWebVaultNamed(string name);
    public abstract string OpenWebVault { get; }
    public abstract string RecoveryCode { get; }
    public abstract string NoRecoveryCode { get; }
    public abstract string ShowEllipsis { get; }
    public abstract string RecoveryCodeHelp { get; }
    public abstract string TurnOffMessage(string method, string email);
    public abstract string AuthenticatorHelp { get; }
    public abstract string KeyReplaced { get; }
    public abstract string SetupKey { get; }
    public abstract string SendCode { get; }
    public abstract string CodeSentTo(string email);

    public abstract string MasterPasswordAndKeys { get; }
    public abstract string PasswordChangeHelp { get; }
    public abstract string ChangeMasterPassword { get; }
    public abstract string KeySettings { get; }
    public abstract string ChangeKeySettings { get; }
    public abstract string ChangePasswordWarning(string email);
    public abstract string ChangeKdfWarning(string email);
    public abstract string CurrentMasterPassword { get; }
    public abstract string NewMasterPassword { get; }
    public abstract string NewMasterPasswordAgain { get; }
    public abstract string HintLabel { get; }
    public abstract string HintOptional { get; }
    public abstract string PasswordMismatch { get; }
    public abstract string PasswordUnchanged { get; }
    public abstract string PasswordMinimum(int length);
    public abstract string KdfAlgorithm { get; }
    public abstract string KdfIterations { get; }
    public abstract string KdfMemory { get; }
    public abstract string KdfParallelism { get; }
    public abstract string SecurityNotice(SecurityNotice notice);

    public abstract string Devices { get; }
    public abstract string DevicesHelp { get; }
    public abstract string CurrentSession { get; }
    public abstract string ShowAllCount(int count);
    public abstract string DeviceKind(int type);
    public abstract string FirstLogin(string date);
    public abstract string LastActive(string date);
    public abstract string SignOutEverywhere { get; }
    public abstract string SignOutEverywhereMessage(string email);

    public abstract string EmergencyHelp { get; }
    public abstract string TrustedContacts { get; }
    public abstract string NoTrustedContacts { get; }
    public abstract string VaultsThatTrustYou { get; }
    public abstract string NoGrantors { get; }
    public abstract string AddContact { get; }
    public abstract string AcceptInvitation { get; }
    public abstract string ContactSummary(bool takeover, int days, EmergencyStatus status);
    public abstract string ContactStatus(EmergencyStatus status);
    public abstract string Resend { get; }
    public abstract string ResendTo(string email);
    public abstract string InvitationSent { get; }
    public abstract string ConfirmEllipsis { get; }
    public abstract string ConfirmContactNamed(string email);
    public abstract string ConfirmContactTitle { get; }
    public abstract string CompareContactPhrase(string email);
    public abstract string PhraseMatches { get; }
    public abstract string CouldNotGetKey { get; }
    public abstract string Approve { get; }
    public abstract string ApproveNamed(string email);
    public abstract string ApproveAccess { get; }
    public abstract string ApproveAccessMessage(string name, bool takeover);
    public abstract string Reject { get; }
    public abstract string RejectNamed(string email);
    public abstract string RevokeAccess { get; }
    public abstract string RevokeAccessMessage(string name);
    public abstract string ReplacesSetup(string method, string email);
    public abstract string RejectAccess { get; }
    public abstract string RejectAccessMessage(string name);
    public abstract string Revoke { get; }
    public abstract string RevokeNamed(string email);
    public abstract string RemoveContact { get; }
    public abstract string RemoveContactMessage(string name);
    public abstract string RequestAccess { get; }
    public abstract string RequestAccessTo(string email);
    public abstract string RequestAccessMessage(string name, int days);
    public abstract string WaitingForAccess { get; }
    public abstract string WaitingForConfirmation { get; }
    public abstract string ViewVault { get; }
    public abstract string ViewVaultOf(string email);
    public abstract string VaultOf(string email);
    public abstract string TheirVaultHelp { get; }
    public abstract string TakeOverEllipsis { get; }
    public abstract string TakeOverNamed(string email);
    public abstract string TakeOverWarning(string email);
    public abstract string SetNewPassword { get; }
    public abstract string PasswordSetFor(string email);
    public abstract string Access { get; }
    public abstract string ViewAccess { get; }
    public abstract string TakeoverAccess { get; }
    public abstract string ViewAccessHelp { get; }
    public abstract string TakeoverHelp { get; }
    public abstract string WaitTime { get; }
    public abstract string Invite { get; }
    public abstract string PasteInviteLink { get; }
    public abstract string InvitationLink { get; }
    public abstract string InviteLinkInvalid { get; }
    public abstract string Accept { get; }

    public abstract string SharedSitesHelp { get; }
    public abstract string YourGroups { get; }
    public abstract string NoGroups { get; }
    public abstract string NewGroup { get; }
    public abstract string EditGroup { get; }
    public abstract string GroupSites { get; }
    public abstract string AddGroup { get; }
    public abstract string UpdateGroup { get; }
    public abstract string EditNamed(string name);
    public abstract string NotASite { get; }
    public abstract string GroupNeedsTwo { get; }
    public abstract string RemoveGroup { get; }
    public abstract string RemoveGroupMessage(string sites);
    public abstract string BuiltInGroups { get; }
    public abstract string TurnAllOn { get; }
    public abstract string RulesSaved { get; }
    public abstract string RulesSavedNotSynced { get; }

    public abstract string NoOrganizations { get; }
    public abstract string ChooseOrganization { get; }
    public abstract string Period { get; }
    public abstract string LastDays(int days);
    public abstract string NoEvents { get; }
    public abstract string ShowingFirst(int shown, int total);
    public abstract string EventLogNotAllowed { get; }
    public abstract string EventName(int type);

    public abstract string SignInRequestTitle { get; }
    public abstract string SignInRequestFrom(string device, string address, string email);
    public abstract string CompareRequestPhrase { get; }
    public abstract string SignInAsked(string time);
    public abstract string ApproveWarning { get; }
    public abstract string Deny { get; }
    public abstract string Ignore { get; }
    public abstract string AnswerFailed { get; }

    public abstract string TrustedCertificates { get; }
    public abstract string CertificatesHelp { get; }
    public abstract string AddCertificate { get; }
    public abstract string NotACertificate { get; }
    public abstract string CertificateKnown { get; }
    public abstract string CertificateNotTrusted { get; }
    public abstract string CertificateForOther { get; }
    public abstract string RemoveCertificateMessage(string subject);
    public abstract string ExtraHeaders { get; }
    public abstract string HeadersFor(string email);
    public abstract string EditHeadersFor(string email);
    public abstract string HeadersHelp { get; }
    public abstract string HeaderName { get; }
    public abstract string HeaderValue { get; }
    public abstract string AddHeader { get; }
    public abstract string InvalidHeader { get; }
    public abstract string RemoveHeaderMessage(string name);
    public abstract string HeadersNotSent(string host);
    public abstract string SecretStoreFailed { get; }
}

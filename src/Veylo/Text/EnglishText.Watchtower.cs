using Veylo.Vault;

namespace Veylo.Text;

public sealed partial class EnglishText
{
    public override string Watchtower => "Watchtower";
    public override string WatchtowerScore => "score";
    public override string NeedAttention(int problems, int logins) => $"{problems} of {logins} logins need attention.";
    public override string CheckForBreaches => "Check for breaches";
    public override string CheckAgain => "Check again";
    public override string CheckingBreaches => "Checking…";
    public override string BreachesCheckedAt(string when) => $"Checked {when}";
    public override string BreachPrivacy => "Sends only the first 5 characters of each password's SHA-1 hash to Have I Been Pwned. Passwords never leave this computer.";
    public override string BreachesUnavailable => "The breach check is not available with sample data.";
    public override string BreachCheckFailed => "Couldn't reach Have I Been Pwned. Try again later.";

    public override string IssueTitle(WatchtowerIssue issue) => issue switch
    {
        WatchtowerIssue.Breached => "Exposed in data breaches",
        WatchtowerIssue.Reused => "Reused passwords",
        WatchtowerIssue.Weak => "Weak passwords",
        WatchtowerIssue.Insecure => "Unsecured websites",
        WatchtowerIssue.TwoFactor => "Two-step login available",
        WatchtowerIssue.CardExpiring => "Cards expiring",
        WatchtowerIssue.Duplicate => "Duplicate logins",
        WatchtowerIssue.OldPassword => "Passwords not changed in years",
        _ => "",
    };
    public override string IssueAdvice(WatchtowerIssue issue) => issue switch
    {
        WatchtowerIssue.Breached => "These passwords appear in known breaches. Change them on each site.",
        WatchtowerIssue.Reused => "One leak exposes every site that shares a password. In each group, keep one and give the others new passwords.",
        WatchtowerIssue.Weak => "Short or simple passwords are easy to guess. Generate a longer one.",
        WatchtowerIssue.Insecure => "These sites are saved with http://, so the password travels unencrypted.",
        WatchtowerIssue.TwoFactor => "These sites offer one-time codes. Turn two-step login on there, then save the code here.",
        WatchtowerIssue.CardExpiring => "Expired, or expiring in the next two months. Put the new card's dates in once it arrives.",
        WatchtowerIssue.Duplicate => "The same username for the same site, saved more than once. Keep the right one and move the rest to Trash.",
        WatchtowerIssue.OldPassword => "Unchanged for three years or more. A strong, unique one can stay; change it for accounts that matter.",
        _ => "",
    };
    public override string PasswordFinding(WatchtowerIssue issue) => issue switch
    {
        WatchtowerIssue.Breached => "Password found in a data breach",
        WatchtowerIssue.Reused => "Password used on other items too",
        WatchtowerIssue.Weak => "Weak password",
        WatchtowerIssue.Insecure => "Saved for an http:// site, sent unencrypted",
        _ => "",
    };
    public override string ShowInWatchtower => "Show in Watchtower";

    public override string NoReusedLeft => "No reused passwords left. Put the new ones on each site below.";
    public override string FinishOnEachSite => "Finish on each site";
    public override string FinishOnEachSiteHint => "Saved here with a new password. Change it on the site too, then mark it done.";
    public override string SharingGroup(int count) => $"{count} logins share a password";
    public override string PickTheOneToKeep => "Pick the one to keep";
    public override string ChangeTheOthers(int count) => $"Change the other {count}";
    public override string SelectLogins => "Select";
    public override string MoveSelectedToTrash(int count) => $"Move {count} to Trash…";
    public override string KeepThisOne => "Keep this one";
    public override string Keeping => "Keeping";
    public override string ChangeToNewPassword => "New password";
    public override string CopyUsername => "Copy user name";
    public override string ShowAllGroups(int count) => $"Show all {count} groups";
    public override string ShowAllIssues => "Show all";

    public override string HowToTurnOn => "How to turn on";
    public override string AddCode => "Add code";
    public override string UpdateCard => "Update card";
    public override string ChangeOnSite => "Change on site";
    public override string ChangePasswordHere => "Change password";
    public override string ShowItem => "Show item";
    public override string SeenTimes(int count) => $"Seen {count:N0} times";
    public override string CardExpired(string date) => $"Expired {date}";
    public override string CardExpires(string date) => $"Expires {date}";
    public override string PasswordSet(string date) => $"set {date}";
    public override string EditedOn(string date) => $"edited {date}";
    public override string ArchivedMark => "Archived";
    public override string LookingGood => "Looking good";
    public override string NoLocalIssues => "No weak, reused or unsecured passwords. Check for breaches to be sure.";
    public override string NoIssuesFound => "No issues found.";
    public override string RunChecksFirst => "Run the check to look for exposed passwords.";
}

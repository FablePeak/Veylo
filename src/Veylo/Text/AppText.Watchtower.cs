using Veylo.Vault;

namespace Veylo.Text;

public abstract partial class AppText
{
    public abstract string Watchtower { get; }
    public abstract string WatchtowerScore { get; }
    public abstract string NeedAttention(int problems, int logins);
    public abstract string CheckForBreaches { get; }
    public abstract string CheckAgain { get; }
    public abstract string CheckingBreaches { get; }
    public abstract string BreachesCheckedAt(string when);
    public abstract string BreachPrivacy { get; }
    public abstract string BreachesUnavailable { get; }
    public abstract string BreachCheckFailed { get; }

    public abstract string IssueTitle(WatchtowerIssue issue);
    public abstract string IssueAdvice(WatchtowerIssue issue);
    public abstract string PasswordFinding(WatchtowerIssue issue);
    public abstract string ShowInWatchtower { get; }

    public abstract string NoReusedLeft { get; }
    public abstract string FinishOnEachSite { get; }
    public abstract string FinishOnEachSiteHint { get; }
    public abstract string SharingGroup(int count);
    public abstract string PickTheOneToKeep { get; }
    public abstract string ChangeTheOthers(int count);
    public abstract string SelectLogins { get; }
    public abstract string MoveSelectedToTrash(int count);
    public abstract string KeepThisOne { get; }
    public abstract string Keeping { get; }
    public abstract string ChangeToNewPassword { get; }
    public abstract string CopyUsername { get; }
    public abstract string ShowAllGroups(int count);
    public abstract string ShowAllIssues { get; }

    public abstract string HowToTurnOn { get; }
    public abstract string AddCode { get; }
    public abstract string UpdateCard { get; }
    public abstract string ChangeOnSite { get; }
    public abstract string ChangePasswordHere { get; }
    public abstract string ShowItem { get; }
    public abstract string SeenTimes(int count);
    public abstract string CardExpired(string date);
    public abstract string CardExpires(string date);
    public abstract string PasswordSet(string date);
    public abstract string EditedOn(string date);
    public abstract string ArchivedMark { get; }
    public abstract string LookingGood { get; }
    public abstract string NoLocalIssues { get; }
    public abstract string NoIssuesFound { get; }
    public abstract string RunChecksFirst { get; }
}

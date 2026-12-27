namespace Veylo.Text;

public abstract partial class AppText
{
    public abstract string Sends { get; }
    public abstract string NewSend { get; }
    public abstract string GoToSends { get; }
    public abstract string EditSend { get; }
    public abstract string NewSendHint { get; }
    public abstract string EditSendHint { get; }
    public abstract string SendType { get; }
    public abstract string SendTypeText { get; }
    public abstract string SendTypeFile { get; }
    public abstract string SendNamePlaceholder { get; }
    public abstract string HideSendText { get; }
    public abstract string ChooseSendFile { get; }
    public abstract string SendFileLimit { get; }
    public abstract string DeletesOnLabel { get; }
    public abstract string DeleteAfter { get; }
    public abstract string Days(int count);
    public abstract string ExpireEarlier { get; }
    public abstract string ExpireEarlierHint { get; }
    public abstract string ExpiryDate { get; }
    public abstract string ExpiryHour { get; }
    public abstract string ExpiryMinute { get; }
    public abstract string LimitViews { get; }
    public abstract string ViewsLabel { get; }
    public abstract string KeepPasswordPlaceholder { get; }
    public abstract string OptionalPlaceholder { get; }
    public abstract string GeneratePassword { get; }
    public abstract string SendPassphraseNote { get; }
    public abstract string RemoveSendPassword { get; }
    public abstract string HideEmailAddress { get; }
    public abstract string DisableSend { get; }
    public abstract string PrivateNotes { get; }
    public abstract string PrivateNotesPlaceholder { get; }
    public abstract string ServerNeverSees { get; }
    public abstract string CreateSend { get; }
    public abstract string SavingSend { get; }

    public abstract string SendCreatedTitle { get; }
    public abstract string SendCreatedHint { get; }
    public abstract string SendCreatedPassphraseHint { get; }
    public abstract string SendLinkLabel { get; }
    public abstract string Passphrase { get; }
    public abstract string PassphraseElsewhere { get; }
    public abstract string DownloadTitle(string name);
    public abstract string DownloadCountsAsView { get; }
    public abstract string DownloadNeedsPassword { get; }
    public abstract string SendDownloadUnavailable { get; }
    public abstract string Download { get; }
    public abstract string DeleteSendTitle(string name);
    public abstract string DeleteSendMessage { get; }
    public abstract string DeleteSend { get; }
    public abstract string SendDeleted(string name);
    public abstract string SendUpdated { get; }
    public abstract string CopyLink { get; }
    public abstract string OpenLink { get; }
    public abstract string CopySendText { get; }
    public abstract string ShareByLink { get; }
    public abstract string NothingToShare { get; }

    public abstract string SearchSends { get; }
    public abstract string SendFilterLabel { get; }
    public abstract string SendFilterAll { get; }
    public abstract string SendFilterPassword { get; }
    public abstract string SendFilterExpiring { get; }
    public abstract string SendFilterExpired { get; }
    public abstract string SendSortLabel { get; }
    public abstract string SortDeletesSoonest { get; }
    public abstract string SortDeletesLatest { get; }
    public abstract string SortNameAscending { get; }
    public abstract string SortNameDescending { get; }
    public abstract string SortFewestViews { get; }
    public abstract string SortMostViews { get; }
    public abstract string SendDisabledStatus { get; }
    public abstract string SendExpiredStatus { get; }
    public abstract string SendViewsReached { get; }
    public abstract string DeletesOn(string when);
    public abstract string NoSends { get; }
    public abstract string NoMatchingSends { get; }
    public abstract string SendsIntroTitle { get; }
    public abstract string SendsIntro { get; }
    public abstract string SendList { get; }
    public abstract string ViewCount(int used, int? limit);
    public abstract string PasswordRequired { get; }
    public abstract string NoPassword { get; }
    public abstract string FileWithSize(string name, string? size);
}

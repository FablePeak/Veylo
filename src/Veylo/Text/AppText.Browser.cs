namespace Veylo.Text;

/// <summary>The browser extension: what it is told, what it is asked about, and its settings.</summary>
public abstract partial class AppText
{
    // Told to the extension
    public abstract string BrowserOff { get; }
    public abstract string BrowserLocked { get; }
    public abstract string BrowserNotApproved { get; }
    public abstract string BrowserLoginGone { get; }
    public abstract string BrowserUnreadable { get; }
    public abstract string BrowserUnsupported { get; }
    public abstract string BrowserNoAnswer { get; }
    public abstract string BrowserNothingToSave { get; }
    public abstract string BrowserAlreadyAnswered { get; }
    public abstract string BrowserChooseAccount { get; }
    public abstract string BrowserChooseFolder { get; }
    public abstract string BrowserChooseLogin { get; }
    public abstract string BrowserLoginChanged { get; }
    public abstract string BrowserSaving { get; }
    public abstract string BrowserCouldNotSave { get; }
    public abstract string BrowserNotForSite(string name, string host);
    public abstract string BrowserSignsInWith(string name, string provider);
    public abstract string BrowserHasNo(string name, string what);
    public abstract string BrowserOpenInVeylo(string name);
    public abstract string BrowserSiteNotAdded(string name);

    /// <param name="field">"username", "password" or "totp".</param>
    public abstract string BrowserFieldName(string field);

    // Asking for approval
    public abstract string UnknownBrowser { get; }
    public abstract string BrowserAsksTitle(string browser);
    public abstract string BrowserAsks(string browser, string action);
    public abstract string BrowserShowCodes(string host);
    public abstract string BrowserFill(string name, string host);
    public abstract string BrowserFillAndAdd(string name, string host);
    public abstract string BrowserFillElsewhere(string name, string host);
    public abstract string BrowserCopy(string what, string name, string host);
    /// <summary>Added to one of the actions above when the page came over plain http.</summary>
    public abstract string BrowserUnencrypted(string action);

    /// <param name="detail">What tells the login from others of that name, such as its account; null when nothing has to.</param>
    public abstract string BrowserUpdatePassword(string name, string? detail, string host);
    public abstract string BrowserAddUsername(string name, string? detail, string host);

    protected static string InBrackets(string? detail) => detail is null ? "" : $" ({detail})";

    public abstract string BrowserShowFolders(string account);
    public abstract string Allow { get; }

    // Logins waiting to be saved
    public abstract string LoginsToSave(int count);
    public abstract string LoginsToSaveTitle { get; }
    public abstract string SaveLoginFor(string site);
    public abstract string UpdatePasswordFor(string name);
    public abstract string RememberSignIn(string site, string provider);
    public abstract string ChooseLoginFor(string site);
    public abstract string LoginToUpdate { get; }
    public abstract string ChooseLoginToUpdate { get; }
    public abstract string SaveAsNew { get; }
    public abstract string LoginToUpdateGone { get; }
    public abstract string ChangeDestination { get; }
    public abstract string AccountUnavailable { get; }
    public abstract string FolderUnavailable { get; }
    public abstract string Discard { get; }
    public abstract string Update { get; }
    public abstract string NoUsername { get; }
    public abstract string SavesTo(string account);
    public abstract string FromYourBrowser(string host);
    public abstract string SaveForNamed(string action, string subject);

    // Settings
    public abstract string BrowserExtension { get; }
    public abstract string BrowserAllow { get; }
    public abstract string BrowserAutoShowLabel { get; }
    public abstract string BrowserCopyTotpLabel { get; }
    public abstract string BrowserAskLabel { get; }
    public abstract string AskEveryTime { get; }
    public abstract string AskOncePerMinute { get; }
    public abstract string AskOncePerTenMinutes { get; }
    public abstract string AskUntilLock { get; }
    public abstract string BrowserHint { get; }
    public abstract string ConnectBrowser { get; }
    public abstract string ConnectHint { get; }
    public abstract string BrowserIsConnected { get; }
    public abstract string BrowserIsNotConnected { get; }
    public abstract string BrowserIsWaiting { get; }
    public abstract string BrowserIsOff { get; }
    public abstract string BrowserIsOtherCopy { get; }
    public abstract string Connect { get; }
    public abstract string ConnectNamed(string browser);
    public abstract string ConnectFailed { get; }
    public abstract string HostMissing { get; }
    public abstract string AddExtension { get; }
    public abstract string AddExtensionHint { get; }
    public abstract string GetExtension { get; }
    public abstract string GetExtensionFor(string browser);
    public abstract IReadOnlyList<string> StoreSteps(string browser);

    /// <param name="pages">The addresses of the browsers' extension pages.</param>
    public abstract IReadOnlyList<string> ChromiumSteps(string pages);
    public abstract IReadOnlyList<string> FirefoxSteps { get; }
    public abstract string FirefoxForgets { get; }
    public abstract string BrowserPipeTaken { get; }
}

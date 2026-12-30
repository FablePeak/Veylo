namespace Veylo.Text;

public sealed partial class EnglishText
{
    public override string BrowserOff => "Turn on the browser extension in Veylo › Settings.";
    public override string BrowserLocked => "The vault is locked. Unlock Veylo first.";
    public override string BrowserNotApproved => "Not approved.";
    public override string BrowserLoginGone => "That login is no longer in your vault.";
    public override string BrowserUnreadable => "Veylo couldn't read the request. Is the extension from the same version?";
    public override string BrowserUnsupported => "Veylo doesn't support this request.";
    public override string BrowserNoAnswer => "Veylo couldn't answer.";
    public override string BrowserNothingToSave => "Nothing to save.";
    public override string BrowserAlreadyAnswered => "Already answered in Veylo.";
    public override string BrowserChooseAccount => "Choose an unlocked account.";
    public override string BrowserChooseFolder => "Choose another folder.";
    public override string BrowserChooseLogin => "Choose a login in Veylo, or save as new.";
    public override string BrowserLoginChanged => "This login was changed or removed. Choose again.";
    public override string BrowserSaving => "Saving…";
    public override string BrowserCouldNotSave => "Couldn't save it. It's still waiting in Veylo.";
    public override string BrowserNotForSite(string name, string host) => $"“{name}” isn't for {host}.";
    public override string BrowserSignsInWith(string name, string provider) => $"“{name}” signs in with {provider}: use that button on the page.";
    public override string BrowserHasNo(string name, string what) => $"“{name}” has no {what}.";
    public override string BrowserOpenInVeylo(string name) => $"“{name}” asks for your master password; open it in Veylo.";
    public override string BrowserSiteNotAdded(string name) => $"Couldn't add the site to “{name}”.";

    public override string BrowserFieldName(string field) => field switch
    {
        "username" => "username",
        "totp" => "one-time code",
        _ => "password",
    };

    public override string UnknownBrowser => "A program";
    public override string BrowserAsksTitle(string browser) => $"{browser} asks";
    public override string BrowserAsks(string browser, string action) => $"Allow {browser} to {action}?";
    public override string BrowserShowCodes(string host) => $"show one-time codes for {host}";
    public override string BrowserFill(string name, string host) => $"fill “{name}” on {host}";
    public override string BrowserFillAndAdd(string name, string host) => $"fill “{name}” on {host} and add this site to the login";
    public override string BrowserFillElsewhere(string name, string host) => $"fill “{name}” on {host}, a site it isn't saved for";
    public override string BrowserCopy(string what, string name, string host) => $"copy the {what} of “{name}” for {host}";
    public override string BrowserUnencrypted(string action) =>
        $"{action}, over http:// without encryption, where others on the network could read it";
    public override string BrowserUpdatePassword(string name, string? detail, string host) =>
        $"update the password of “{name}”{InBrackets(detail)} from {host}";
    public override string BrowserAddUsername(string name, string? detail, string host) =>
        $"add the email to “{name}”{InBrackets(detail)} from {host}";
    public override string BrowserShowFolders(string account) => $"show the folder names of {account}";
    public override string Allow => "Allow";

    public override string LoginsToSave(int count) => count == 1 ? "1 login to save" : $"{count} logins to save";
    public override string LoginsToSaveTitle => "Logins to save";
    public override string SaveLoginFor(string site) => $"Save the login for {site}?";
    public override string UpdatePasswordFor(string name) => $"Update the password for “{name}”?";
    public override string RememberSignIn(string site, string provider) => $"Remember that you sign in to {site} with {provider}?";
    public override string ChooseLoginFor(string site) => $"Which login for {site} should be updated?";
    public override string LoginToUpdate => "Login to update";
    public override string ChooseLoginToUpdate => "Choose a login or save as new";
    public override string SaveAsNew => "Save as new";
    public override string LoginToUpdateGone => "The login it was for was changed or removed.";
    public override string ChangeDestination => "Change destination…";
    public override string AccountUnavailable => "Unavailable account";
    public override string FolderUnavailable => "Unavailable folder";
    public override string Discard => "Discard";
    public override string Update => "Update";
    public override string NoUsername => "No username";
    public override string SavesTo(string account) => $"Saves to {account}";
    public override string FromYourBrowser(string host) => $"From your browser · {host}";
    public override string SaveForNamed(string action, string subject) => $"{action}: {subject}";

    public override string BrowserExtension => "Browser extension";
    public override string BrowserAllow => "Allow the browser extension";
    public override string BrowserAutoShowLabel => "Show suggestions when a login field is focused";
    public override string BrowserCopyTotpLabel => "Copy the one-time code after filling a login";
    public override string BrowserAskLabel => "Ask before filling";
    public override string AskEveryTime => "Every time";
    public override string AskOncePerMinute => "Once per minute";
    public override string AskOncePerTenMinutes => "Once per 10 minutes";
    public override string AskUntilLock => "Once, until a vault locks";
    public override string BrowserHint => "Suggestions show names and usernames only. Filling and copying ask you here first, and nothing is saved without your answer. The extension works while Veylo is running.";
    public override string ConnectBrowser => "Connect a browser";
    public override string ConnectHint => "Connect lets a browser reach Veylo. The browser also needs the Veylo extension. Connect again if you move Veylo. If Brave or Vivaldi doesn't find Veylo, connect Google Chrome too.";
    public override string BrowserIsConnected => "Connected";
    public override string BrowserIsNotConnected => "Not connected";
    public override string BrowserIsWaiting => "Waiting for the extension";
    public override string BrowserIsOff => "The browser extension is turned off above";
    public override string BrowserIsOtherCopy => "Connected to another copy of Veylo";
    public override string Connect => "Connect";
    public override string ConnectNamed(string browser) => $"Connect {browser}";
    public override string ConnectFailed => "Couldn't change the connection. Veylo's folder or the registry didn't allow it.";
    public override string HostMissing => "Veylo.BrowserHost.exe isn't beside this program, so no browser can be connected.";
    public override string AddExtension => "Add the extension to the browser";
    public override string AddExtensionHint => "For the browsers below, the extension isn't in a store yet, so you add it by hand.";
    public override string GetExtension => "Get the extension";
    public override string GetExtensionFor(string browser) => $"Get it for {browser}";
    public override IReadOnlyList<string> StoreSteps(string browser) =>
    [
        $"Press \"{GetExtensionFor(browser)}\". If the page opens in another browser, copy its address to {browser}.",
        "Choose Get on that page.",
        "Open any web page. The state above changes to Connected.",
    ];
    public override IReadOnlyList<string> ChromiumSteps(string pages) =>
    [
        "Download veylo-extension-…-chrome.zip and unzip it to a folder that stays where it is.",
        $"In the browser, open {pages} and turn on Developer mode.",
        "Press \"Load unpacked\" and pick that folder.",
        "Open any web page. The state above changes to Connected.",
    ];
    public override IReadOnlyList<string> FirefoxSteps =>
    [
        "Download veylo-extension-…-firefox.zip.",
        "In Firefox, open about:debugging and choose This Firefox.",
        "Press \"Load Temporary Add-on\" and pick the zip.",
        "Open any web page. The state above changes to Connected.",
    ];
    public override string FirefoxForgets => "Firefox forgets the extension when it closes. Load it again after that.";
    public override string BrowserPipeTaken => "Another program, or another copy of Veylo, already answers the browser.";
}

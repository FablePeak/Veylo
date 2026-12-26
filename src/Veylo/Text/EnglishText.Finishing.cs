namespace Veylo.Text;

public sealed partial class EnglishText
{
    public override string SettingsPages => "Pages of Settings";
    public override string Accounts => "Accounts";
    public override string BrowserPage => "Browser";
    public override string About => "About";
    public override string ReduceMotion => "Reduce motion";
    public override string ReduceMotionHelp => "Stops the movement of buttons, menus and progress rings. Windows' own setting is followed either way.";
    public override string ReduceTransparency => "Reduce transparency";
    public override string ReduceTransparencyHelp => "Dialogs cover the page behind them instead of dimming it.";
    public override string OpenAtLogin => "Open Veylo when you sign in to Windows";
    public override string OpenAtLoginFailed => "Windows did not allow the change.";
    public override string DemoHasNoAccounts => "The demo has no account and no server.";
    public override string NoBrowserHere => "A browser cannot be connected on this system.";

    public override string AboutTagline => "A desktop client for Bitwarden and Vaultwarden on Windows.";
    public override string VersionNumber(string version) => $"Version {version}";
    public override string LicenseLine => "Free software under the GNU General Public License v3.0.";
    public override string NotAffiliated => "Not affiliated with Bitwarden, Inc. or the Vaultwarden project.";
    public override string NoticesLine => "The work of others that Veylo uses is named in THIRD_PARTY_NOTICES.md, beside the program.";
    public override string SourceCode => "Source code";

    public override string Help => "Help";
    public override string FindTopic => "Find a topic";
    public override string NoMatchingTopics => "No matching topic. Try another word.";

    public override IReadOnlyList<HelpTopic> HelpTopics(string paletteKeys) =>
    [
        new("vault", "Your vault",
            "Logins, cards, identities, notes, SSH keys, bank accounts, driver's licences and passports, with folders, favorites, Archive and Trash. Shared vaults of an organization are beside your own. Select several items with Ctrl+click, Shift+click or Ctrl+A to act on them together."),
        new("search", "Search",
            "Ctrl+F goes to the box above the list, which searches every open vault by name, username or website. Filters stay on until you take them off: type one, such as type:card, or choose it from the Filters menu. Backspace in the empty box takes the last filter off."),
        new("palette", "Search and commands",
            (paletteKeys.Length == 0 ? "Set a shortcut in Settings › System-wide shortcuts to open it from any program; inside Veylo, Ctrl+K does."
                : $"{paletteKeys} opens it from any program, Ctrl+K inside Veylo.")
            + " It finds an item or runs a command. Opened over another program, Enter copies a login's password, and with \"Match logins to the open website\" on, the logins of the browser's page come first."),
        new("copy", "Copying",
            "A copied secret stays out of the clipboard history and is cleared after a while; choose how long in Settings › Security. A remote desktop or clipboard tool can still take a copy."),
        new("lock", "Lock and unlock",
            "Veylo locks after a time without use, and when Windows sleeps or locks. A PIN can unlock it instead of the master password: turn it on in Settings › Accounts."),
        new("codes", "One-time codes",
            "A login with an authenticator key shows its code and the seconds left. While you edit a login, the site's QR code can be read from the screen, a picture file or the clipboard."),
        new("browser", "Browser extension",
            "Build the extension and load it in your browser, as its README says. Then turn it on in Settings › Browser and press Connect. Filling and copying ask you in Veylo first."),
        new("watchtower", "Watchtower",
            "Watchtower lists weak, reused and breached passwords, logins that still use http, and sites that offer two-step login. The breach check sends only the first five characters of a password's fingerprint."),
        new("send", "Send",
            "A Send shares a text or a file with an encrypted link that stops working on the day you choose."),
        new("offline", "Without a connection",
            "You can unlock and read the copy of your vault on this computer. Changes need the server; they are not kept for later."),
        new("transfer", "Import and export",
            "Import from other password managers, and export your vault, from Settings › General. An export that is not encrypted holds every password in plain text: delete it when you are done."),
    ];

    public override string ShowShortcuts => "Keyboard shortcuts";
    public override string FindShortcut => "Find a key or a command";
    public override string NoMatchingShortcuts => "No matching key. Try another word.";
    public override string KeysEverywhere => "In any program";
    public override string KeysInVeylo => "In Veylo";
    public override string KeysInSearchBox => "In the search box";
    public override string KeysInList => "In the list of items";
    public override string KeysInPalette => "In search and commands";
    public override string KeysInDialogs => "In dialogs";
    public override string FiltersToType => "Filters you can type";
    public override string ClickKey => "click";
    public override string FocusSearch => "Go to the search box";
    public override string ChooseSuggestion => "Choose a suggestion";
    public override string AcceptSuggestion => "Take the suggestion";
    public override string ClearSearchStep => "Close the suggestions, then clear the text, then the filters";
    public override string RemoveLastFilter => "Remove the last filter";
    public override string IntoList => "Go into the list";
    public override string MoveInList => "Move through the items";
    public override string SelectSeveral => "Select several items";
    public override string SelectAll => "Select every item in the list";
    public override string PasswordUpdated(string when) => $"Password updated {when}";
    public override string PasswordHistory(int count) => string.Create(Culture, $"Password history ({count})");
    public override string RevealAll => "Reveal all";
    public override string HideAll => "Hide all";
    public override string EarlierPassword(int number) => string.Create(Culture, $"earlier password {number}");
    public override string Replaced(string when) => $"Replaced {when}";
    public override string PasswordHistoryNote => "The passwords the item had before. The last five are kept.";
    public override string RunHighlighted => "Use the highlighted entry";
    public override string ShowActions => "Show its actions";
    public override string GoBack => "Go back, or close";
    public override string CloseDialog => "Close the dialog";
    public override string NextControl => "Go to the next control";
    public override string PressControl => "Press the control that has the focus";
}

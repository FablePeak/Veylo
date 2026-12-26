namespace Veylo.Text;

/// <summary>One subject of the Help page.</summary>
public sealed record HelpTopic(string Id, string Title, string Body);

/// <summary>Texts of the pages of Settings, of Help and of the list of keyboard shortcuts.</summary>
public abstract partial class AppText
{
    // Settings
    public abstract string SettingsPages { get; }
    public abstract string Accounts { get; }
    public abstract string BrowserPage { get; }
    public abstract string About { get; }
    public abstract string Theme { get; }
    public abstract string LightTheme { get; }
    public abstract string DarkTheme { get; }
    public abstract string UseLightTheme { get; }
    public abstract string UseDarkTheme { get; }
    public abstract string ReduceMotion { get; }
    public abstract string ReduceMotionHelp { get; }
    public abstract string ReduceTransparency { get; }
    public abstract string ReduceTransparencyHelp { get; }
    public abstract string OpenAtLogin { get; }
    public abstract string OpenAtLoginFailed { get; }
    public abstract string DemoHasNoAccounts { get; }
    public abstract string NoBrowserHere { get; }

    // About
    public abstract string AboutTagline { get; }
    public abstract string VersionNumber(string version);
    public abstract string CheckForUpdates { get; }
    public abstract string CheckForUpdatesDaily { get; }
    public abstract string CheckForUpdatesHelp { get; }
    public abstract string DemoHasNoUpdates { get; }
    public abstract string CheckingForUpdates { get; }
    public abstract string UpToDate { get; }
    public abstract string UpdateIsAvailable(string version);
    public abstract string UpdateShort(string version);
    public abstract string InstallUpdate { get; }
    public abstract string InstallUpdateHelp { get; }
    public abstract string DownloadingUpdate(string version, int percent);
    public abstract string RestartingForUpdate { get; }
    public abstract string UpdateNoConnection { get; }
    public abstract string UpdateNoRelease { get; }
    public abstract string UpdateBadDownload { get; }
    public abstract string UpdateNotReplaced { get; }
    public abstract string DownloadPage { get; }
    public abstract string LicenseLine { get; }
    public abstract string NotAffiliated { get; }
    public abstract string NoticesLine { get; }
    public abstract string SourceCode { get; }

    // Help
    public abstract string Help { get; }
    public abstract string FindTopic { get; }
    public abstract string NoMatchingTopics { get; }

    /// <summary><paramref name="paletteKeys"/> is the system-wide shortcut of the search, empty when it is off.</summary>
    public abstract IReadOnlyList<HelpTopic> HelpTopics(string paletteKeys);

    // Keyboard shortcuts
    public abstract string ShowShortcuts { get; }
    public abstract string FindShortcut { get; }
    public abstract string NoMatchingShortcuts { get; }
    public abstract string KeysEverywhere { get; }
    public abstract string KeysInVeylo { get; }
    public abstract string KeysInSearchBox { get; }
    public abstract string KeysInList { get; }
    public abstract string KeysInPalette { get; }
    public abstract string KeysInDialogs { get; }
    public abstract string FiltersToType { get; }
    public abstract string ClickKey { get; }
    public abstract string FocusSearch { get; }
    public abstract string ChooseSuggestion { get; }
    public abstract string AcceptSuggestion { get; }
    public abstract string ClearSearchStep { get; }
    public abstract string RemoveLastFilter { get; }
    public abstract string IntoList { get; }
    public abstract string MoveInList { get; }
    public abstract string SelectSeveral { get; }
    public abstract string SelectAll { get; }
    public abstract string PasswordUpdated(string when);
    public abstract string PasswordHistory(int count);
    public abstract string RevealAll { get; }
    public abstract string HideAll { get; }
    public abstract string EarlierPassword(int number);
    public abstract string Replaced(string when);
    public abstract string PasswordHistoryNote { get; }
    public abstract string RunHighlighted { get; }
    public abstract string ShowActions { get; }
    public abstract string GoBack { get; }
    public abstract string CloseDialog { get; }
    public abstract string NextControl { get; }
    public abstract string PressControl { get; }
}

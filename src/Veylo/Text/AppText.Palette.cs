namespace Veylo.Text;

/// <summary>Texts of the command palette.</summary>
public abstract partial class AppText
{
    public abstract string SearchAndCommands { get; }
    public abstract string PalettePlaceholder { get; }
    public abstract string CommandsSection { get; }
    public abstract string ItemsSection { get; }
    public abstract string RecentSection { get; }
    public abstract string SuggestionsSection { get; }
    public abstract string NoResults { get; }
    public abstract string ShowAllResults(int count);
    public abstract string NewLoginNamed(string name);
    public abstract string GeneratedPassword { get; }
    public abstract string GeneratedPassphrase { get; }
    public abstract string PaletteKeys { get; }
    public abstract string ActionKeys { get; }
    public abstract string CopyNewPassword { get; }
    public abstract string UnlockVeylo { get; }
    public abstract string ShowVeylo { get; }
    public abstract string GoTo(string name);
    public abstract string GoToFolder(string name);
    public abstract string LockAccount(string email);
    public abstract string KeyboardShortcuts { get; }
    public abstract string OneTimeCodes { get; }
    public abstract string CopyWebsite { get; }
    public abstract string ShowLargeType { get; }
    public abstract string OpenInVault { get; }
    public abstract string CharacterNumber(int number);
    public abstract string KeepInTray { get; }
    public abstract string KeepInTrayHelp { get; }
    public abstract string Quit { get; }
    public abstract string Shortcuts { get; }
    public abstract string ShortcutSearch { get; }
    public abstract string ShortcutShow { get; }
    public abstract string ShortcutGenerate { get; }
    public abstract string ShortcutLock { get; }
    public abstract string RecordShortcut(string name);
    public abstract string PressShortcut { get; }
    public abstract string ShortcutOff { get; }
    public abstract string RemoveShortcut(string name);
    public abstract string ShortcutTaken { get; }
    public abstract string NoCodes { get; }
    public abstract string NothingHere { get; }
    public abstract string Recent { get; }
    public abstract string LargeType { get; }
    public abstract string LoginsFor(string site);
    public abstract string MatchOpenPage { get; }
    public abstract string MatchOpenPageHelp { get; }
    public abstract string ScanQrCode { get; }
    public abstract string FromCopiedImage { get; }
    public abstract string FromScreen { get; }
    public abstract string FromImageFile { get; }
    public abstract string NoImageCopied { get; }
    public abstract string NoQrCode { get; }
    public abstract string NotTwoStepCode { get; }
    public abstract string MigrationCode { get; }
    public abstract string CouldNotReadPicture { get; }
}

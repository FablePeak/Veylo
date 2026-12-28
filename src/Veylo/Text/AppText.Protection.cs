namespace Veylo.Text;

/// <summary>The texts of locking, the clipboard, the PIN and asking for the master password again.</summary>
public abstract partial class AppText
{
    // Settings
    public abstract string Security { get; }
    public abstract string LockAfterInactivity { get; }
    public abstract string WhenTimedOut { get; }
    public abstract string NeverTime { get; }
    public abstract string Minutes(int minutes);
    public abstract string LockOnSleep { get; }
    public abstract string ClearCopiedAfter { get; }
    public abstract string Seconds(int seconds);
    public abstract string ClipboardHelp { get; }
    public abstract string HideFromCapture { get; }
    public abstract string HideFromCaptureHelp { get; }
    public abstract string DefaultChoice(string value);
    public abstract string AccountLockAfter(string email);
    public abstract string AccountWhenTimedOut(string email);

    // Clipboard
    public abstract string CopiedClears(string name, int seconds);
    public abstract string ClearClipboard { get; }
    public abstract string ClipboardCleared { get; }
    public abstract string CouldNotCopy { get; }

    // Asking again
    public abstract string ConfirmItsYou { get; }
    public abstract string AsksForMasterPassword(string name);

    public abstract string UnlockHello { get; }
    public abstract string HelloHelp { get; }
    public abstract string HelloFailed { get; }
    public abstract string HelloSetupFailed { get; }
    public abstract string HelloNotSetUp { get; }

    // PIN
    public abstract string Pin { get; }
    public abstract string PinAgain { get; }
    public abstract string UnlockWithPin { get; }
    public abstract string PinHelp { get; }
    public abstract string UnlockOnceForPin { get; }
    public abstract string PinAfterRestart { get; }
    public abstract string PinMinimum { get; }
    public abstract string PinMismatch { get; }
    public abstract string PinWarning { get; }
    public abstract string TurnOn { get; }
    public abstract string SetPinFor(string email);
    public abstract string CouldNotSetPin { get; }
    public abstract string UseMasterPassword { get; }
    public abstract string UsePin { get; }
    public abstract string WrongPin(int triesLeft);
    public abstract string PinErased { get; }
    public abstract string PinGone { get; }
}

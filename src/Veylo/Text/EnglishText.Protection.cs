namespace Veylo.Text;

public sealed partial class EnglishText
{
    public override string Security => "Security";
    public override string LockAfterInactivity => "Lock after inactivity";
    public override string WhenTimedOut => "When it times out";
    public override string NeverTime => "Never";
    public override string Minutes(int minutes) => minutes switch
    {
        1 => "1 minute",
        60 => "1 hour",
        _ => $"{minutes} minutes",
    };
    public override string LockOnSleep => "Lock when the computer sleeps or the screen locks";
    public override string ClearCopiedAfter => "Clear copied items after";
    public override string Seconds(int seconds) => seconds switch
    {
        60 => "1 minute",
        120 => "2 minutes",
        1 => "1 second",
        _ => $"{seconds} seconds",
    };
    public override string ClipboardHelp =>
        "Copied items are kept out of clipboard history. A remote desktop tool may still take a copy.";
    public override string HideFromCapture => "Hide Veylo from screen sharing and screenshots";
    public override string HideFromCaptureHelp =>
        "Meetings, recordings and screenshots show nothing where Veylo's windows are. Neither do most remote control tools, so do not turn this on while you use this computer from another one.";
    public override string DefaultChoice(string value) => $"Default ({value})";
    public override string AccountLockAfter(string email) => $"Lock after inactivity, {email}";
    public override string AccountWhenTimedOut(string email) => $"When it times out, {email}";

    public override string CopiedClears(string name, int seconds) => $"Copied: {name} · clears in {seconds} s";
    public override string ClearClipboard => "Clear clipboard";
    public override string ClipboardCleared => "Clipboard cleared";
    public override string CouldNotCopy => "Couldn't copy to the clipboard.";

    public override string ConfirmItsYou => "Confirm it's you";
    public override string AsksForMasterPassword(string name) => $"“{name}” asks for your master password.";

    public override string Pin => "PIN";
    public override string PinAgain => "PIN again";
    public override string UnlockWithPin => "Unlock with PIN";
    public override string UnlockHello => "Unlock with Windows Hello";
    public override string HelloHelp => "Unlock this account on this PC, including after a restart. Confirm your master password to enable.";
    public override string HelloFailed => "Windows Hello couldn't unlock this account. Use your master password and set up Windows Hello again.";
    public override string HelloSetupFailed => "Couldn't change Windows Hello. Try again.";
    public override string HelloNotSetUp => "Windows Hello isn't set up on this PC. In Windows, open Settings › Accounts › Sign-in options, add a Windows Hello PIN, then turn this on again.";
    public override string PinHelp => "A short PIN instead of the master password. Five wrong tries turn it off.";
    public override string UnlockOnceForPin => "Unlock this account once to set a PIN.";
    public override string PinAfterRestart => "Ask for the master password after a restart";
    public override string PinMinimum => "At least 4 characters";
    public override string PinMismatch => "The two PINs don't match.";
    public override string PinWarning => "Anyone who knows the PIN can open this account on this computer.";
    public override string TurnOn => "Turn on";
    public override string SetPinFor(string email) => $"Set a PIN for {email}";
    public override string CouldNotSetPin => "Couldn't set the PIN. Unlock the account and try again.";
    public override string UseMasterPassword => "Use master password";
    public override string UsePin => "Use PIN";
    public override string WrongPin(int triesLeft) =>
        triesLeft == 1 ? "Wrong PIN. 1 try left." : $"Wrong PIN. {triesLeft} tries left.";
    public override string PinErased => "Too many wrong PINs, so the PIN is off. Use your master password.";
    public override string PinGone => "PIN unlock isn't set up any more. Use your master password.";
}

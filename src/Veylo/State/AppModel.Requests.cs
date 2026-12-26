using Veylo.Vault;
using Veylo.ViewModels;

namespace Veylo.State;

/// <summary>What the palette and the tray ask of the main window.</summary>
public sealed partial class AppModel
{
    /// <summary>The main page does the work.</summary>
    public event Action<Action<Shell>>? Requested;

    /// <summary>The main window has to come to the front.</summary>
    public event Action? ShowRequested;

    public void Request(Action<Shell> work) => Requested?.Invoke(work);

    public void ShowMainWindow() => ShowRequested?.Invoke();

    /// <summary>The palette was asked for from within the app.</summary>
    public event Action? PaletteRequested;

    public void OpenPalette() => PaletteRequested?.Invoke();

    /// <summary>
    /// Does something with an item from outside the main window. An item that asks for the master password gets it
    /// asked there first.
    /// </summary>
    /// <returns>False when the main window has to ask first.</returns>
    public bool UseItem(VaultItem item, Action work)
    {
        NoteUsed(item.Id);
        if (NeedsConfirmation(item))
        {
            ShowMainWindow();
            Request(shell => shell.Actions.Guard(item, work));
            return false;
        }

        work();
        return true;
    }
}

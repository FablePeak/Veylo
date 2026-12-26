namespace Veylo.ViewModels;

/// <summary>
/// What a request from outside the main window, such as from the palette or the tray, can use of it. See
/// <see cref="State.AppModel.Request"/>.
/// </summary>
public sealed record Shell(VaultViewModel Vault, VaultActions Actions, Action<SettingsSection> OpenSettings);

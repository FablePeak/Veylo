using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Veylo.Desktop;

/// <summary>
/// The name Windows shows above the app's notifications. Windows takes a notification of a program without one, but
/// never shows it.
/// </summary>
/// <param name="classes">The user's <c>Software\Classes</c>.</param>
/// <param name="id">What the notifications are sent as: for AwAUI, the name of the program's assembly.</param>
/// <param name="activator">The class that Windows calls when a notification is clicked.</param>
[SupportedOSPlatform("windows")]
sealed class NotificationName(string classes, string id, Guid activator)
{
    public const string UserClasses = @"Software\Classes";

    /// <summary>Never changes. Two running Veylos share it, and Windows calls one of them.</summary>
    public static readonly Guid VeyloActivator = new("6e7daacb-f2bb-4311-b92b-bf6833e4c291");

    public Guid Activator => activator;

    string Key => $@"{classes}\AppUserModelId\{id}";

    /// <summary>Written while the browser extension is allowed: only its logins are notified about.</summary>
    public void Register()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            key.SetValue("DisplayName", "Veylo", RegistryValueKind.String);
            key.SetValue("CustomActivator", activator.ToString("B"), RegistryValueKind.String);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // The app has the list of what waits either way.
        }
    }

    public void Remove() => Registry.CurrentUser.DeleteSubKeyTree(Key, throwOnMissingSubKey: false);
}

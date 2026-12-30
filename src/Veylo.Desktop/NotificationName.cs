using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Veylo.Desktop;

/// <summary>
/// Where Windows has the name of the app's notifications, and what it calls when one is clicked. AwAUI writes both
/// when the app first uses notifications.
/// </summary>
/// <param name="classes">The user's <c>Software\Classes</c>.</param>
/// <param name="id">What the notifications are sent as.</param>
[SupportedOSPlatform("windows")]
sealed class NotificationName(string classes, string id)
{
    public const string UserClasses = @"Software\Classes";

    const string Activator = "CustomActivator";

    /// <summary>What Veylo up to 0.3.0 had Windows call. No program answers for it any more.</summary>
    static readonly Guid OldActivator = new("6e7daacb-f2bb-4311-b92b-bf6833e4c291");

    string Key => $@"{classes}\AppUserModelId\{id}";

    /// <summary>Before the first notification: AwAUI leaves a class that is registered already as it is.</summary>
    public void DropOldActivator()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key, writable: true);
            if (Guid.TryParse(key?.GetValue(Activator) as string, out var current) && current == OldActivator)
            {
                key!.DeleteValue(Activator, throwOnMissingValue: false);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // The app has the list of what waits either way.
        }
    }

    public void Remove() => Registry.CurrentUser.DeleteSubKeyTree(Key, throwOnMissingSubKey: false);
}

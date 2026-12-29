using System.Runtime.Versioning;
using Windows.UI.Notifications;

namespace Veylo.Desktop;

/// <summary>
/// The app's notifications in the list of Windows. AwAUI 0.3.32 does not take them out: it asks for the removal
/// without the app's name, which Windows refuses to a program without a package.
/// </summary>
[SupportedOSPlatform("windows10.0.19041.0")]
static class NotificationHistory
{
    /// <summary>What AwAUI files every notification under.</summary>
    const string Group = "AwAUI";

    /// <param name="app">What the notifications are sent as.</param>
    /// <param name="notification">Null for all of them.</param>
    public static void Remove(string app, string? notification)
    {
        try
        {
            var history = ToastNotificationManager.History;
            if (notification is null) history.Clear(app);
            else history.Remove(notification, Group, app);
        }
        catch (Exception error)
        {
            // Windows has none of the app yet, or notifications are switched off.
            System.Diagnostics.Debug.WriteLine(error.GetType().Name);
        }
    }
}

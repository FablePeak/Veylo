using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Veylo.State;

namespace Veylo.Desktop;

/// <summary>
/// Brings clicks on the app's notifications back to it. AwAUI 0.3.32 shows notifications, but does not listen to them:
/// Windows calls the class that is registered beside the app's name.
/// </summary>
/// <param name="remove">Takes the notification with an id out of the list of Windows, or all of them with null.</param>
[SupportedOSPlatform("windows")]
sealed partial class NotificationClicks(NotificationName name, Action<string?>? remove = null) : INotificationSupport
{
    const uint LocalServer = 0x4;
    const uint MultipleUse = 0x1;

    static readonly StrategyBasedComWrappers Wrappers = new();

    uint _cookie;

    /// <summary>For as long as the app runs. Only a running app is called: none is started by a click.</summary>
    public void Listen(Action<string, string?> clicked)
    {
        name.Register();
        if (_cookie != 0) return;
        // Those of a run that ended without closing them: nothing waits for their answer any more.
        remove?.Invoke(null);
        var factory = Wrappers.GetOrCreateComInterfaceForObject(new Factory(new Callback(clicked)), CreateComInterfaceFlags.None);
        try
        {
            // Without it the list in the app still has what waits.
            if (CoRegisterClassObject(name.Activator, factory, LocalServer, MultipleUse, out var cookie) >= 0) _cookie = cookie;
        }
        finally
        {
            Marshal.Release(factory);
        }
    }

    public void Close(string notification) => remove?.Invoke(notification);

    public void Dispose()
    {
        if (_cookie != 0) _ = CoRevokeClassObject(_cookie);
        _cookie = 0;
    }

    /// <summary>Takes apart what AwAUI writes into a notification, such as <c>awaui:id=login-save-1&amp;action=save</c>.</summary>
    /// <returns>Null for anything else. The action is null for a click beside the buttons.</returns>
    internal static (string Id, string? Action)? Read(string? arguments)
    {
        const string Start = "awaui:";
        if (arguments is null || !arguments.StartsWith(Start, StringComparison.Ordinal)) return null;
        string? id = null, action = null;
        foreach (var part in arguments[Start.Length..].Split('&'))
        {
            var at = part.IndexOf('=');
            if (at < 0) continue;
            var value = Uri.UnescapeDataString(part[(at + 1)..]);
            if (part[..at] == "id") id = value;
            else if (part[..at] == "action") action = value;
        }

        return string.IsNullOrEmpty(id) ? null : (id, string.IsNullOrEmpty(action) ? null : action);
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoRegisterClassObject(in Guid id, nint factory, uint context, uint flags, out uint cookie);

    [LibraryImport("ole32.dll")]
    private static partial int CoRevokeClassObject(uint cookie);

    /// <summary>INotificationActivationCallback of Windows.</summary>
    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
    [Guid("53E31837-6600-4A81-9395-75CFFE746F94")]
    internal partial interface ICallback
    {
        void Activate(string app, string? arguments, nint inputs, uint count);
    }

    /// <summary>IClassFactory of Windows.</summary>
    [GeneratedComInterface]
    [Guid("00000001-0000-0000-C000-000000000046")]
    internal partial interface IFactory
    {
        void CreateInstance(nint outer, in Guid type, out nint instance);

        void LockServer(int locked);
    }

    [GeneratedComClass]
    sealed partial class Callback(Action<string, string?> clicked) : ICallback
    {
        public void Activate(string app, string? arguments, nint inputs, uint count)
        {
            if (Read(arguments) is var (id, action)) clicked(id, action);
        }
    }

    [GeneratedComClass]
    sealed partial class Factory(Callback callback) : IFactory
    {
        public void CreateInstance(nint outer, in Guid type, out nint instance)
        {
            instance = 0;
            var unknown = Wrappers.GetOrCreateComInterfaceForObject(callback, CreateComInterfaceFlags.None);
            try
            {
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, type, out instance));
            }
            finally
            {
                Marshal.Release(unknown);
            }
        }

        public void LockServer(int locked)
        {
        }
    }
}

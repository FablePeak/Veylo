using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Veylo.Desktop;

namespace Veylo.Tests;

[SupportedOSPlatform("windows")]
public sealed partial class NotificationClicksTests : IDisposable
{
    const int NotRegistered = unchecked((int)0x80040154);

    readonly string _classes = @"Software\Veylo.Tests." + Guid.NewGuid().ToString("N");

    // Not Veylo's own: one that runs on this computer would get the click.
    readonly Guid _activator = Guid.NewGuid();

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_classes, throwOnMissingSubKey: false);

    [Theory]
    [InlineData("awaui:id=login-save-1&action=save", "login-save-1", "save")]
    [InlineData("awaui:id=login-save-1&action=not-now", "login-save-1", "not-now")]
    [InlineData("awaui:id=login-save-1", "login-save-1", null)]
    [InlineData("awaui:id=a%26b%20c", "a&b c", null)]
    public void The_id_and_the_button_are_read(string arguments, string id, string? action)
    {
        Assert.Equal((id, action), NotificationClicks.Read(arguments));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("awaui:")]
    [InlineData("awaui:action=save")]
    [InlineData("other:id=login-save-1")]
    public void Anything_else_is_no_click(string? arguments)
    {
        Assert.Null(NotificationClicks.Read(arguments));
    }

    /// <summary>The way Windows does it: by the registered class, within this process.</summary>
    [Fact]
    public void A_click_arrives_while_the_app_listens()
    {
        List<(string, string?)> clicks = [];
        var listener = new NotificationClicks(new NotificationName(_classes, "Veylo.Tests", _activator));
        listener.Listen((id, action) => clicks.Add((id, action)));

        Assert.Equal(0, Create(out var instance));
        try
        {
            var callback = (NotificationClicks.ICallback)new StrategyBasedComWrappers()
                .GetOrCreateObjectForComInstance(instance, CreateObjectFlags.UniqueInstance);
            callback.Activate("Veylo.Tests", "awaui:id=login-save-1&action=save", 0, 0);
            callback.Activate("Veylo.Tests", "something else", 0, 0);
        }
        finally
        {
            Marshal.Release(instance);
        }

        Assert.Equal([("login-save-1", "save")], clicks);

        listener.Dispose();
        listener.Dispose();
        Assert.Equal(NotRegistered, Create(out _));
    }

    [Fact]
    public void Notifications_left_from_before_go_when_the_app_starts_to_listen()
    {
        List<string?> removed = [];
        using var listener = new NotificationClicks(new NotificationName(_classes, "Veylo.Tests", _activator), removed.Add);

        listener.Listen((_, _) => { });
        listener.Listen((_, _) => { });
        listener.Close("login-save-1");

        Assert.Equal([null, "login-save-1"], removed);
    }

    int Create(out nint instance) =>
        CoCreateInstance(_activator, 0, 0x4, typeof(NotificationClicks.ICallback).GUID, out instance);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid id, nint outer, uint context, in Guid type, out nint instance);
}

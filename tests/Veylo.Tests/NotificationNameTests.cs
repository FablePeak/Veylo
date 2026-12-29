using System.Runtime.Versioning;
using Microsoft.Win32;
using Veylo.Desktop;

namespace Veylo.Tests;

/// <summary>In a key of its own, which goes again: nothing is registered with Windows.</summary>
[SupportedOSPlatform("windows")]
public sealed class NotificationNameTests : IDisposable
{
    readonly string _classes = @"Software\Veylo.Tests." + Guid.NewGuid().ToString("N");

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_classes, throwOnMissingSubKey: false);

    string? Value(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(_classes + @"\AppUserModelId\Veylo.Desktop");
        return key?.GetValue(name) as string;
    }

    [Fact]
    public void The_name_is_registered_and_taken_away_again()
    {
        var activator = Guid.NewGuid();
        var name = new NotificationName(_classes, "Veylo.Desktop", activator);

        name.Register();
        name.Register();
        Assert.Equal("Veylo", Value("DisplayName"));
        Assert.Equal(activator.ToString("B"), Value("CustomActivator"));

        name.Remove();
        name.Remove();
        Assert.Null(Value("DisplayName"));
    }
}

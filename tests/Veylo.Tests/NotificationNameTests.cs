using System.Runtime.Versioning;
using Microsoft.Win32;
using Veylo.Desktop;

namespace Veylo.Tests;

/// <summary>In a key of its own, which goes again: nothing is registered with Windows.</summary>
[SupportedOSPlatform("windows")]
public sealed class NotificationNameTests : IDisposable
{
    /// <summary>What Veylo 0.3.0 wrote.</summary>
    const string Old = "{6e7daacb-f2bb-4311-b92b-bf6833e4c291}";

    readonly string _classes = @"Software\Veylo.Tests." + Guid.NewGuid().ToString("N");
    readonly NotificationName _name;

    public NotificationNameTests() => _name = new NotificationName(_classes, "Veylo.Desktop");

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_classes, throwOnMissingSubKey: false);

    string KeyName => _classes + @"\AppUserModelId\Veylo.Desktop";

    string? Value(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyName);
        return key?.GetValue(name) as string;
    }

    void Register(string activator)
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyName);
        key.SetValue("DisplayName", "Veylo");
        key.SetValue("CustomActivator", activator);
    }

    [Fact]
    public void The_class_of_an_older_version_is_dropped_and_the_name_stays()
    {
        Register(Old);

        _name.DropOldActivator();
        _name.DropOldActivator();
        Assert.Null(Value("CustomActivator"));
        Assert.Equal("Veylo", Value("DisplayName"));
    }

    [Theory]
    [InlineData("{11111111-2222-3333-4444-555555555555}")]
    [InlineData("not an id")]
    public void Any_other_class_stays(string activator)
    {
        Register(activator);

        _name.DropOldActivator();
        Assert.Equal(activator, Value("CustomActivator"));
    }

    [Fact]
    public void Looking_for_an_older_version_registers_nothing()
    {
        _name.DropOldActivator();
        using var key = Registry.CurrentUser.OpenSubKey(KeyName);
        Assert.Null(key);
    }

    [Fact]
    public void The_name_is_taken_away_with_all_that_is_beside_it()
    {
        Register(Old);

        _name.Remove();
        _name.Remove();
        Assert.Null(Value("DisplayName"));
        Assert.Null(Value("CustomActivator"));
    }
}

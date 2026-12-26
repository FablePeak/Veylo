using System.Runtime.Versioning;
using Microsoft.Win32;
using Veylo.Desktop;

namespace Veylo.Tests;

[SupportedOSPlatform("windows")]
public sealed class RegistryTextTests
{
    /// <summary>Only reads: Windows itself keeps this value, as text with a name to expand.</summary>
    [Fact]
    public void A_value_with_a_variable_is_read_as_it_is_stored()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment");

        var text = RegistryText.Read(key, "windir");

        Assert.NotNull(text);
        Assert.Equal("%SystemRoot%", text.Value.Value, ignoreCase: true);
        Assert.True(text.Value.Expands);
    }

    [Fact]
    public void A_value_that_is_not_there_is_null()
    {
        using var key = Registry.LocalMachine.OpenSubKey("SOFTWARE");

        Assert.Null(RegistryText.Read(key, "Veylo test: no such value"));
        Assert.Null(RegistryText.Read(null, ""));
    }

    [Theory]
    [InlineData("\"%ProgramFiles%\\Bitwarden\\Bitwarden.exe\" \"%1\"", true)]
    [InlineData("\"C:\\Apps\\Bitwarden.exe\" \"%1\"", false)]
    [InlineData("", false)]
    public void The_backup_line_keeps_the_text_and_its_kind(string value, bool expands)
    {
        RegistryText? text = new RegistryText(value, expands);

        Assert.Equal(text, RegistryText.FromLine(RegistryText.ToLine(text)));
    }

    [Fact]
    public void The_backup_line_of_a_missing_value_is_empty()
    {
        Assert.Equal("", RegistryText.ToLine(null));
        Assert.Null(RegistryText.FromLine(""));
    }
}

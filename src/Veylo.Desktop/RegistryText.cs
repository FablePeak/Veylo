using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Veylo.Desktop;

/// <summary>
/// A text value of the registry as it is stored: names such as <c>%ProgramFiles%</c> are kept, and so is whether
/// Windows expands them. It can be put back exactly as it was.
/// </summary>
[SupportedOSPlatform("windows")]
readonly record struct RegistryText(string Value, bool Expands)
{
    /// <summary>Null when the value is not there or is not text.</summary>
    public static RegistryText? Read(RegistryKey? key, string name) =>
        key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string value
            ? new RegistryText(value, key.GetValueKind(name) == RegistryValueKind.ExpandString)
            : null;

    public void Write(RegistryKey key, string name) =>
        key.SetValue(name, Value, Expands ? RegistryValueKind.ExpandString : RegistryValueKind.String);

    /// <summary>One line of a backup file; empty for a value that was not there.</summary>
    public static string ToLine(RegistryText? text) =>
        text is { } found ? (found.Expands ? "E" : "S") + found.Value : "";

    public static RegistryText? FromLine(string line) =>
        line.Length == 0 ? null : new RegistryText(line[1..], line[0] == 'E');
}

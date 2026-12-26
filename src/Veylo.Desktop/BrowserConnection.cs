using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Veylo.Bridge;
using Veylo.Browser;
using Veylo.State;

namespace Veylo.Desktop;

/// <summary>The app's end of the pipe to the browser host.</summary>
[SupportedOSPlatform("windows")]
sealed class PipeBrowserChannel(string appFolder) : IBrowserChannel
{
    BridgeServer? _server;

    public bool Start(Func<byte[], CancellationToken, Task<byte[]>> answer)
    {
        _server?.Dispose();
        _server = BridgeServer.Start(BridgePipe.Name, Path.Combine(appFolder, NativeHost.HostFileName), answer);
        return _server is not null;
    }

    public void Stop()
    {
        _server?.Dispose();
        _server = null;
    }

    public void Dispose() => Stop();
}

/// <summary>The part of the registry of the signed-in user. Nothing is written for the whole computer.</summary>
[SupportedOSPlatform("windows")]
sealed class UserRegistry : IUserRegistry
{
    public string? Read(string key)
    {
        using var opened = Registry.CurrentUser.OpenSubKey(key);
        return opened?.GetValue(null) as string;
    }

    public void Write(string key, string value)
    {
        using var created = Registry.CurrentUser.CreateSubKey(key);
        created.SetValue(null, value, RegistryValueKind.String);
    }

    public void Delete(string key) => Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
}

/// <summary>The entry of the signed-in user's `Run` key, which Windows starts at sign-in.</summary>
[SupportedOSPlatform("windows")]
sealed class RunAtLogin(string program) : IStartAtLogin
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "Veylo";

    /// <summary>On only when the entry starts this copy of the program.</summary>
    public bool IsOn
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(Key);
            return string.Equals(run?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    public bool Set(bool on)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(Key);
            if (on) run.SetValue(Name, Command, RegistryValueKind.String);
            else run.DeleteValue(Name, throwOnMissingValue: false);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    string Command => "\"" + program + "\"";
}

static class ProgramFile
{
    /// <summary>What a program file says it is, such as "Google Chrome".</summary>
    public static string? Name(string path)
    {
        try
        {
            var about = FileVersionInfo.GetVersionInfo(path);
            return about.FileDescription ?? about.ProductName;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}

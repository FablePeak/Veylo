using System.Diagnostics;
using System.Runtime.Versioning;
using AwAUI.Platform;
using AwAUI.Win32;
using Microsoft.Win32;
using Veylo.Bridge;
using Veylo.Icons;
using Veylo.Services;
using Veylo.Updates;
using Veylo.Vault;

namespace Veylo.Desktop;

/// <summary>
/// What the uninstaller starts before it removes the program: takes back what Veylo registered with Windows and with
/// browsers and, when the user chose that, erases what it keeps on this computer. It opens no window.
/// </summary>
static class CleanUp
{
    public const string Argument = "--clean-up";
    public const string EraseArgument = "--erase";

    /// <returns>0 when all of it was done.</returns>
    public static int Run(bool erase)
    {
        if (!OperatingSystem.IsWindows()) return 1;
        var done = Try(LeaveWindows) & Try(LeaveBrowsers);
        if (erase) done &= Try(Erase);
        return done ? 0 : 1;
    }

    static bool Try(Action step)
    {
        try
        {
            step();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The other steps are still worth doing.
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    static void LeaveWindows()
    {
        if (VeyloApplication.ProgramPath is { } program && new RunAtLogin(program) is { IsOn: true } entry) entry.Set(false);
        VeyloApplication.NotificationName().Remove();
        VeyloApplication.Attachments().Clear();
    }

    [SupportedOSPlatform("windows")]
    static void LeaveBrowsers()
    {
        if (VeyloApplication.Registrar() is not { } registrar) return;
        // A browser keeps the host running as long as the extension is on, and with it the host's file.
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(registrar.HostPath)))
        {
            using (process)
            {
                if (!PeerProcess.IsSameFile(PeerProcess.PathOf(process.Id), registrar.HostPath)) continue;
                process.Kill();
                process.WaitForExit(5000);
            }
        }

        foreach (var browser in NativeHost.Browsers)
        {
            if (registrar.State(browser) == ConnectionState.Connected) registrar.Remove(browser);
        }
    }

    [SupportedOSPlatform("windows")]
    static void Erase()
    {
        if (new Win32Platform().GetService<SecureStorage>() is { } storage)
        {
            var secrets = new PlatformSecretStore(storage);
            Task.Run(async () =>
            {
                await new AccountStore(VeyloApplication.DataFolder, secrets, new DpapiProtector()).EraseAllAsync();
                await secrets.RemoveAsync(IconStore.KeyName);
            }).GetAwaiter().GetResult();
        }

        if (Directory.Exists(VeyloApplication.DataFolder)) Directory.Delete(VeyloApplication.DataFolder, recursive: true);
    }
}

/// <summary>The entry the installer made in the list of installed apps.</summary>
[SupportedOSPlatform("windows")]
static class Installed
{
    /// <summary>Made of the AppId in eng/installer.iss.</summary>
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{8D0C6B5E-6B0F-4C2B-9A53-2F1D7E94A6C1}_is1";

    /// <summary>After an update from within the app, the list shows the version that runs now.</summary>
    public static void NoteVersion(string program)
    {
        try
        {
            using var entry = Registry.CurrentUser.OpenSubKey(Key, writable: true);
            if (entry?.GetValue("InstallLocation") is string folder
                && string.Equals(Path.TrimEndingDirectorySeparator(folder), Path.GetDirectoryName(program), StringComparison.OrdinalIgnoreCase))
            {
                entry.SetValue("DisplayVersion", AppVersion.Current.ToString());
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Only the number in a list.
        }
    }
}

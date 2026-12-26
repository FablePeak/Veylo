using System.Runtime.Versioning;
using AwAUI.Platform;
using Microsoft.Win32;
using Veylo.Services;

namespace Veylo.Desktop;

/// <summary>
/// Single sign-on through the user's browser. Veylo takes the <c>bitwarden://</c> scheme for the time of the
/// sign-in only, then gives it back as it was. The next start cleans up if the app ended in between.
/// </summary>
[SupportedOSPlatform("windows")]
sealed class ProtocolSsoBrowser : ISsoBrowser
{
    const string SchemeKey = @"Software\Classes\bitwarden";
    const string CommandKey = SchemeKey + @"\shell\open\command";
    static readonly TimeSpan Patience = TimeSpan.FromMinutes(5);

    readonly PlatformServices _platform;
    readonly string _backup;

    public ProtocolSsoBrowser(PlatformServices platform, string dataFolder)
    {
        _platform = platform;
        _backup = Path.Combine(dataFolder, "sso-registration.txt");
        Restore();
    }

    static string Command => $"\"{System.Environment.ProcessPath}\" \"%1\"";

    public async Task<Uri> AuthorizeAsync(Uri authorizeUrl, CancellationToken cancel)
    {
        if (_platform.Get<IAppActivationService>() is not { } activation)
        {
            throw new InvalidOperationException("The app cannot receive the sign-in answer.");
        }

        var answer = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Received(AppActivationArgs args)
        {
            if (args.Uri is { Scheme: "bitwarden" } uri) answer.TrySetResult(uri);
        }

        activation.Activated += Received;
        try
        {
            Register();
            await _platform.Launcher.LaunchUriAsync(authorizeUrl);
            return await answer.Task.WaitAsync(Patience, cancel);
        }
        finally
        {
            activation.Activated -= Received;
            Restore();
        }
    }

    void Register()
    {
        var existed = Registry.CurrentUser.OpenSubKey(SchemeKey) is { } scheme && Close(scheme);
        using var previous = Registry.CurrentUser.OpenSubKey(CommandKey);
        var command = RegistryText.Read(previous, "");
        var delegated = RegistryText.Read(previous, "DelegateExecute");

        // Written first, so that a crash after this can still be undone.
        Directory.CreateDirectory(Path.GetDirectoryName(_backup)!);
        File.WriteAllLines(_backup, [existed ? "1" : "0", RegistryText.ToLine(command), RegistryText.ToLine(delegated)]);

        if (!existed)
        {
            using var created = Registry.CurrentUser.CreateSubKey(SchemeKey);
            created.SetValue("", "URL:bitwarden");
            created.SetValue("URL Protocol", "");
        }

        using var open = Registry.CurrentUser.CreateSubKey(CommandKey);
        open.SetValue("", Command);
        open.DeleteValue("DelegateExecute", throwOnMissingValue: false);
    }

    void Restore()
    {
        if (!File.Exists(_backup)) return;
        var lines = File.ReadAllLines(_backup);
        if (lines.Length == 3)
        {
            using var current = Registry.CurrentUser.OpenSubKey(CommandKey);

            // Another program that registered meanwhile keeps the scheme.
            if (current?.GetValue("") as string == Command)
            {
                current.Close();
                var command = RegistryText.FromLine(lines[1]);
                var delegated = RegistryText.FromLine(lines[2]);
                if (lines[0] == "0")
                {
                    Registry.CurrentUser.DeleteSubKeyTree(SchemeKey, throwOnMissingSubKey: false);
                }
                else if (command is null && delegated is null)
                {
                    Registry.CurrentUser.DeleteSubKeyTree(CommandKey, throwOnMissingSubKey: false);
                }
                else
                {
                    using var open = Registry.CurrentUser.CreateSubKey(CommandKey);
                    if (command is { } text) text.Write(open, "");
                    else open.DeleteValue("", throwOnMissingValue: false);
                    delegated?.Write(open, "DelegateExecute");
                }
            }
        }

        File.Delete(_backup);
    }

    static bool Close(RegistryKey key)
    {
        key.Dispose();
        return true;
    }
}

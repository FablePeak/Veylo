using System.Security.Cryptography;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.Icons;
using Veylo.Services;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.Desktop;

/// <summary>Builds the app's services and its window. With <c>--demo</c> nothing goes to the network or the disk.</summary>
sealed class VeyloApplication : Application
{
    protected override Node? CreateMainView()
    {
        var demo = System.Environment.GetCommandLineArgs().Contains("--demo");
        var model = new AppModel(demo ? DemoServices() : Services());
        model.Start();
        if (!demo) _ = LoadIconsAsync(model);
        return new RootPage { App = model };
    }

    protected override void ConfigureMainWindow(WindowOptions options)
    {
        options.Title = "Veylo";
        options.Size = new Size(1240, 820);
    }

    static AppServices DemoServices() => new() { DemoSources = [new SampleVaultSource(TimeProvider.System)] };

    static string DataFolder =>
        Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "Veylo");

    AppServices Services()
    {
        var settings = new SettingsStore(DataFolder);
        var saved = settings.Load();
        var trust = new ServerTrust(saved.TrustedCertificates);
        var sessions = new SessionServices
        {
            Store = new AccountStore(DataFolder, new PlatformSecretStore(Platform.SecureStorage)),
            MakeClient = (environment, headers) =>
                Connection.MakeClient(environment, saved.DeviceIdentifier, headers, saved.TrustedCertificates),
            MakeSocket = (environment, token, headers) => LiveSync.Connector(
                environment, token, Connection.Headers(headers), trust.ValidationCallback),
        };
        var sso = OperatingSystem.IsWindows() ? new ProtocolSsoBrowser(Platform, DataFolder) : null;
        return new AppServices { Sessions = sessions, Settings = settings, Sso = sso };
    }

    /// <summary>The icon cache needs a key from the Credential Manager, so icons start a moment after the window.</summary>
    async Task LoadIconsAsync(AppModel model)
    {
        try
        {
            var key = await IconKeyAsync(new PlatformSecretStore(Platform.SecureStorage));
            var trust = new ServerTrust(new SettingsStore(DataFolder).Load().TrustedCertificates);
            var handler = new SocketsHttpHandler { AllowAutoRedirect = false };
            if (trust.ValidationCallback is { } check) handler.SslOptions.RemoteCertificateValidationCallback = check;
            var http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(20),
                MaxResponseContentBufferSize = 512 * 1024,
            };

            model.Services.Icons = new IconStore(
                Path.Combine(DataFolder, "icons"),
                key,
                async (url, cancel) =>
                {
                    // No redirects: the icon comes from the account's own server or not at all.
                    using var response = await http.GetAsync(url, cancel);
                    return response.IsSuccessStatusCode ? await response.Content.ReadAsByteArrayAsync(cancel) : null;
                },
                () => model.ShowWebsiteIcons);
            model.Show(model.Phase);
        }
        catch (Exception)
        {
            // The app works without icons.
        }
    }

    /// <summary>The key of the icon cache, made on the first start.</summary>
    static async Task<byte[]> IconKeyAsync(ISecretStore secrets)
    {
        const string Name = "icon-cache-key";
        const int Bytes = 32;
        var key = new byte[Bytes];
        if (await secrets.GetAsync(Name, CancellationToken.None) is { } saved
            && Convert.TryFromBase64String(saved, key, out var length) && length == Bytes)
        {
            return key;
        }

        RandomNumberGenerator.Fill(key);
        await secrets.SetAsync(Name, Convert.ToBase64String(key), CancellationToken.None);
        return key;
    }
}

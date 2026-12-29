using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Veylo.Bridge;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

/// <summary>The framing and the relay of the browser host.</summary>
public sealed class HostRelayTests
{
    static byte[] Frame(string text, bool bigEndian = false)
    {
        var body = Encoding.UTF8.GetBytes(text);
        var frame = new byte[4 + body.Length];
        if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)body.Length);
        else BinaryPrimitives.WriteUInt32LittleEndian(frame, (uint)body.Length);
        body.CopyTo(frame, 4);
        return frame;
    }

    static async Task<List<JsonObject>> Run(byte[] input, Func<byte[], byte[]?> answer, string? origin = "o", string? browser = "b")
    {
        var output = new MemoryStream();
        await HostRelay.RunAsync(new MemoryStream(input), output, origin, browser,
            (request, _) => Task.FromResult(answer(request)));
        output.Position = 0;
        var replies = new List<JsonObject>();
        while (await Frames.ReadAsync(output, bigEndian: false, Frames.PipeLimit) is { } reply)
        {
            replies.Add((JsonObject)JsonNode.Parse(reply)!);
        }

        // Nothing but whole frames goes to the output.
        Assert.Equal(output.Length, output.Position);
        return replies;
    }

    [Fact]
    public async Task Messages_get_the_origin_and_the_browser_of_the_host_not_of_the_message()
    {
        var sent = new List<JsonObject>();
        var replies = await Run(
            [.. Frame("""{"command":"match","origin":"forged","browser":"forged"}"""), .. Frame("""{"command":"fill"}""")],
            request =>
            {
                sent.Add((JsonObject)JsonNode.Parse(request)!);
                return """{"ok":true}"""u8.ToArray();
            },
            "chrome-extension://abc/", @"C:\chrome.exe");

        Assert.Equal(2, replies.Count);
        Assert.Equal("chrome-extension://abc/", (string?)sent[0]["origin"]);
        Assert.Equal(@"C:\chrome.exe", (string?)sent[0]["browser"]);
        Assert.Equal("match", (string?)sent[0]["command"]);
    }

    [Fact]
    public async Task With_nothing_known_about_the_browser_the_message_says_nothing()
    {
        JsonObject? sent = null;
        await Run(Frame("""{"command":"match","browser":"forged","origin":"forged"}"""), request =>
        {
            sent = (JsonObject)JsonNode.Parse(request)!;
            return """{"ok":true}"""u8.ToArray();
        }, null, null);

        Assert.False(sent!.ContainsKey("browser"));
        Assert.False(sent.ContainsKey("origin"));
    }

    [Fact]
    public async Task An_app_that_does_not_listen_is_reported_as_not_running()
    {
        var reply = Assert.Single(await Run(Frame("""{"command":"match"}"""), _ => null));
        Assert.False((bool)reply["ok"]!);
        Assert.Equal("app_not_running", (string?)reply["code"]);
    }

    [Fact]
    public async Task An_unreadable_message_is_answered_and_not_passed_on()
    {
        var reply = Assert.Single(await Run(Frame("[1]"), _ => throw new InvalidOperationException()));
        Assert.False((bool)reply["ok"]!);
    }

    [Theory]
    [InlineData(new byte[] { 0, 0, 0, 0 })]
    [InlineData(new byte[] { 1, 0, 16, 0, 1 })]
    [InlineData(new byte[] { 9, 0, 0, 0, 1, 2 })]
    [InlineData(new byte[] { 1, 0 })]
    public async Task A_broken_or_oversized_frame_ends_the_host(byte[] input) =>
        Assert.Empty(await Run(input, _ => throw new InvalidOperationException()));

    [Fact]
    public void A_reply_over_the_browsers_limit_loses_its_icons()
    {
        var icon = new string('A', 200_000);
        var rows = string.Join(",", Enumerable.Range(0, 8).Select(i => $$"""{"id":"{{i}}","name":"n","icon":"{{icon}}"}"""));
        var reply = Encoding.UTF8.GetBytes($$"""{"ok":true,"rows":[{{rows}}]}""");

        var fitted = HostRelay.Fit(reply);

        Assert.True(fitted.Length <= Frames.BrowserReplyLimit);
        var answer = (JsonObject)JsonNode.Parse(fitted)!;
        Assert.Equal(8, ((JsonArray)answer["rows"]!).Count);
        Assert.False(((JsonObject)answer["rows"]![0]!).ContainsKey("icon"));

        var huge = Encoding.UTF8.GetBytes($$"""{"ok":true,"value":"{{new string('A', 2_000_000)}}"}""");
        Assert.False((bool)JsonNode.Parse(HostRelay.Fit(huge))!["ok"]!);
    }
}

sealed class FakeRegistry : IUserRegistry
{
    public Dictionary<string, string> Keys { get; } = [with(StringComparer.OrdinalIgnoreCase)];

    public string? Read(string key) => Keys.GetValueOrDefault(key);

    public void Write(string key, string value) => Keys[key] = value;

    public void Delete(string key) => Keys.Remove(key);
}

/// <summary>Registering the host with a browser, and taking it away.</summary>
public sealed class NativeHostTests : IDisposable
{
    const string ChromeKey = @"Software\Google\Chrome\NativeMessagingHosts\io.github.fablepeak.veylo";

    readonly TemporaryFolder _folder = new();
    readonly FakeRegistry _registry = new();

    public void Dispose() => _folder.Dispose();

    BrowserRegistrar Registrar(string? folder = null) => new(_registry, folder ?? _folder.Path);

    static ConnectableBrowser Browser(string id) => NativeHost.Browsers.Single(browser => browser.Id == id);

    static JsonObject Manifest(BrowserFamily family) =>
        (JsonObject)JsonNode.Parse(NativeHost.Manifest(family, @"C:\Veylo\Veylo.BrowserHost.exe"))!;

    [Fact]
    public void The_chromium_manifest_allows_our_extensions_only()
    {
        var manifest = Manifest(BrowserFamily.Chromium);
        Assert.Equal(NativeHost.Name, (string?)manifest["name"]);
        Assert.Equal("stdio", (string?)manifest["type"]);
        Assert.Equal(@"C:\Veylo\Veylo.BrowserHost.exe", (string?)manifest["path"]);
        Assert.Equal(
            NativeHost.ChromiumExtensionIds.Select(id => $"chrome-extension://{id}/"),
            ((JsonArray)manifest["allowed_origins"]!).Select(origin => (string?)origin));
        Assert.Contains(NativeHost.ChromeExtensionId, NativeHost.ChromiumExtensionIds);
        Assert.Equal(NativeHost.ChromiumExtensionIds.Count, NativeHost.ChromiumExtensionIds.Distinct().Count());
        // An ID is 32 letters from a to p. A browser ignores the whole manifest when an origin is malformed.
        Assert.All(NativeHost.ChromiumExtensionIds, id => Assert.Matches("^[a-p]{32}$", id));
        Assert.False(manifest.ContainsKey("allowed_extensions"));
    }

    [Fact]
    public void The_firefox_manifest_names_the_add_on()
    {
        var manifest = Manifest(BrowserFamily.Firefox);
        Assert.Equal(NativeHost.FirefoxExtensionId, (string?)Assert.Single((JsonArray)manifest["allowed_extensions"]!));
        Assert.False(manifest.ContainsKey("allowed_origins"));
    }

    [Fact]
    public void Every_browser_has_its_own_key_under_native_messaging_hosts()
    {
        Assert.Equal(NativeHost.Browsers.Count, NativeHost.Browsers.Select(browser => browser.RegistryPath).Distinct().Count());
        Assert.All(NativeHost.Browsers, browser => Assert.EndsWith("NativeMessagingHosts", browser.RegistryPath));
        Assert.All(NativeHost.Browsers, browser => Assert.StartsWith(@"Software\", browser.RegistryPath));
    }

    [Fact]
    public void Nothing_is_written_until_a_browser_is_connected()
    {
        var registrar = Registrar();
        Assert.All(NativeHost.Browsers, browser => Assert.Equal(ConnectionState.NotConnected, registrar.State(browser)));
        Assert.False(registrar.IsAnyConnected());
        Assert.Empty(_registry.Keys);
        Assert.Empty(Directory.GetFiles(_folder.Path));
    }

    [Fact]
    public void Connect_writes_the_manifest_beside_the_app_and_points_the_browser_at_it()
    {
        var registrar = Registrar();
        registrar.Connect(Browser("chrome"));

        var manifest = Assert.Single(_registry.Keys);
        Assert.Equal(ChromeKey, manifest.Key);
        Assert.Equal(Path.Combine(_folder.Path, NativeHost.ManifestFileName(BrowserFamily.Chromium)), manifest.Value);
        Assert.Equal(registrar.HostPath, (string?)JsonNode.Parse(File.ReadAllBytes(manifest.Value))!["path"]);
        Assert.Equal(ConnectionState.Connected, registrar.State(Browser("chrome")));
        Assert.True(registrar.IsAnyConnected());
    }

    [Fact]
    public void An_app_that_carries_the_host_puts_it_beside_itself_and_takes_it_away_again()
    {
        var registrar = new BrowserRegistrar(_registry, _folder.Path, host: () => [1, 2, 3]);
        Assert.True(registrar.HasHost);
        Assert.False(File.Exists(registrar.HostPath));

        registrar.Connect(Browser("chrome"));
        registrar.Connect(Browser("firefox"));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(registrar.HostPath));

        registrar.Remove(Browser("chrome"));
        Assert.True(File.Exists(registrar.HostPath));
        registrar.Remove(Browser("firefox"));
        Assert.Empty(Directory.GetFiles(_folder.Path));
    }

    [Fact]
    public void After_an_update_or_under_a_new_name_connected_browsers_get_the_host_that_belongs_to_the_app()
    {
        new BrowserRegistrar(_registry, _folder.Path, host: () => [1]).Connect(Browser("chrome"));
        new BrowserRegistrar(_registry, _folder.Path, host: () => [2]).Refresh();
        Assert.Equal([2], File.ReadAllBytes(Path.Combine(_folder.Path, NativeHost.HostFileName)));

        var renamed = new BrowserRegistrar(_registry, _folder.Path, "Veylo-1.2.3-win-x64.exe", () => [2]);
        renamed.Refresh();
        Assert.Equal("Veylo-1.2.3-win-x64.BrowserHost.exe", Path.GetFileName(renamed.HostPath));
        Assert.Equal([2], File.ReadAllBytes(renamed.HostPath));
        Assert.Equal(renamed.HostPath, (string?)JsonNode.Parse(File.ReadAllBytes(_registry.Keys[ChromeKey]))!["path"]);
    }

    [Fact]
    public void Without_a_connected_browser_a_refresh_writes_nothing()
    {
        new BrowserRegistrar(_registry, _folder.Path, host: () => [1]).Refresh();
        Assert.Empty(Directory.GetFiles(_folder.Path));
    }

    [Theory]
    [InlineData("Veylo.Desktop.exe", "Veylo.BrowserHost.exe")]
    [InlineData("Veylo-0.1.0-win-x64.exe", "Veylo-0.1.0-win-x64.BrowserHost.exe")]
    [InlineData("Veylo.Desktop (1).exe", "Veylo.Desktop (1).BrowserHost.exe")]
    public void The_host_and_the_app_find_each_other_by_name(string app, string host)
    {
        Assert.Equal(host, NativeHost.HostFileFor(app));
        Assert.Equal(app, NativeHost.AppFileFor(host));
    }

    [Fact]
    public void A_registration_of_a_copy_elsewhere_is_told_apart()
    {
        Registrar().Connect(Browser("chrome"));
        var other = Registrar(Path.Combine(_folder.Path, "moved"));

        Assert.Equal(ConnectionState.OtherCopy, other.State(Browser("chrome")));
        Assert.False(other.IsAnyConnected());
    }

    [Fact]
    public void Remove_takes_the_key_and_the_manifest_goes_with_the_last_of_its_family()
    {
        var registrar = Registrar();
        registrar.Connect(Browser("chrome"));
        registrar.Connect(Browser("edge"));
        registrar.Connect(Browser("firefox"));
        var shared = Path.Combine(_folder.Path, NativeHost.ManifestFileName(BrowserFamily.Chromium));

        registrar.Remove(Browser("chrome"));
        Assert.True(File.Exists(shared));
        Assert.DoesNotContain(ChromeKey, _registry.Keys);

        registrar.Remove(Browser("edge"));
        Assert.False(File.Exists(shared));
        Assert.Single(_registry.Keys);
        Assert.True(File.Exists(Path.Combine(_folder.Path, NativeHost.ManifestFileName(BrowserFamily.Firefox))));
    }
}

/// <summary>The extension and the app have to name each other the same way.</summary>
public sealed class ExtensionAgreementTests
{
    static string Read(string file)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Veylo.slnx"))) folder = folder.Parent;
        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine(folder.FullName, "extension", file));
    }

    [Fact]
    public void The_extension_calls_our_host() =>
        Assert.Contains($"const HOST = '{NativeHost.Name}';", Read(Path.Combine("entrypoints", "background.ts")));

    [Fact]
    public void The_host_manifest_names_the_ids_the_extension_has()
    {
        var config = Read("wxt.config.ts");
        Assert.Contains($"id: '{NativeHost.FirefoxExtensionId}'", config);

        // A browser derives the ID from the public key: the first 16 bytes of its hash, written with the letters a to p.
        var key = Regex.Match(config, @"key: '([A-Za-z0-9+/=]+)'").Groups[1].Value;
        var hash = SHA256.HashData(Convert.FromBase64String(key));
        var id = string.Concat(hash.Take(16).SelectMany(one => new[] { (char)('a' + (one >> 4)), (char)('a' + (one & 15)) }));
        Assert.Equal(NativeHost.ChromeExtensionId, id);
    }

    [Fact]
    public void The_extension_has_no_private_key() => Assert.DoesNotContain("PRIVATE KEY", Read("wxt.config.ts"));
}

/// <summary>Which name an approval shows, and what remembers it.</summary>
public sealed class BrowserIdentityTests
{
    [Fact]
    public void Two_browsers_never_share_a_grant()
    {
        Assert.Equal(@"browser:c:\a\chrome.exe", BrowserIdentity.GrantKey(@"C:\a\Chrome.exe"));
        Assert.NotEqual(BrowserIdentity.GrantKey(@"C:\a\chrome.exe"), BrowserIdentity.GrantKey(@"C:\b\chrome.exe"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Without_a_program_the_key_stays_in_its_namespace(string? path)
    {
        Assert.Equal("browser:unknown", BrowserIdentity.GrantKey(path));
        Assert.Null(BrowserIdentity.DisplayName(path, _ => "Google Chrome"));
    }

    [Fact]
    public void A_path_too_long_to_be_one_does_not_count() =>
        Assert.Equal("browser:unknown", BrowserIdentity.GrantKey(new string('a', 2000)));

    [Theory]
    [InlineData(@"C:\x\chrome.exe", "Google Chrome")]
    [InlineData(@"C:\x\brave.exe", "Brave")]
    [InlineData(@"C:\x\firefox.exe", "Firefox")]
    [InlineData(@"C:\x\msedge.exe", "Microsoft Edge")]
    [InlineData(@"C:\x\other.exe", null)]
    public void Common_browsers_are_known_by_their_file(string path, string? title) =>
        Assert.Equal(title, BrowserIdentity.KnownTitle(path));

    [Fact]
    public void The_name_the_file_gives_comes_first_then_the_known_title_then_the_file()
    {
        Assert.Equal("Brave Browser", BrowserIdentity.DisplayName(@"C:\x\brave.exe", _ => "Brave Browser"));
        Assert.Equal("Google Chrome", BrowserIdentity.DisplayName(@"C:\x\chrome.exe", _ => "  "));
        Assert.Equal("other.exe", BrowserIdentity.DisplayName(@"C:\x\other.exe", _ => null));
    }

    [Theory]
    [InlineData(@"C:\x\msedge.exe", null, "edge")]
    [InlineData(@"C:\x\Vivaldi.exe", " ", "vivaldi")]
    [InlineData(@"C:\x\chrome.exe", "Google Chrome", "chrome")]
    [InlineData(@"C:\x\chrome.exe", "Google Chrome Beta", "chrome")]
    [InlineData(@"C:\x\chrome.exe", "Chromium", "chromium")]
    [InlineData(@"C:\x\brave.exe", "Brave Browser", "brave")]
    [InlineData(@"C:\x\firefox.exe", "Firefox", "firefox")]
    [InlineData(@"C:\x\chrome.exe", "Another browser", null)]
    [InlineData(@"C:\x\other.exe", "Bravery", null)]
    [InlineData(@"C:\x\Brave other.exe", null, null)]
    [InlineData("  ", "Google Chrome", null)]
    [InlineData(null, "Google Chrome", null)]
    public void A_program_is_matched_to_a_browser_that_can_be_connected(string? path, string? named, string? id) =>
        Assert.Equal(id, BrowserIdentity.Connectable(path, _ => named)?.Id);

    [Theory]
    [InlineData("chrome", "chrome://extensions")]
    [InlineData("edge", "edge://extensions")]
    [InlineData("chromium", "chrome://extensions")]
    [InlineData("brave", "brave://extensions")]
    [InlineData("vivaldi", "vivaldi://extensions")]
    public void Each_Chromium_browser_has_its_own_address_for_its_extensions(string id, string page) =>
        Assert.Equal(page, NativeHost.ExtensionsPage(NativeHost.Browsers.Single(browser => browser.Id == id)));
}

/// <summary>The pipe between host and app, with this test process at both ends.</summary>
[SupportedOSPlatform("windows")]
public sealed class BridgePipeTests
{
    readonly string _name = "veylo.test." + Guid.NewGuid().ToString("N");
    readonly string _self = Environment.ProcessPath!;

    static Task<byte[]> Echo(byte[] request, CancellationToken cancellationToken) =>
        Task.FromResult<byte[]>([.. "re:"u8, .. request]);

    [Fact]
    public async Task A_request_is_answered()
    {
        using var server = BridgeServer.Start(_name, _self, Echo);
        Assert.NotNull(server);

        for (var i = 0; i < 3; i++)
        {
            var reply = await BridgePipe.SendAsync(_name, _self, Encoding.UTF8.GetBytes("hello " + i));
            Assert.Equal("re:hello " + i, Encoding.UTF8.GetString(reply!));
        }
    }

    [Fact]
    public async Task Another_program_at_either_end_gets_nothing()
    {
        var asked = 0;
        using var server = BridgeServer.Start(_name, @"C:\Windows\notepad.exe", (request, _) =>
        {
            asked++;
            return Task.FromResult(request);
        });

        Assert.Null(await BridgePipe.SendAsync(_name, _self, "x"u8.ToArray()));
        Assert.Null(await BridgePipe.SendAsync(_name, @"C:\Windows\notepad.exe", "x"u8.ToArray()));
        Assert.Equal(0, asked);
    }

    [Fact]
    public void A_name_already_taken_is_not_shared()
    {
        using var first = BridgeServer.Start(_name, _self, Echo);
        using var second = BridgeServer.Start(_name, _self, Echo);
        Assert.NotNull(first);
        Assert.Null(second);
    }

    [Fact]
    public async Task Clients_that_leave_at_once_do_not_stop_the_answers()
    {
        using var server = BridgeServer.Start(_name, _self, Echo);
        Assert.NotNull(server);

        // Threads of their own: waiting on the pool's threads would leave the server none to answer with.
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Factory.StartNew(() =>
        {
            for (var i = 0; i < 100; i++)
            {
                using var client = new NamedPipeClientStream(".", _name, PipeDirection.InOut);
                client.Connect(10_000);
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)));

        var reply = await BridgePipe.SendAsync(_name, _self, "x"u8.ToArray());
        Assert.Equal("re:x", Encoding.UTF8.GetString(reply!));
    }

    [Fact]
    public async Task With_no_app_the_answer_is_nothing() =>
        Assert.Null(await BridgePipe.SendAsync(_name, _self, "x"u8.ToArray()));
}

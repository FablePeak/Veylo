// Started by a browser for the Veylo extension. It passes each message to the running app and the answer back, and
// nothing else: it never starts the app, holds no secret, and writes only answers to standard output.
using System.Runtime.Versioning;
using Veylo.Bridge;

// Browsers, the pipe and the registry are those of Windows.
[assembly: SupportedOSPlatform("windows")]

// Chromium passes the extension's origin; Firefox passes the manifest's path and then the extension's id.
var origin = args.FirstOrDefault(arg => arg.StartsWith("chrome-extension://", StringComparison.Ordinal))
    ?? (args.Length >= 2 ? args[1] : null);
var browser = PeerProcess.StartedBy(Environment.ProcessId);
var app = Path.Combine(
    AppContext.BaseDirectory, NativeHost.AppFileFor(Path.GetFileName(Environment.ProcessPath) ?? NativeHost.HostFileName));
var pipe = BridgePipe.Name;

using var input = Console.OpenStandardInput();
using var output = Console.OpenStandardOutput();
try
{
    await HostRelay.RunAsync(
        input, output, origin, browser, (request, cancel) => BridgePipe.SendAsync(pipe, app, request, cancel));
    return 0;
}
catch (IOException)
{
    // The browser closed the pipe.
    return 1;
}

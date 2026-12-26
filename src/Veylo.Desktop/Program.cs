using AwAUI;
using AwAUI.Desktop;
using Veylo.Desktop;

if (args is [CleanUp.Argument, ..]) return CleanUp.Run(erase: args.Contains(CleanUp.EraseArgument));

// The installer asks to close Veylo while this is there (AppMutex in eng/installer.iss).
using var running = new Mutex(initiallyOwned: false, "Veylo.Running");

// The version before an update closes first: until then it would answer for the running app.
RunningProgram.WaitForOld(args);

var demo = args.Contains("--demo");
var builder = AwAppBuilder.Create();

// A second start hands its bitwarden:// address to the running app. The demo stays on its own.
if (!demo) builder = builder.UseSingleInstance("Veylo");

return builder.Run<VeyloApplication>(args);

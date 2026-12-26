using AwAUI;
using AwAUI.Desktop;
using Veylo.Desktop;

var demo = args.Contains("--demo");
var builder = AwAppBuilder.Create();

// A second start hands its bitwarden:// address to the running app. The demo stays on its own.
if (!demo) builder = builder.UseSingleInstance("Veylo");

return builder.Run<VeyloApplication>(args);

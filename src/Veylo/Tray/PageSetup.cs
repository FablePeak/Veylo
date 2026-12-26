using AwAUI.Platform;
using AwAUI.Themes.Fluent;
using AwAUI.UI;
using Veylo.Services;
using Veylo.State;

namespace Veylo.Tray;

/// <summary>What the page of every window of the app needs: the compact theme and the clipboard that conceals.</summary>
public static class PageSetup
{
    public static void Apply(UIRoot root, PlatformServices platform, AppModel app)
    {
        FluentTheme.SetCompact(root, true);
        app.Services.Clipboard ??= new PlatformClipboardAccess(platform.Clipboard);
        if (root.Input.Clipboard is { } clipboard and not CopyingClipboard)
        {
            root.Input.Clipboard = new CopyingClipboard(clipboard, app.CopyAsync);
        }
    }
}

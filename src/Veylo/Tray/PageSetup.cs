using System.ComponentModel;
using AwAUI.Platform;
using AwAUI.Themes.Fluent;
using AwAUI.UI;
using Veylo.Services;
using Veylo.State;

namespace Veylo.Tray;

/// <summary>What the page of every window of the app needs: the compact theme and the clipboard that conceals.</summary>
public static class PageSetup
{
    /// <summary>Dispose what is returned when the page goes away.</summary>
    public static IDisposable Apply(UIRoot root, PlatformServices platform, AppModel app)
    {
        FluentTheme.SetCompact(root, true);
        app.Services.Clipboard ??= new PlatformClipboardAccess(platform.Clipboard);
        if (root.Input.Clipboard is { } clipboard and not CopyingClipboard)
        {
            root.Input.Clipboard = new CopyingClipboard(clipboard, app.CopyAsync);
        }

        return new Motion(root, platform.Get<IReducedMotionPreference>(), app);
    }

    /// <summary>Less movement when Windows or the app's own setting asks for it.</summary>
    sealed class Motion : IDisposable
    {
        readonly UIRoot _root;
        readonly IReducedMotionPreference? _system;
        readonly AppModel _app;

        public Motion(UIRoot root, IReducedMotionPreference? system, AppModel app)
        {
            (_root, _system, _app) = (root, system, app);
            app.PropertyChanged += OnAppChanged;
            if (system is not null) system.PrefersReducedMotionChanged += OnSystemChanged;
            Set();
        }

        public void Dispose()
        {
            _app.PropertyChanged -= OnAppChanged;
            if (_system is not null) _system.PrefersReducedMotionChanged -= OnSystemChanged;
        }

        void OnAppChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(AppModel.Revision)) Set();
        }

        // AwAUI applies the system's choice itself; this runs after it and puts the app's choice back.
        void OnSystemChanged(bool reduced) => Set();

        void Set() => _root.Host?.Pipeline.SetPrefersReducedMotion(
            _app.ReduceMotion || (_system?.PrefersReducedMotion ?? false));
    }
}

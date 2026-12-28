using System.ComponentModel;
using AwAUI.Platform;
using AwAUI.Themes.Fluent;
using AwAUI.UI;
using Veylo.Services;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.Tray;

/// <summary>What the page of every window of the app needs: the compact theme, a wheel that glides and the clipboard that conceals.</summary>
public static class PageSetup
{
    // AwAUI alone ends a fine turn of the wheel within 16 to 50 ms, which can be the whole way in one frame.
    static readonly ScrollAnimation Glide = new(TimeSpan.FromMilliseconds(240), ScrollEasing.EaseOut);

    /// <summary>Dispose what is returned when the page goes away.</summary>
    public static IDisposable Apply(UIRoot root, PlatformServices platform, AppModel app)
    {
        FluentTheme.SetCompact(root, true);
        app.Services.Clipboard ??= new PlatformClipboardAccess(platform.Clipboard);
        if (root.Input.Clipboard is { } clipboard and not CopyingClipboard)
        {
            root.Input.Clipboard = new CopyingClipboard(clipboard, app.CopyAsync);
        }

        return new Look(root, platform, app);
    }

    // Whether Windows or the app's own setting asks for less movement.
    static bool IsStill(PlatformServices platform, AppModel app) =>
        app.ReduceMotion || platform.Get<IReducedMotionPreference>() is { PrefersReducedMotion: true };

    /// <summary>
    /// The colours the app is set to, and less movement when Windows or the app's own setting asks for it.
    /// The high contrast of Windows goes before the colours of the app.
    /// </summary>
    sealed class Look : IDisposable
    {
        readonly UIRoot _root;
        readonly PlatformServices _platform;
        readonly IReducedMotionPreference? _system;
        readonly IAppearancePreference? _colors;
        readonly AppModel _app;

        public Look(UIRoot root, PlatformServices platform, AppModel app)
        {
            (_root, _platform, _app) = (root, platform, app);
            _system = platform.Get<IReducedMotionPreference>();
            _colors = platform.Get<IAppearancePreference>();
            app.PropertyChanged += OnAppChanged;
            if (_system is not null) _system.PrefersReducedMotionChanged += OnSystemChanged;
            if (_colors is not null)
            {
                _colors.PrefersDarkChanged += OnColorsChanged;
                app.SetSystemDark(_colors.PrefersDark);
            }

            Set();
        }

        public void Dispose()
        {
            _app.PropertyChanged -= OnAppChanged;
            if (_system is not null) _system.PrefersReducedMotionChanged -= OnSystemChanged;
            if (_colors is not null) _colors.PrefersDarkChanged -= OnColorsChanged;
        }

        void OnAppChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(AppModel.Revision)) Set();
        }

        // AwAUI applies the system's choice itself; this runs after it and puts the app's choice back.
        void OnSystemChanged(bool reduced) => Set();

        void OnColorsChanged(bool dark)
        {
            _app.SetSystemDark(dark);
            Set();
        }

        void Set()
        {
            if (_root.Host?.Pipeline is { } pipeline)
            {
                var still = IsStill(_platform, _app);
                pipeline.SetPrefersReducedMotion(still);
                pipeline.WheelAnimation = pipeline.PreciseWheelAnimation = still ? null : Glide;
            }

            FluentTheme.SetVariant(_root, _platform.Settings?.HighContrast == true ? FluentThemeVariant.System : _app.Theme switch
            {
                ColorTheme.Light => FluentThemeVariant.Light,
                ColorTheme.Dark => FluentThemeVariant.Dark,
                _ => FluentThemeVariant.System,
            });
        }
    }
}

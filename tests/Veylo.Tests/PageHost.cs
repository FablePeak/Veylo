using System.Collections.Concurrent;
using AwAUI;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.Text.Testing;
using AwAUI.Themes.Fluent;
using AwAUI.UI;
using Veylo.State;
using Veylo.ViewModels;

namespace Veylo.Tests;

/// <summary>The real page in a window with no screen, driven through pointer and text input.</summary>
sealed class PageHost : IDisposable
{
    readonly SynchronizationContext? _previous = SynchronizationContext.Current;
    readonly Queue _queue = new();
    readonly HeadlessPlatform _platform = new();
    // The page's time passes only in Wait and WaitFor. AwAUI's own clock is the real one, even without a screen: on a
    // busy computer a single slow frame would skip a whole animation.
    readonly ManualUIClock _clock = new();
    readonly HeadlessWindow _window;
    readonly UIHost _host;

    /// <param name="motion">With it, what closes stays drawn until it has faded out. Without, it is gone at once.</param>
    public PageHost(AppModel app, Component? page = null, bool motion = false)
    {
        _platform.ReducedMotionPreference.PrefersReducedMotion = !motion;
        // Continuations of the app's background work run here, on the test's thread, when it settles.
        SynchronizationContext.SetSynchronizationContext(_queue);
        App = app;
        _window = (HeadlessWindow)_platform.CreateWindow(new WindowOptions { Size = new Size(1240, 820) });
        // As on Windows, where the bar takes room of its own.
        _window.ScrollbarStyle = ScrollbarStyle.Classic;
        _host = new UIHost(_window, new SoftwareRenderBackend(), new TestTextEngine(), _platform.Dispatcher);
        _host.Root.Clock = _clock;
        _host.UseFluentTheme();
        _host.Mount(page ?? new RootPage { App = app });
        Settle();
    }

    public AppModel App { get; }

    public HeadlessPlatform Platform => _platform;

    public HeadlessWindow Window => _window;

    TimeSpan _pointerTime = TimeSpan.FromSeconds(1);

    static Point Center(Element element)
    {
        var box = element.GetBoundingClientRect();
        return new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
    }

    public void Pointer(RawPointerEventType type, Point at, PointerButtons changed, PointerButtons held, KeyModifiers modifiers = KeyModifiers.None)
    {
        _pointerTime += TimeSpan.FromSeconds(1);
        var raw = new RawPointerEvent(type, PointerType.Mouse, 1, at, changed, held, modifiers, _pointerTime, 0.5f, 0, 0, false);
        _window.SendPointer(in raw);
        Settle();
    }

    /// <summary>A click with keys held, as for adding a row to the selection.</summary>
    public void Click(Element element, KeyModifiers modifiers)
    {
        var at = Center(element);
        Pointer(RawPointerEventType.Down, at, PointerButtons.Left, PointerButtons.Left, modifiers);
        Pointer(RawPointerEventType.Up, at, PointerButtons.Left, PointerButtons.None, modifiers);
    }

    /// <summary>Presses on one element and moves to another without letting go.</summary>
    public void Drag(Element from, Element to)
    {
        var at = Center(from);
        Pointer(RawPointerEventType.Down, at, PointerButtons.Left, PointerButtons.Left);
        Pointer(RawPointerEventType.Move, new Point(at.X + 30, at.Y + 12), PointerButtons.None, PointerButtons.Left);
        MoveTo(to);
    }

    /// <summary>Moves the held pointer over an element.</summary>
    public void MoveTo(Element to) => Pointer(RawPointerEventType.Move, Center(to), PointerButtons.None, PointerButtons.Left);

    public void LetGo(Element over) => Pointer(RawPointerEventType.Up, Center(over), PointerButtons.Left, PointerButtons.None);

    /// <summary>Holds the dragged data over an element, then lets it go there.</summary>
    public DragDropEffects Drop(Element target, DataTransfer data)
    {
        var at = Center(target);
        _window.SendDragEnter(data, at, DragDropEffects.Move, KeyModifiers.None);
        _window.SendDragOver(data, at, DragDropEffects.Move, KeyModifiers.None);
        var effect = _window.SendDrop(data, at, DragDropEffects.Move, KeyModifiers.None);
        Settle();
        return effect;
    }

    /// <summary>Opens the menu of a drop-down button and clicks one of its entries.</summary>
    public void Choose(string id, string entry)
    {
        var host = ById(id);
        Click(Descendants(host).Prepend(host).First(e => e.Tag == "button"));
        Click(All().Last(e => e.Role == Role.MenuItem && e.TextContent.Trim() == entry));
    }

    /// <summary>Opens a combo box and picks one of its entries.</summary>
    public void Pick(string id, string entry)
    {
        var host = ById(id);
        Click(Descendants(host).Prepend(host).First(e => e.Role == Role.ComboBox));
        Click(All().Last(e => e.Role == Role.Option && e.TextContent.Trim() == entry));
    }

    /// <summary>Opens Settings from the vault or the sign-in screen, on the page of that name.</summary>
    public void OpenSettings(SettingsSection section)
    {
        Click("settings");
        Click("tab-" + section);
    }

    public bool IsDisabled(string id)
    {
        var host = ById(id);
        return Descendants(host).Prepend(host).Any(e => e.IsDisabled);
    }

    /// <summary>Selects one row, then adds the others with Ctrl.</summary>
    public void Select(string first, params string[] more)
    {
        Select(first);
        foreach (var name in more) Click(Cell(name), KeyModifiers.Control);
    }

    /// <summary>Lets exactly that much time pass for the page's own clock, in steps no longer than a frame.</summary>
    public void Wait(TimeSpan time)
    {
        for (var left = time; left > TimeSpan.Zero; left -= _platform.FrameInterval)
        {
            _clock.Advance(left < _platform.FrameInterval ? left : _platform.FrameInterval);
            Settle();
        }
    }

    public Element Cell(string name) => Rows().Select(FirstCell).Single(cell => cell.TextContent.Trim() == name);

    public string Text => _host.Root.RootElement.TextContent;

    /// <summary>The window as AwAUI draws it, for what the elements do not say.</summary>
    public UIHost Host => _host;

    public void Dispose()
    {
        _host.Dispose();
        App.DisposeAsync().AsTask().GetAwaiter().GetResult();
        SynchronizationContext.SetSynchronizationContext(_previous);
    }

    /// <summary>Shows what has changed. No time passes for the page meanwhile.</summary>
    public void Settle()
    {
        // Without it, the app's work would go on beside the page, on another thread. An async helper that opens the
        // page loses it when it returns.
        Assert.Same(_queue, SynchronizationContext.Current);
        _queue.Run();
        _platform.RunFrame();
        _host.Root.RunUntilIdle();
        _platform.RunFrame();
    }

    /// <summary>Lets frames pass until background work, such as a key derivation, has had its effect.</summary>
    public void WaitFor(Func<bool> condition)
    {
        var done = SpinWait.SpinUntil(
            () =>
            {
                Wait(_platform.FrameInterval);
                return condition();
            },
            TimeSpan.FromSeconds(30));
        Assert.True(done, "The page did not get there. It shows: " + Text);
    }

    public void Click(Element element)
    {
        _host.Root.Input.Click(element);
        Settle();
    }

    public void Click(string id) => Click(ById(id));

    public void Type(string id, string text)
    {
        ById(id).Focus();
        _window.TypeText(text);
        Settle();
    }

    public IEnumerable<Element> All() => Descendants(_host.Root.RootElement);

    public static IEnumerable<Element> Descendants(Element element) =>
        element.Children.SelectMany(child => Descendants(child).Prepend(child));

    public Element ById(string id) => All().Single(e => e.Id == id);

    /// <summary>An entry of the sidebar by its name, without the number behind it.</summary>
    public Element Entry(string name) => All().First(e => e.Role == Role.TreeItem && NameOfEntry(e) == name);

    /// <summary>The names in the sidebar from top to bottom, each with its number where it has one.</summary>
    public string[] Entries() =>
        [.. All().Where(e => e.Role == Role.TreeItem).Select(e => Descendants(e).First(row => row.GetAttribute("part") == "label").TextContent.Trim())];

    static string? NameOfEntry(Element entry) =>
        Descendants(entry).FirstOrDefault(e => e.HasClass("sidebar-name"))?.TextContent.Trim();

    public bool Has(string id) => All().Any(e => e.Id == id);

    public Element[] Rows() => [.. All().Where(e => e.HasClass("aw-datagrid-row"))];

    static Element FirstCell(Element row) => Descendants(row).First(e => e.HasClass("aw-datagrid-cell"));

    public string[] RowNames() => [.. Rows().Select(row => FirstCell(row).TextContent.Trim())];

    /// <summary>Selecting goes through a cell, as a user's click does.</summary>
    public void Select(string name) => Click(FirstCell(Rows().Single(row => FirstCell(row).TextContent.Trim() == name)));

    internal sealed class Queue : SynchronizationContext
    {
        readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _work = new();

        public override void Post(SendOrPostCallback d, object? state) => _work.Enqueue((d, state));

        public void Run()
        {
            while (_work.TryDequeue(out var next)) next.Callback(next.State);
        }
    }
}

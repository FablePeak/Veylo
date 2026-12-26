using System.Collections.Concurrent;
using AwAUI;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.Text.Testing;
using AwAUI.Themes.Fluent;
using AwAUI.UI;
using Veylo.State;

namespace Veylo.Tests;

/// <summary>The real page in a window with no screen, driven through pointer and text input.</summary>
sealed class PageHost : IDisposable
{
    readonly SynchronizationContext? _previous = SynchronizationContext.Current;
    readonly Queue _queue = new();
    readonly HeadlessPlatform _platform = new();
    readonly HeadlessWindow _window;
    readonly UIHost _host;

    public PageHost(AppModel app)
    {
        // Continuations of the app's background work run here, on the test's thread, when it settles.
        SynchronizationContext.SetSynchronizationContext(_queue);
        App = app;
        _window = (HeadlessWindow)_platform.CreateWindow(new WindowOptions { Size = new Size(1240, 820) });
        _host = new UIHost(_window, new SoftwareRenderBackend(), new TestTextEngine(), _platform.Dispatcher);
        _host.UseFluentTheme();
        _host.Mount(new RootPage { App = app });
        Settle();
    }

    public AppModel App { get; }

    public string Text => _host.Root.RootElement.TextContent;

    public void Dispose()
    {
        _host.Dispose();
        App.DisposeAsync().AsTask().GetAwaiter().GetResult();
        SynchronizationContext.SetSynchronizationContext(_previous);
    }

    public void Settle()
    {
        _queue.Run();
        _platform.RunFrame();
        _host.Root.RunUntilIdle();
        _platform.RunFrame();
    }

    /// <summary>Settles until background work, such as a key derivation, has had its effect.</summary>
    public void WaitFor(Func<bool> condition)
    {
        var done = SpinWait.SpinUntil(
            () =>
            {
                Settle();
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

    public bool Has(string id) => All().Any(e => e.Id == id);

    public Element[] Rows() => [.. All().Where(e => e.HasClass("aw-datagrid-row"))];

    static Element FirstCell(Element row) => Descendants(row).First(e => e.HasClass("aw-datagrid-cell"));

    public string[] RowNames() => [.. Rows().Select(row => FirstCell(row).TextContent.Trim())];

    /// <summary>Selecting goes through a cell, as a user's click does.</summary>
    public void Select(string name) => Click(FirstCell(Rows().Single(row => FirstCell(row).TextContent.Trim() == name)));

    sealed class Queue : SynchronizationContext
    {
        readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _work = new();

        public override void Post(SendOrPostCallback d, object? state) => _work.Enqueue((d, state));

        public void Run()
        {
            while (_work.TryDequeue(out var next)) next.Callback(next.State);
        }
    }
}

@AGENTS.md

# AwAUI AI Context Pack: Fluent Desktop Controls, DataGrid & MVVM

> Pack ID: `fluent` | Locale: `en` | Pages: `25` | Revision: `43f821917b84`
> Recommended for: Building high-density enterprise desktop tools, IDEs, DataGrid views & MVVM apps
> Always pair with `/llms/rules.txt` (https://awaui.com/llms/rules.txt) for hard anti-hallucination guardrails. Raw page URL pattern: `https://awaui.com/docs/{slug}.md`.

## 14 Hard Anti-Hallucination Rules (MUST Follow)

1. **Only 7 runtime-supported intrinsic elements exist**: `div`, `text`, `span`, `img`, `input`, `textarea`, `svg` (`<path>` inside `<svg>` only; `<canvas>` and standalone `<path>` report `AW4012`). NEVER emit HTML tags like `<p>`, `<h1>`–`<h6>`, `<strong>`, `<header>`, `<main>`, `<section>`, `<ul>`, `<li>`, `<button>`, or `<a>`.
2. **`class` vs `Class` casing is strict**: Intrinsic elements (`<div>`, `<text>`, `<span>`) use lowercase `class="..."`; C#/`.awaui` components (`<Card>`, `<Button>`, `<Input>`) use PascalCase `Class="..."`.
3. **No `<LucideIcon>` component exists**: Render Lucide icons with `<Icon Document="@LucideIcons.Plus" Size="16px" />` (from `AwAUI.UI` + `AwAUI.Icons.Lucide`) or `<Svg Document="@LucideIcons.Sun" Class="..." />`.
4. **Window construction uses `WindowOptions` (prefer `Run<MainPage>(args, w => ...)` or `CreateMainView()`)**: NEVER write `new Window { Width = ..., Height = ... }`. For single-window cross-platform apps, pass `w => { w.Title = "..."; w.Size = new Size(1240, 820); }` to `Run<MainPage>(args, ...)` or override `Application.CreateMainView()` (`Node?`) + `ConfigureMainWindow(WindowOptions)`. Switch on `Lifetime` (`DesktopApplicationLifetime` / `SingleViewApplicationLifetime`) only for multi-window, tray, or custom shutdown lifetimes.
5. **Prevent Shadcn vs Fluent tag collisions**: Pick ONE primary visual stack per app. In Shadcn projects, add `<AwAUIMarkupBuiltInNamespaces>none</AwAUIMarkupBuiltInNamespaces>` to `.csproj` so `<Button>`, `<Slider>`, `<Calendar>`, and `<Tabs>` resolve unambiguously to `AwAUI.Shadcn`.
6. **Never use Avalonia XAML or Web/JS DOM APIs**: Do NOT emit `{Binding}`, `x:DataType`, `StackPanel.Orientation`, `StyledProperty`, `TopLevel.GetTopLevel`, `window`, `document`, or arbitrary DOM JS interop. AwAUI renders natively in pure C# (not a WebView shell); when hosting rich web widgets (ECharts, Monaco Editor), use the optional `AwAUI.WebView` host with `AutoFreezeOnOverlay = true` (see `https://awaui.com/docs/concepts/custom-controls.md`).
7. **Immutable updates for reactive collections**: When mutating `State<List<T>>`, replace the reference via `_items.Update(list => ...)` instead of calling `list.Add(...)` in place.
8. **Always put `@key` on `@foreach` items**: Every loop rendering components or interactive rows MUST supply a stable `@key="item.Id"`.
9. **Shared primitive enums**: Import `@using AwAUI.Controls.Primitives` in `_Imports.awaui` whenever using `Side`, `Orientation`, or `Direction`.
10. **Two-way binding & controlled props**: Intrinsic `<input>` supports `@bind="_draft"` (`State<string>`); Shadcn components expose `Value`/`ValueChanged`, `Checked`/`CheckedChanged`, `Open`/`OpenChanged`, `Pressed`/`PressedChanged` supporting `@bind-Value` / explicit callbacks.
11. **NativeAOT / Trim-safe by default**: `.awaui` compiles at build time via Roslyn source generation. Avoid `System.Reflection` or dynamic `Type.GetType` so `<PublishAot>true</PublishAot>` works cleanly on desktop and HarmonyOS.
12. **Clean host separation**: Keep shared UI (`MyApp`) decoupled from host heads (`MyApp.Desktop`, `MyApp.Browser`, `MyApp.Android`, `MyApp.iOS`, `MyApp.HarmonyOS`). Use the platform entry packages (`AwAUI.Desktop.App`, `AwAUI.Browser.App`, `AwAUI.iOS.App`, `AwAUI.Android.App`, `AwAUI.HarmonyOS.App`) and attach DevTools in `#if DEBUG` with `.UseDevToolsPanel()` (desktop/browser) or `.UseRemoteDevTools()` (mobile/HarmonyOS; Release defaults `AwAUI.Diagnostics.Enabled=false` so diagnostics are trimmed automatically).
13. **High-Performance Zero-Rebuild Components**: NEVER mutate `State<T>.Value` inside 16ms `UIClock.Schedule` loops, `OnPointerMove`, or `OnScroll` handlers, and NEVER read `ScrollController.ReactiveOffset*` inside `Build()`. Use `[Motion]` + `BindVisual` / `Element.SetVisualOverride(in VisualProps)` for zero-string/zero-cascade 60–120fps transforms, opacity, and scroll-linked effects (fall back to `Ref<Element>` + `Element.SetStyleOverride` / `SetStyleOverrides` only for layout-dimension springs), use `UIRoot.RequestAfterLayout` for zero-frame-flash FLIP layout animations, read `State<T>.Peek()` outside `Build()`, group multi-state writes in `Reactive.Batch(...)`, call `DrawingSurfaceElement.InvalidatePaint()` for custom vector canvases, and dispose all timers/adapters in `OnUnmount()`. See `https://awaui.com/docs/concepts/high-performance-components.md`.
14. **Use Unified `Platform` (`AwAUI.Platform`) & `AwAUI.Media` APIs (NEVER Hallucinate WPF/WinForms/MAUI/Avalonia OS APIs)**: Do NOT emit `OpenFileDialog`, `SaveFileDialog`, `NotifyIcon`, `MessageBox.Show`, `MediaElement`, `Microsoft.Maui.Essentials`, or `TopLevel.StorageProvider`. Always use the non-null `Platform` entry point on components, windows, and `Application` (`Platform.Clipboard`, `Platform.Files`, `Platform.Dialogs`, `Platform.Launcher`, `Platform.Paths`, `Platform.Notifications`, `Platform.HotKeys`, `Platform.Tray`, `Platform.MenuBar`, `Platform.Preferences`, `Platform.SecureStorage`, `Platform.Share`, `Platform.Haptics`, `Platform.Get<T>()`) and `AwAUI.Media` (`UseMedia()`, `<Video>`, `<Audio>`, `AudioPlayer`, `MediaController`, `IMediaDataSource`), check `IsSupported` / `PickerResult<T>.IsOk` cleanly, and use `AwAUI.Headless` test doubles in CI. See `https://awaui.com/docs/concepts/platform-services.md`.

## Basic-Usage Performance Guardrails (Avoid Silent Slow Paths)

- **Reactive state & `PropsEqual` stability**: Prefer `[State]` / `[Computed]` / `[Motion]` in `.awaui` `@code` over eager field initializers (`new List<>()`, `new State<T>(Expensive())`) which execute on every discarded child carrier. Never pass loop-capturing lambdas (`() => Select(item)`) or fresh `.ToList()` / non-`record` objects as child props in `@foreach` (breaks auto-generated `PropsEqual`); pass the item prop + a stable method group. Use `{ get; set; }` for mutable props (changing `{ get; init; }` forces full subtree unmount/remount).
- **Lists & virtualization**: Virtualize collections over ~100 items with `ItemsRepeater` (`ItemsControl`/`ListBox`/`TreeView` default `IsVirtualized = false`). Always give `ItemsRepeater` a constrained viewport (`height`/`max-height` or `flex: 1; min-height: 0` — any `Class`/`Style` removes its 240px fallback), fixed `ItemHeight`, and cached `ItemTemplate`/`ItemKey` delegates so scroll row reuse stays active. Keep repeated list rows clean (no per-row `style="..."`, `id`, `position: relative`, `opacity < 1`, or `transform`) to preserve O(1) StyleSharing and O(log N) monotonic culling/hit-testing.
- **Styling, compositing & scrolling**: Use static CSS classes (`ClassValue.Cx` for conditional classes) instead of interpolated `style="..."`. Avoid universal sharing-breaking selectors like `.list :nth-child(odd)` (write `.list > .row:nth-child(odd)`) and broad ancestor `:hover` rules (`.page:hover .item`). Prefer `rgba(...)` over `opacity < 1` on non-leaf containers (avoids offscreen `PushLayer`), declare `will-change: transform` before animating, avoid `backdrop-filter` and unnecessary `position: sticky` on heavy scroll views, and call `element.SetPointerCapture(e.PointerId)` during pointer drags.
- **Text, images & MVVM**: Use `Text.BindFormatted<T>` + CSS `contain: layout size` for high-frequency numeric/status text (zero string allocation, zero ancestor relayout); split streaming logs into `ItemsRepeater` rows instead of one huge `white-space: pre-wrap` block. Set explicit `Width`/`Height` hints on `<Image>` to prevent async load layout shift, always pass a stable `key` to `ImageSource.FromBytes`/`FromStream`, and pre-downscale oversized photos. In MVVM, avoid reflection string-path `Binding` (not NativeAOT-safe); use compiled `ObservableStateAdapter.For(...)` and dispose it in `OnUnmount()` (never `ToState`/`ToComputed` on long-lived ViewModels).

## Verified Component Quick Lookup (9 Families)

| Component | Stack | Package | Verified Snippet | Raw Doc |
|---|---|---|---|---|
| **Fluent Buttons (Button, SplitButton, DropDownButton)** | Fluent | `AwAUI.Controls` | `<Button IsAccent="true" @onclick="OnApply">Apply</Button>` | `/docs/controls/fluent/buttons.md` |
| **DataGrid** | Fluent | `AwAUI.Controls.DataGrid` | `<DataGrid ItemsSource="@_rows" Columns="@_columns" CanUserSortColumns="true" />` | `/docs/controls/fluent/datagrid.md` |
| **ListBox, TreeView, ItemsControl & ItemsRepeater** | Fluent | `AwAUI.Controls` | `<TreeView Items="@_nodes" />` | `/docs/controls/fluent/listbox-treeview.md` |
| **TreeDataGrid** | Fluent | `AwAUI.Controls.DataGrid` | `<TreeDataGrid Source="@_treeSource" />` | `/docs/controls/fluent/treedatagrid.md` |
| **InfoBar, ProgressBar, ProgressRing, Expander & ToolTip** | Fluent | `AwAUI.Controls` | `<InfoBar Severity="InfoBarSeverity.Success" Title="Build succeeded" IsOpen="true" />` | `/docs/controls/fluent/infobar-progress.md` |
| **ComboBox, DatePicker, CalendarDatePicker & TimePicker** | Fluent | `AwAUI.Controls` | `<ComboBox ItemsSource="@_themes" @bind-SelectedIndex="_selectedIndex" />` | `/docs/controls/fluent/combobox-autocomplete.md` |
| **TextBox, MaskedTextBox, NumericUpDown & AutoCompleteBox** | Fluent | `AwAUI.Controls` | `<NumericUpDown Value="@_port" Minimum="1024" Maximum="65535" />` | `/docs/controls/fluent/textbox.md` |
| **DockPanel, RelativePanel, GridSplitter, Viewbox & Canvas** | Fluent | `AwAUI.Controls` | `<DockPanel><Border data-dock="top">Toolbar</Border><div>Workspace</div></DockPanel>` | `/docs/controls/fluent/panels.md` |
| **TabControl, SplitView, Menu & MenuFlyout** | Fluent | `AwAUI.Controls` | `<SplitView IsPaneOpen="true"><Pane>...</Pane><div>Workspace</div></SplitView>` | `/docs/controls/fluent/splitview-tabcontrol.md` |

## Bundled Documentation Pages

- `state` — Reactive state (`https://awaui.com/docs/state.md`)
- `mvvm` — MVVM (`https://awaui.com/docs/mvvm.md`)
- `awaui-syntax` — .awaui Component Syntax (`https://awaui.com/docs/awaui-syntax.md`)
- `concepts/input-events` — Input, Focus, IME & Drag-Drop Interaction (`https://awaui.com/docs/concepts/input-events.md`)
- `concepts/platform-services` — Platform Services (Clipboard, Storage, Notifications, Tray & Mobile) (`https://awaui.com/docs/concepts/platform-services.md`)
- `component-library` — Component Library Overview (`https://awaui.com/docs/component-library.md`)
- `fluent-controls` — Fluent Desktop Controls Guide (`https://awaui.com/docs/fluent-controls.md`)
- `fluent-datagrid` — DataGrid & TreeDataGrid Guide (`https://awaui.com/docs/fluent-datagrid.md`)
- `fluent-collections` — Lists, TreeView & Virtualized Collections (`https://awaui.com/docs/fluent-collections.md`)
- `controls/fluent/buttons` — Buttons (Fluent Desktop) (`https://awaui.com/docs/controls/fluent/buttons.md`)
- `controls/fluent/inputs-pickers` — Inputs & Pickers (Fluent Desktop) (`https://awaui.com/docs/controls/fluent/inputs-pickers.md`)
- `controls/fluent/panels` — Panels (Classic Desktop Layout) (`https://awaui.com/docs/controls/fluent/panels.md`)
- `controls/fluent/navigation-menus` — Navigation, Menus & Feedback (Fluent Desktop) (`https://awaui.com/docs/controls/fluent/navigation-menus.md`)
- `controls/fluent/datagrid` — DataGrid (Virtualized Enterprise Grid) (`https://awaui.com/docs/controls/fluent/datagrid.md`)
- `controls/fluent/treedatagrid` — TreeDataGrid (Hierarchical Grid) (`https://awaui.com/docs/controls/fluent/treedatagrid.md`)
- `controls/fluent/textbox` — TextBox & MaskedTextBox (`https://awaui.com/docs/controls/fluent/textbox.md`)
- `controls/fluent/numeric-up-down` — NumericUpDown & Slider (`https://awaui.com/docs/controls/fluent/numeric-up-down.md`)
- `controls/fluent/combobox-autocomplete` — ComboBox & AutoCompleteBox (`https://awaui.com/docs/controls/fluent/combobox-autocomplete.md`)
- `controls/fluent/color-picker` — ColorPicker & ColorView (`https://awaui.com/docs/controls/fluent/color-picker.md`)
- `controls/fluent/date-time-pickers` — Calendar & Date/Time Pickers (`https://awaui.com/docs/controls/fluent/date-time-pickers.md`)
- `controls/fluent/listbox-treeview` — ListBox & TreeView (`https://awaui.com/docs/controls/fluent/listbox-treeview.md`)
- `controls/fluent/items-repeater` — ItemsControl & ItemsRepeater (`https://awaui.com/docs/controls/fluent/items-repeater.md`)
- `controls/fluent/splitview-tabcontrol` — SplitView, TabControl & TabStrip (`https://awaui.com/docs/controls/fluent/splitview-tabcontrol.md`)
- `controls/fluent/menus-flyouts` — Menu, ContextMenu, MenuFlyout & Popup (`https://awaui.com/docs/controls/fluent/menus-flyouts.md`)
- `controls/fluent/infobar-progress` — InfoBar, ProgressBar, ProgressRing, Expander & ToolTip (`https://awaui.com/docs/controls/fluent/infobar-progress.md`)

---
# Reactive state
Slug: `state` | Section: `essentials` | Raw: `https://awaui.com/docs/state.md`

# Reactive state

`State<T>` and `Computed<T>` are AwAUI's fine-grained reactive state primitives. Use them for local component state, derived values, form drafts, toggles, selection, dialogs, and small shared stores.

They are part of the UI core and work directly with `.awaui` bindings: when a component reads a reactive value during rendering, AwAUI tracks that dependency and updates the affected UI when the value changes.

![AwAUI Reactive State & MVVM Bridge Dataflow: Lane 1 fine-grained State and Computed subscriber graph driving minimal dirty patches; Lane 2 legacy INotifyPropertyChanged ViewModel bridged via ObservableStateAdapter into the same targeted invalidation pipeline](/diagrams/state-reactivity.svg)

## When to use reactive state

Use `State<T>` when the state is owned by a component or a small store and does not need a classic ViewModel abstraction:

- Counter or selection state
- Text input drafts
- Dialog open/closed state
- Active tab or page
- Local item collections
- Small cross-component stores

Use classic MVVM instead when you already have ViewModels, `INotifyPropertyChanged`, validation, commands, or a larger application architecture. See [MVVM](mvvm.md).

## `State<T>`

Create state as a field in a component:

```razor
<div class="counter">
    <text>Count: @_count.Value</text>
    <Button @onclick="() => _count.Value++">Increment</Button>
</div>

@code {
    readonly State<int> _count = new(0);
}
```

`State<T>` stores one mutable value. Reading and writing go through `.Value`. In `.awaui` `@code` blocks (and `partial` C# components), prefer the source-generated **`[State]`**, **`[Computed]`**, and **`[Motion]`** attributes (e.g., `[State] int _count = 0;`) over eager `new State<T>(...)` field initializers — they avoid allocating on discarded child carriers and work with `@inject` stores (`@bind="Store.Prop"`). See [Building high-performance components](concepts/high-performance-components.md) for `AW1010`/`AW1011`/`AW1013`/`AW1014` analyzer rules. Since 0.3.6, `State<T>.Update(...)` avoids closure allocations on the cross-thread marshaling fast path.

```csharp
readonly State<string> _draft = new("");

void Save()
{
    var text = _draft.Value.Trim();
    if (text.Length == 0) return;
    _draft.Value = "";
}
```

### Dependency tracking

Reading `.Value` inside `Build()` or a `Computed<T>` registers a dependency. Writing a different value notifies only the observers that actually read it.

Use `.Peek()` when you need the current value without creating a dependency:

```csharp
var current = _draft.Peek();
```

Use `Peek()` carefully. If the UI should update when the value changes, use `.Value` instead.

### Equality and writes

Writes are ignored when the new value equals the current value using `EqualityComparer<T>.Default` or a custom comparer:

```csharp
readonly State<double> _zoom = new(1.0, EqualityComparer<double>.Create(
    static (a, b) => Math.Abs(a - b) < 0.0001));
```

This prevents unnecessary invalidation when a value is assigned but does not meaningfully change.

### Updating collections

Do not mutate a collection in place and expect the UI to update. Replace the collection or use `Update`:

```csharp
readonly State<List<TodoItem>> _items = new([]);

void Add(TodoItem item)
{
    _items.Update(items => [..items, item]);
}

void Remove(TodoItem item)
{
    _items.Update(items => items.Where(x => !ReferenceEquals(x, item)).ToList());
}
```

The analyzer can report in-place mutation patterns because they do not create a new value for equality comparison and dependency propagation.

### Thread behavior

`State<T>` remembers the dispatcher associated with its creation context. Writes from a non-UI thread are posted to that dispatcher. Reads are intended for the UI thread.

Use `Update` for read-modify-write operations so the entire update is marshaled together:

```csharp
await Task.Run(() =>
{
    _items.Update(items => [..items, downloadedItem]);
});
```

## `Computed<T>`

`Computed<T>` derives a cached value from other reactive cells:

```csharp
readonly State<List<TodoItem>> _items = new([]);
readonly Computed<int> _activeCount;

public App()
{
    _activeCount = new Computed<int>(() => _items.Value.Count(item => !item.Done));
}
```

Use it in markup like any other value:

```razor
<text>@_activeCount.Value active items</text>
```

`Computed<T>` is:

- lazy: it does not evaluate until read
- cached: repeated reads do not recompute while dependencies are clean
- dependency-aware: it recomputes when an upstream `State<T>` or `Computed<T>` changes
- output-aware: downstream observers are not invalidated when the recomputed output is equal

### Keep computations pure

A computed callback must not write to state. This is invalid and throws `InvalidOperationException`:

```csharp
var invalid = new Computed<int>(() =>
{
    _count.Value = 10;
    return _count.Value;
});
```

Compute a value and write it in an event handler or effect-like workflow instead.

## Lazy initialization

Use the factory overload when initial data is expensive:

```csharp
readonly State<ExpensiveData> _data = new(() => LoadData());
```

The factory runs on the first read or write, not when the object is constructed.

## Reactive side effects (`Reactive.Effect`, `Batch`, `Untrack`)

Use `Reactive.Effect` (or `UseEffect` inside a `Component` subclass, which automatically disposes on unmount) to run side effects whenever tracked signals change. Return an optional cleanup `Action` that runs before the next re-run and on dispose:

```csharp
readonly State<int> _roomId = new(1);

// Inside OnMount() or a store:
var sub = Reactive.Effect(() =>
{
    var conn = ConnectRoom(_roomId.Value);
    return () => conn.Dispose();
});
```

- `Reactive.Batch(Action)` merges multiple `State<T>` updates so downstream effects flush once after the outermost batch completes.
- `Reactive.Untrack(Func<T>)` reads a reactive value without creating a dependency edge.

## Reactive async derivation (`AsyncResource<T>` & `Resource<T>`)

For reactive async data tied to upstream `State<T>` / `Computed<T>` inputs, use `AsyncResource<T>` or `AsyncResource.From<TSource, TResult>`:

```csharp
readonly State<int> _userId = new(1);
readonly AsyncResource<UserProfile> _profile;

public UserCard()
{
    _profile = AsyncResource.From(
        () => _userId.Value,
        (id, ct) => api.FetchUserAsync(id, ct));
}
```

- Automatically tracks dependencies, cancels in-flight requests when inputs change, and discards stale completions via a generation counter.
- Exposes `Status` (`Pending`, `Ready`, `Error`), `Value`, `HasValue`, `Error`, `IsRefreshing`, and `Refetch()`.
- Preserves the previous `Value` during refreshes and errors by default (`keepPreviousOnError: true`) to avoid UI flicker.
- For manually triggered one-shot loads, use `Resource<T>`.

## Server-state caching, queries & mutations (`QueryClient`)

For shared server state—request deduplication, stale-while-revalidate (SWR), prefix invalidation, polling, pagination, and optimistic updates—create an application-scoped `QueryClient`:

```csharp
var queryClient = new QueryClient
{
    DefaultStaleTime = TimeSpan.FromSeconds(30),
    DefaultRetryCount = 2,
};
// Bind window focus & app activation so polling pauses in background
// and stale queries refetch on window focus:
using var hostBinding = queryClient.Attach(host);
```

### Queries (`UseQuery` & `QueryKey`)

```csharp
using var todos = queryClient.UseQuery(
    QueryKey.Of("todos", "list"),
    ct => api.GetTodosAsync(ct),
    new QueryOptions<TodoItem[]>
    {
        StaleTime = TimeSpan.FromSeconds(30),
        RefetchInterval = TimeSpan.FromSeconds(15),
        RefetchOnWindowFocus = true,
    });

// Prefix invalidation refreshes active observers matching ["todos", ...]
await queryClient.InvalidateQueries(QueryKey.Of("todos"));
```

- **Deduplication & SWR**: concurrent observers share one in-flight request; stale cache entries render cached data immediately while refreshing in the background.
- **Reactive key selectors**: pass `() => QueryKey.Of("user", selectedId.Value)` to switch cache entries reactively and reuse fresh cached results.
- **Retry with backoff**: retries failed fetches using exponential backoff (`DefaultRetryDelay`) while preserving the last successful `Data`.
- **Pagination (`UseInfiniteQuery`)**: tracks multi-page `Pages` and `PageParams` with `FetchNextPageAsync`, `FetchPreviousPageAsync`, `HasNextPage`, and `HasPreviousPage`.

### Mutations & optimistic updates (`UseMutation`)

```csharp
using var addTodo = queryClient.UseMutation<string, TodoItem, TodoItem[]?>(
    (title, ct) => api.CreateTodoAsync(title, ct),
    new MutationOptions<string, TodoItem, TodoItem[]?>
    {
        CancelQueryKeys = [QueryKey.Of("todos")],
        OnMutate = title =>
        {
            var prev = queryClient.GetQueryData<TodoItem[]>(QueryKey.Of("todos", "list"));
            queryClient.SetQueryData<TodoItem[]>(
                QueryKey.Of("todos", "list"),
                items => [..(items ?? []), new TodoItem(title)]);
            return Task.FromResult(prev);
        },
        OnError = (_, _, prev) =>
        {
            if (prev is not null) queryClient.SetQueryData(QueryKey.Of("todos", "list"), prev);
            return Task.CompletedTask;
        },
        InvalidateQueryKeys = [QueryKey.Of("todos")],
    });
```

## Component example

```razor
<div class="todo-editor">
    <input @bind="_draft.Value" placeholder="What needs to be done?" />
    <Button @onclick="AddTodo">Add</Button>
    <text>@_activeCount.Value active</text>

    @foreach (var item in _items.Value)
    {
        <div @key="item.Id" class="todo-row">
            <text>@item.Title</text>
        </div>
    }
</div>

@code {
    readonly State<string> _draft = new("");
    readonly State<List<TodoItem>> _items = new([]);
    readonly Computed<int> _activeCount;

    public TodoEditor()
    {
        _activeCount = new Computed<int>(() => _items.Value.Count(item => !item.Done));
    }

    void AddTodo()
    {
        var title = _draft.Value.Trim();
        if (title.Length == 0) return;
        _items.Update(items => [..items, new TodoItem(title)]);
        _draft.Value = "";
    }

    sealed record TodoItem(string Title, bool Done = false)
    {
        public Guid Id { get; } = Guid.NewGuid();
    }
}
```

## Propagation mechanics and performance boundaries

Unlike frameworks that rebuild an entire tree and rely on virtual DOM diffing to find changes, AwAUI runs on **read-time dependency tracking and write-time targeted invalidation**:

1. **Read-time tracking scope**: Whenever a component runs `Build()` or a `Computed<T>` evaluates, the runtime pushes an active tracking frame. Every `.Value` read records an exact edge between that cell and the current observer.
2. **Output-equality pruning**: Both `State<T>` writes and `Computed<T>` recomputations compare old and new values through `EqualityComparer<T>`. When outputs match, downstream propagation stops immediately.
3. **Atomic dispatcher marshaling**: Background threads invoking `_items.Update(...)` marshal the entire read-modify-write lambda onto the owning UI dispatcher, preventing race conditions and cross-thread UI violations.
4. **Dual-lane MVVM interop**: Existing `INotifyPropertyChanged` ViewModels bridge into the exact same reactive graph through `ObservableStateAdapter<T>`, letting migrated teams keep domain ViewModels intact while gaining fine-grained UI updates.

> [!IMPORTANT]
> Multiple synchronous writes to separate `State<T>` cells during a single event handler are coalesced into one UI frame pass—AwAUI does not synchronously re-render the screen once per assignment.

## Common mistakes

### Mutating collections in place

```csharp
_items.Value.Add(item);
```

> [!WARNING]
> Mutating a collection in place keeps the same object reference, so `EqualityComparer<List<T>>.Default` evaluates to `true` and suppresses UI invalidation. Always replace the collection via `_items.Update(list => [..list, item])`.

### Reading with `.Value` when only a snapshot is needed

If you are inside an event handler and do not need dependency tracking, `.Peek()` better expresses the intent and prevents accidental dependency edges inside nested computations.

### Putting business workflows in `Computed<T>`

Computed values should be small pure derivations. Put commands, persistence, and asynchronous workflows in methods, services, or ViewModels.

### Reading high-frequency state at the root component

Reading a 60Hz timer or live pointer coordinate inside top-level `App.awaui` forces the entire page tree to rebuild every frame. Push high-frequency `.Value` reads down into the smallest leaf component so per-frame updates stay confined to a single node.

### Using signals for everything

`State<T>` is excellent local state, but it is not a replacement for application architecture. Large shared state, validation, and commanding may fit `AwAUI.Mvvm` or explicit services better.

## Next steps

- Learn classic ViewModel integration in [MVVM](mvvm.md).
- Bind values and events in [.awaui component syntax](awaui-syntax.md).
- Inspect live state and the element tree in [DevTools, IDE tooling, and hot reload](devtools-and-hotreload.md).

---
# MVVM
Slug: `mvvm` | Section: `essentials` | Raw: `https://awaui.com/docs/mvvm.md`

# MVVM

`AwAUI.Mvvm` provides classic MVVM building blocks for larger applications and for teams migrating existing Avalonia, WPF, or .NET UI code. It complements the fine-grained `State<T>` model rather than replacing it.

Use MVVM when you need:

- ViewModels with `INotifyPropertyChanged`
- `ICommand` and async command abstractions
- Validation and form state
- Filtered or sorted collection views
- ViewModel-first composition
- Dependency injection through `IServiceProvider`
- Reuse of existing .NET MVVM patterns

For local UI state such as a dialog toggle or draft field, [Reactive state](state.md) is usually simpler.

## `ObservableObject`

`ObservableObject` is the base class for property-change notification:

```csharp
using AwAUI.Mvvm;

public sealed class ProfileViewModel : ObservableObject
{
    string _name = "AwAUI Developer";
    int _visits;

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public int Visits
    {
        get => _visits;
        set => SetProperty(ref _visits, value);
    }
}
```

It provides `SetProperty` overloads and explicit `RaisePropertyChanged` methods. Use it for mutable ViewModel properties that the UI observes.

## Commands

`RelayCommand`, `RelayCommand<T>`, and `AsyncRelayCommand` implement command logic without depending on a specific external MVVM package.

```csharp
public sealed class TodoListViewModel : ObservableObject
{
    bool _canSave;

    public RelayCommand SaveCommand { get; }
    public RelayCommand<TodoItem> DeleteCommand { get; }
    public AsyncRelayCommand RefreshCommand { get; }

    public TodoListViewModel()
    {
        SaveCommand = new RelayCommand(Save, () => _canSave);
        DeleteCommand = new RelayCommand<TodoItem>(item =>
        {
            if (item is not null) Delete(item);
        });
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
    }

    public bool CanSave
    {
        get => _canSave;
        set
        {
            if (SetProperty(ref _canSave, value))
                SaveCommand.NotifyCanExecuteChanged();
        }
    }

    void Save() { }
    void Delete(TodoItem item) { }
    Task RefreshAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
```

Command guidelines:

- Use `RelayCommand` for synchronous actions.
- Use `RelayCommand<T>` when the action needs a command parameter.
- Use `AsyncRelayCommand` for asynchronous work.
- Call `NotifyCanExecuteChanged()` when a property controlling `CanExecute` changes.
- Use the default non-concurrent behavior of `AsyncRelayCommand` unless reentrancy is intentional.

## Bridging ViewModels and reactive UI

`ObservableStateAdapter<T>` bridges an `INotifyPropertyChanged` property to AwAUI's reactive dependency graph. Use it when `.awaui` markup should re-render automatically from ViewModel property changes, or when a two-way binding needs to write back to the ViewModel.

This is the key interoperability point: you do not need to rewrite a ViewModel as `State<T>` just to use it in `.awaui`.

## `CollectionView<T>`

`CollectionView<T>` provides reactive filtering and sorting over a source collection without mutating the source list.

Use it for scenarios such as:

- Search filtering
- Active/completed task filters
- Sorted catalog rows
- Views shared by multiple components

Bind directly to the view in markup:

```razor
@foreach (var item in ItemsView)
{
    <TodoRow Item="@item" @key="item.Id" />
}
```

Keep the source collection as the owner of data. Treat the view as a projection.

## ViewModel-first composition with `ViewLocator` and `ViewHost`

`ViewLocator` maps ViewModel types to views or factories:

```csharp
var locator = new ViewLocator(serviceProvider)
    .Register<HomeViewModel, HomeView>()
    .Register<SettingsViewModel>(vm => new SettingsView { ViewModel = vm });
```

`ViewHost` resolves the current ViewModel and renders the matching view:

```razor
<ViewHost ViewModel="@_currentViewModel.Value" Locator="@_locator" />
```

The host wraps the resolved view in a data-context scope. If no view matches, it uses the configured fallback or a simple text representation.

Use this pattern when navigation or workspace composition is driven by ViewModel type rather than hard-coded visual tree branches.

## Dependency injection

`ServiceProviderExtensions` works with a standard `IServiceProvider` abstraction rather than forcing a specific container package, and `AwAuiServiceProvider` uses a `FrozenDictionary`-backed lock-free lookup path (0.3.2+).

In AwAUI 0.3.2+, components can inject services directly with zero reflection (NativeAOT-safe):

- **`.awaui` components**: `@inject ILogger<Home> Logger` (supports generics, tuples, arrays, optional `T?`, and `@bind="Store.Prop"` skeleton projection; malformed/duplicate declarations report `AW4007`).
- **Pure C# components (and `.awaui.cs`)**: `[Inject] protected partial ILogger Logger { get; }` (C# 13+ read-only `partial` property; invalid targets report `AW1015`).

Lookup order is: nearest ancestor `ServiceProviderBoundary` / `ServiceScopeBoundary` → `UIHost` → `Application.Current` → fallback to ancestor `Context.Provide<T>`. `Transient` services stay stable for the lifetime of a mounted component instance.

Keep container registration in the composition root (`UseHosting` / `UseServiceProvider`). Components and views should receive services through `@inject` / `[Inject]`, constructors, parameters, or `ServiceProviderBoundary` rather than static service locators.

## Choosing signals or MVVM

| Scenario | Recommended approach |
|---|---|
| Dialog open state, local draft, selected tab | `State<T>` / `Computed<T>` |
| Small derived value inside one component | `Computed<T>` |
| Existing `INotifyPropertyChanged` ViewModels | `ObservableObject` plus adapters |
| Command-driven forms | `RelayCommand` / `AsyncRelayCommand` |
| Filtered or sorted collections | `CollectionView<T>` |
| ViewModel-first workspace or navigation | `ViewLocator` + `ViewHost` |
| Shared application services | `IServiceProvider` registered in the composition root |

Many real applications use both: MVVM for domain/application state and signals for small visual state.

## Common mistakes

### Creating a ViewModel for every visual detail

Do not promote every hover state or local expansion state into a ViewModel. Keep transient UI state near the component.

### Bypassing command `CanExecute`

If a button should be disabled, expose the state through `CanExecute` and refresh it when inputs change. Do not only validate inside the command handler.

### Mutating source collections when intending to update a view

Be explicit about which object owns the data. `CollectionView<T>` projects the source; it is not a replacement for updating the underlying collection correctly.

### Hiding the container inside components

Register and compose services in the composition root. Passing a global static container through the UI makes lifecycle and testing harder.

## Next steps

- Compare with [Reactive state](state.md).
- Use bindings in [.awaui component syntax](awaui-syntax.md).
- Study the `ControlCatalog` sample for an end-to-end MVVM example.
- Inspect running state in [DevTools, IDE tooling, and hot reload](devtools-and-hotreload.md).

---
# .awaui Component Syntax
Slug: `awaui-syntax` | Section: `markup-language` | Raw: `https://awaui.com/docs/awaui-syntax.md`

# `.awaui` Component Syntax

An `.awaui` file is a declarative single-file component that `AwAUI.Markup` compiles at build time (via Roslyn incremental source generation) into a strongly typed C# `partial class` deriving from `AwAUI.UI.Component`.

Every `.awaui` file can contain four regions:

1. **Top-level directives** (`@using`, `@namespace`, `@inherits`, `@implements`, `@typeparam`, `@attribute`, `@inject`)
2. **Markup template** (lowercase intrinsic elements + PascalCase AwAUI/custom components + C# expressions & control flow)
3. **Component logic** (`@code { ... }` and/or an adjacent `<Component>.awaui.cs` partial class)
4. **Embedded styles** (`<style>` scoped by default, or `<style global>`)

![.awaui compile-time source generation to NativeAOT pipeline](/diagrams/awaui-compile-pipeline.svg)

## Minimal Example (Source vs. Generated C#)

<!-- code-tabs -->
```razor title="Counter.awaui"
@using AwAUI.Controls

<div class="card">
    <text class="title">Counter: @_count.Value</text>
    <Button IsAccent="true" @onclick="Increment">Increment</Button>
</div>

@code {
    readonly State<int> _count = new(0);
    void Increment() => _count.Value++;
}

<style>
    .card {
        display: flex;
        flex-direction: column;
        gap: 12px;
        padding: 20px;
    }

    .title {
        font-size: 20px;
        font-weight: 600;
    }
</style>
```

```csharp title="Counter.g.cs (generated)"
namespace MyApp
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Linq;
    using global::AwAUI.UI;
    using AwAUI.Controls;

    [global::AwAUI.UI.ComponentSource("Counter.awaui")]
    public partial class Counter : global::AwAUI.UI.Component
    {
        protected override string? StyleScope => "aw-7f3a91c2";

        protected override global::AwAUI.UI.Node Build()
        {
            var __n0 = new global::AwAUI.UI.Div();
            __n0.Class = "card";
            var __c1 = new global::AwAUI.UI.NodeList(2);
            var __n2 = new global::AwAUI.UI.Text();
            __n2.Class = "title";
            var __c3 = new global::AwAUI.UI.NodeList(2);
            __c3.Add("Counter: ");
            __c3.Add(global::AwAUI.UI.Node.From(_count.Value));
            __n2.Children = __c3;
            __c1.Add(__n2);
            var __n4 = new global::AwAUI.Controls.Button();
            __n4.IsAccent = true;
            __n4.OnClick = global::AwAUI.UI.EventHandlers.Wrap<global::AwAUI.UI.PointerEvent>(Increment);
            var __c5 = new global::AwAUI.UI.NodeList(1);
            __c5.Add("Increment");
            __n4.Children = __c5;
            __c1.Add(__n4);
            __n0.Children = __c1;
            return __n0;
        }

        readonly State<int> _count = new(0);
        void Increment() => _count.Value++;
    }
}
```
<!-- /code-tabs -->

## Compile-Time Pipeline & NativeAOT Guarantees

Unlike XAML/BAML loaders or reflection-based bindings, `AwAUI.Markup` emits plain, readable C# before Roslyn compiles your assembly:

- **Column-aligned `#line` directives**: C# compiler errors inside expressions, control flow, and `@code` report exact `.awaui` line and column numbers.
- **Static Props Adoption**: The generator emits strongly typed `PropsEqual` and `AdoptProps` overrides so reconciliation compares and copies props with zero reflection.
- **Scoped CSS Hashing**: `<style>` blocks (and adjacent `*.awaui.css` files) are rewritten at build time with a stable FNV-1a attribute selector `[aw-xxxxxxxx]`.
- **100% NativeAOT & Trimming Safe**: Every component, generic type argument (`@typeparam`), slot, template lambda, and event wrapper is statically closed at compile time.

> [!IMPORTANT]
> Never instantiate components by runtime type name string if you target NativeAOT. Switch views statically using `@switch`, `@if`, or explicit factory delegates.

## File Naming & Generated Class Name

The generated class name is taken directly from the filename (without `.awaui`):

- `Pages/SettingsPage.awaui` in a project with `<RootNamespace>MyApp</RootNamespace>` generates `public partial class SettingsPage` inside `namespace MyApp.Pages`.
- The stem **must be a valid C# identifier** and not a C# keyword (for example `my-card.awaui`, `123View.awaui`, or `class.awaui` produce error **`AW4011`**).
- Use `@namespace` at the top of the file to override the folder-derived namespace.

## Top-Level Directives

All directives must appear before markup content (leading whitespace and comments are allowed). Directives placed after markup or duplicated when single-use trigger **`AW4007`**.

| Directive | Multiplicity | Purpose | Example |
|---|---|---|---|
| `@using` | Multiple | Import a C# namespace (also participates in component tag resolution) | `@using AwAUI.Shadcn` |
| `@namespace` | At most once | Override the folder-inferred namespace | `@namespace MyApp.Views` |
| `@inherits` | At most once | Specify a custom base class deriving from `Component` | `@inherits MyBaseView` |
| `@implements` | Multiple | Implement one or more C# interfaces | `@implements IDisposable` |
| `@typeparam` | Multiple (unique names) | Declare a generic type parameter with optional `where` constraints | `@typeparam TItem where TItem : class` |
| `@attribute` | Multiple | Attach a C# attribute to the generated class | `@attribute [Obsolete("Use V2")]` |
| `@inject` | Multiple (unique names) | Inject a DI service as a zero-reflection `protected` read-only property (since 0.3.2) | `@inject ILogger<Home> Logger` |

### Dependency Injection with `@inject` (0.3.2+)

`@inject <Type> <PropertyName>` supports generics, nested generics, tuples, arrays, nullable optional services (`T?`), verbatim identifiers, and an optional trailing semicolon. The compiler emits a `protected` read-only `[MethodImpl(AggressiveInlining)]` property (with `#line` mapping, excluded from `PropsEqual`/`AdoptProps`, zero static fields) and projects it into the component skeleton so `@bind="Store.Prop"` recognizes `State<T>` members.

Lookup order is: nearest ancestor `ServiceProviderBoundary` / `ServiceScopeBoundary` → `UIHost` → `Application.Current` → fallback to ancestor `Context.Provide<T>`. `Transient` services remain stable for the lifetime of a mounted component instance and are safe to read during `OnMount` / `OnUnmount` (reading before mount throws). Malformed syntax or duplicate property names report **`AW4007`**.

### Unsupported Razor Directives (`AW4007`)

`.awaui` intentionally does **not** implement ASP.NET/Blazor web-framework directives. Writing any of the following at top level reports **`AW4007`**:

| Unsupported Directive | Why & AwAUI Replacement |
|---|---|
| `@page` / `@layout` / `@section` | Desktop/browser routing and shells are ordinary AwAUI components composed with `@switch` or navigation controls. |
| `@model` | Declare typed props or a `ViewModel` property in `@code` / `.awaui.cs`. |
| `@functions` | Use `@code { ... }` instead. |
| `@rendermode` / `@preservewhitespace` / `@addTagHelper` / `@removeTagHelper` / `@tagHelperPrefix` / `@helper` | Web/MVC concepts that do not exist in AwAUI's compile-time model. |

## Comments

Both comment styles are stripped completely during compilation and emit nothing into `Build()`:

- **Razor comment**: `@* stripped at compile time; can wrap broken markup or C# *@`
- **HTML/XML comment**: `<!-- also stripped at compile time -->`

HTML comments may appear before directives, inside elements, and even inside statement blocks. An unclosed `@*` or `<!--` reports **`AW4006`**. Placing an HTML comment inside an opening tag (`<div <!-- bad --> />`) reports **`AW4001`**.

## Intrinsic Tags vs. Component Tags

Case of the first character decides tag semantics:

- **Lowercase tags** are built-in AwAUI intrinsic elements (`<div>`, `<span>`, `<text>`, `<img>`, `<input>`, `<textarea>`, `<svg>`, with `<path>` valid inside `<svg>` only; standalone `<path>` and `<canvas>` report **`AW4012`**). Unknown lowercase tags trigger **`AW4002`**.
- **PascalCase tags** resolve to C# classes deriving from `AwAUI.UI.Node` (`<Button>`, `<TextBox>`, `<AwAUI.Shadcn.Dialog>`, `<MyCard>`, `<DataList<Order>>`).

See [Built-in Elements & Inline SVG](markup/intrinsic-elements-svg.md) for the complete element/attribute matrix and [Styles & Imports](markup/styles-and-imports.md) for the 8-step tag resolution order.

## Embedded Styles Quick Rule

- `<style>` is **scoped to the current component by default** (selectors are rewritten with `[aw-xxxxxxxx]`).
- `<style global>` registers rules globally without scoping.
- Do **not** write `<style scoped>` — `<style>` only accepts the `global` attribute, and any other attribute triggers **`AW4010`**.

## Pure C# Component Interop

`.awaui` components and pure C# `Component` subclasses compose freely in both directions. You can also skip `.awaui` entirely and author the whole application in C#; see [Pure C# code-first UI](csharp/code-first-ui.md). When writing a pure C# component with writable props, declare it as **`partial class`** so `AwAUI.Generators` can generate `PropsEqual`/`AdoptProps` (omitting `partial` triggers **`AW1006`**):

In pure C# components (and `.awaui.cs` code-behind) on 0.3.2+, you can also declare zero-reflection DI services with `[Inject]` on read-only `partial` properties (C# 13+): `[Inject] protected partial ILogger Logger { get; }` or `[Inject] protected partial IAnalytics? Analytics { get; }`. Non-`partial`, writable (`set`/`init`), static, indexer, or non-`Component` targets report **`AW1015`**.

```csharp title="Components/SummaryBadge.cs"
using AwAUI.UI;

namespace MyApp.Components;

public sealed partial class SummaryBadge : Component
{
    public int ActiveCount { get; set; }
    public int TotalCount { get; set; }

    protected override Node Build() =>
        new Div
        {
            Class = "summary-badge",
            Children = [new Text($"{ActiveCount} / {TotalCount} active")],
        };
}
```

## Continue Exploring `.awaui` Markup

- [Expressions, Whitespace & Control Flow](markup/expressions-control-flow.md)
- [Built-in Elements, Attributes & Inline SVG](markup/intrinsic-elements-svg.md)
- [Data Binding, Events, Commands & `@ref`](awaui-binding-events.md)
- [Named Slots, Scoped Templates & Generics](markup/slots-templates-generics.md)
- [Attribute Splatting (`@attributes`)](markup/attribute-splatting.md)
- [Scoped Styles, `::deep` & `_Imports.awaui`](markup/styles-and-imports.md)
- [Code Generation & `AwAUIDirectBindings`](markup/codegen-and-direct-bindings.md)
- [MSBuild Configuration & VS Code Tooling](markup/msbuild-and-tooling.md)
- [Compiler Diagnostics Reference (`AW4001`–`AW5002`)](markup/diagnostics-reference.md)
- [10 Executable Markup Cookbook Recipes](markup/cookbook.md)
- [Pure C# Code-first UI Guide](csharp/code-first-ui.md)

---
# Input, Focus, IME & Drag-Drop Interaction
Slug: `concepts/input-events` | Section: `concepts` | Raw: `https://awaui.com/docs/concepts/input-events.md`

# Input, Focus, IME & Drag-Drop Interaction

AwAUI implements a unified cross-platform input pipeline inside `AwAUI.UI` and `AwAUI.Platform` covering mouse, precision trackpads, touch screens, styluses, hardware keyboards, CJK IMEs, mobile soft keyboards, and OS drag-and-drop — with zero browser DOM dependency.

## Event Dispatch Pipeline

1. **Hit Testing**: Traverses the visual tree from the top-most `Overlay` / `Portal` layers down to the deepest hit-testable element (`pointer-events: none` skips nodes).
2. **Capture & Bubbling**: Supports explicit pointer capture during drags/scrolls (`Element.SetPointerCapture(e.PointerId)` / `ReleasePointerCapture`) and standard event bubbling (`e.StopPropagation()`, `e.PreventDefault()`).
3. **Incremental Pseudo-Class Sync**: Updates `:hover`, `:active`, `:focus`, and `:focus-visible` with dirty-subtree style recalculation.

## Pointer, Wheel & Capture Events

`PointerEvent` normalizes mouse, touch, and pen input across all seven platforms (`PointerType.Mouse`, `PointerType.Touch`, `PointerType.Pen`), carrying `Position`, `PointerId`, `Button`, `Buttons` (`PointerButtons`), `Modifiers` (`KeyModifiers`), `Pressure`, and precision trackpad wheel deltas (`WheelDeltaX`, `WheelDeltaY`, `PreciseWheel`).

```razor
<div class="p-4 rounded-lg border select-none"
     @onclick="OnClick"
     @onpointerenter="() => _hovered.Value = true"
     @onpointerleave="() => _hovered.Value = false">
    <text>@(_hovered.Value ? "Pointer hovering" : "Hover to test hit-testing")</text>
</div>

@code {
    readonly State<bool> _hovered = new(false);

    void OnClick(PointerEvent e)
    {
        // Inspect e.Position, e.PointerType, e.Button, e.Modifiers
    }
}
```

For smooth drag interactions (sliders, splitters, reorderable lists, bottom sheets), capture the pointer on `OnPointerDown`, push continuous transforms/opacity via `[Motion]` + `BindVisual` / `Element.SetVisualOverride(in VisualProps)` in `OnPointerMove` (zero VDOM rebuilds, zero string/cascade work; reserve `Element.SetStyleOverride` for layout-dimension changes), and release capture on `OnPointerUp`, `OnPointerCancel`, and `OnUnmount`:

```csharp
void OnPointerDown(PointerEvent e)
{
    e.CurrentTarget?.SetPointerCapture(e.PointerId);
    _activePointerId = e.PointerId;
}

void OnPointerUp(PointerEvent e)
{
    if (_activePointerId != e.PointerId) return;
    e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
    _activePointerId = null;
}
```

Use standard CSS `cursor` properties (mapped to `AwAUI.Platform.CursorShape` across Win32, macOS, Linux, Browser, and HarmonyOS PC) such as `cursor-pointer`, `cursor-grab`, `cursor-grabbing`, `cursor-text`, `cursor-move` (0.3.0+), and `cursor-ew-resize`.

## Editing, Clipboard, IME Composition & Read-Only Text Selection (0.3.0–0.3.5)

- **Input & clipboard events (0.3.0+)**: `OnDoubleClick` (`@ondblclick` / `@ondoubleclick`, `PointerEvent.ClickCount`), `OnSelectionChange` (`TextSelectionEvent`), `OnCopy` / `OnCut` / `OnPaste` (`ClipboardEvent`), and `OnCompositionStart` / `OnCompositionUpdate` / `OnCompositionEnd` (`CompositionEvent`, `KeyEvent.IsComposing`).
- **Programmatic read-only `TextSelection` & persistent highlights (0.3.1+)**:
  - Selection APIs: `Select(Element, int start, int end)`, cross-paragraph `Select(anchorElement, anchorOffset, focusElement, focusOffset)`, `ExtendToPoint(Point viewportPoint, bool moveStart = false)`, `SelectionChanged`, `AnchorElement`/`AnchorOffset`/`FocusElement`/`FocusOffset`, and viewport geometry queries (`TryGetSelectionRects`, `GetSelectionBounds`, `TryGetSelectionEndpoints`).
  - Persistent highlights (`TextHighlightSpan(int Start, int End, Color? Background = null, Color? Foreground = null)`): imperative `TextSelection.SetHighlights` / `GetHighlights` / `ClearHighlights` / `ClearAllHighlights` or declarative `HighlightSpans` on `Text`, `TextBlock`, `Paragraph`, and `SelectableTextBlock` (independent of active selection; overlay-only dirty marking with zero relayout). `Input` separately exposes `InputHighlightSpan` via `Input.HighlightSpans`.
  - Touch selection: `EnableTouchSelection` (default `true`), `ShowTouchHandles` (default `true`; disable to render custom handles using `TryGetSelectionEndpoints` + `ExtendToPoint`), and gesture-arena suppression so swipe/pan/long-press gestures do not fight text drag selection.
- **IME long-document efficiency (0.3.4+)**: `ITextInputClient` supports local-window overloads to avoid copying entire documents during Android/iOS IME updates.
- **iOS tap fix (0.3.5+)**: Root views no longer attach `UITextInteraction` (preventing cancelled button taps while keeping soft keyboards, IME composition, and AwAUI touch selection handles intact).

## Keyboard, Cross-Platform Shortcuts & Focus Management

- **`KeyEvent`, `KeyValues`, `PhysicalKey`, and `KeyModifiers`**: Handle logical keys (`e.Key`, e.g., `"Escape"`, `"Enter"`, `"ArrowDown"`, `"s"`), layout-independent physical keys (`PhysicalKey`), and modifier chords (`KeyModifiers.Control`, `Meta`, `Shift`, `Alt`).
- **Cross-platform Command/Control shortcuts**: Check `e.Modifiers.HasFlag(KeyModifiers.Meta) || e.Modifiers.HasFlag(KeyModifiers.Control)` when supporting both macOS (`Cmd`) and Windows/Linux (`Ctrl`) in shared UI code.
- **`FocusScope` & `FocusScopeComponent`**: Trap Tab navigation inside modal dialogs/drawers and restore focus to the trigger when closed.
- **`RovingFocusGroup`**: Implements WAI-ARIA arrow-key cycling for toolbars, tabs, menus, and radio groups.
- **System back button (`IBackButtonService`)**: Subscribe to `IBackButtonService.BackRequested` so Android hardware/gesture back, browser history back, and desktop `Alt+Left` feed one unified navigation handler.

## CJK IME & Mobile Soft Keyboards (`TextInputMethod`)

`AwAUI.Platform.TextInputMethod` and `ITextInputClient` integrate desktop CJK composition windows (Win32 TSF/IMM, macOS `NSTextInputClient`, Linux IBus/Fcitx, Browser composition events) and mobile/HarmonyOS soft keyboards:

- Custom text editors implementing `ITextInputClient` report live caret/composition bounds so the OS places the IME candidate window directly under the active cursor.
- Hint virtual keyboard layouts with `TextInputContentType` (email, number, URL, password, etc.), `TextInputReturnKeyType` (`Done`, `Search`, `Send`, `Next`), `TextInputAutoCapitalization`, and `TextInputMode`.

## Trackpad Gestures, Rubber-Band Overscroll & OS Drag-and-Drop

- **Touch & pointer gestures**: Built-in gesture recognizers (`AwAUI.UI.Gestures`) power taps, long presses, drags, multi-touch pinch/rotate, and momentum flick/rubber-band physics.
- **Native trackpad gestures (`IWindowGestureEvents` / `RawGestureEvent`)**: Precision trackpad gestures bubble directly to `@onpinch` (`PinchEvent`), `@onrotate` (`RotateEvent`), `@onswipe` (`SwipeEvent`), and `@onsmartmagnify` (`SmartMagnifyEvent`) with `Source == GestureSource.Trackpad`, latching the hit target for the duration of the gesture and honoring CSS `touch-action`:
  - **macOS**: AppKit `scrollWheel:` phases & momentum, Force Touch pressure, `magnifyWithEvent:`, `rotateWithEvent:`, `swipeWithEvent:`, `smartMagnifyWithEvent:`, and native rubber-band overscroll (`WindowImpl.SupportsTrackpadBounce` / `RenderPipeline.TrackpadBounceEnabled`, honoring `overscroll-behavior`).
  - **Windows (Win32)**: AOT-safe hand-written COM `DirectManipulation` integration for `PT_TOUCHPAD` (`DM_POINTERHITTEST`), delivering precise scroll phases, system inertia phases, and native pinch-zoom with automatic fallback to `WM_POINTERWHEEL`.
  - **Linux Wayland**: `wl_pointer.axis` finger phases plus `zwp_pointer_gestures_v1` (`pinch`, `swipe`, `hold`).
  - **Browser / iPadOS / HarmonyOS**: Safari `gesture*` and Chromium/Firefox `wheel(ctrlKey)` pinch, iPadOS `IndirectPointer` pinch/rotate recognizers, and HarmonyOS native gesture exports (`awaui_ohos_gesture`).
- **Receiving OS drops**: `IWindowDragDropEvents` and `RawDragEvent` deliver external file drops, URIs, text, and HTML via `DataTransfer` (`DataTransfer.Files`, `DataTransfer.Uris`, `DataTransfer.Text`, `DataTransfer.Html`) and `DragDropEffects` (`None`, `Copy`, `Move`, `Link`).
- **Starting outbound drags**: Query `DragSource` from the platform/window and call `await dragSource.StartDragAsync(dataTransfer, DragDropEffects.Copy | DragDropEffects.Move)` to drag text, links, or files into other OS apps.

## Next Steps

- [Binding & Events Reference](../awaui-binding-events.md)
- [Building High-Performance Components](high-performance-components.md)
- [Headless Primitives](../headless-primitives.md)
- [Platform Services](platform-services.md)

---
# Platform Services (Clipboard, Storage, Notifications, Tray & Mobile)
Slug: `concepts/platform-services` | Section: `concepts` | Raw: `https://awaui.com/docs/concepts/platform-services.md`

# Platform Services (Clipboard, Files, Dialogs, Notifications, Tray & Mobile)

`AwAUI.Platform` abstracts host OS capabilities across **Windows, macOS, Linux, Browser WebAssembly, Android, iOS, and HarmonyOS** behind one unified `Platform` (`PlatformServices`) entry point. Service properties are **never `null`**: when a platform does not support a capability (for example, system tray icons on iOS), the service reports `IsSupported == false` and calls return `false`, `null`, or `Unsupported` instead of throwing, keeping shared UI code clean and 100% testable in `AwAUI.Headless`.

## Unified `Platform` Entry Point

| Scope | How to access | Dialog / picker owner |
|---|---|---|
| Inside a `Component` (`.awaui` or pure C#) | `Platform.Clipboard`, `Platform.Files`, `Platform.Dialogs`, ... | The component's window |
| With a `Window` instance | `window.Platform.Files` | That window |
| Application-wide | `Application.Current!.Platform.Launcher` | Active window (or main window) |
| DI (`UseHosting`) | Constructor-inject `PlatformServices`, `Clipboard`, `StorageProvider`, `DialogService`, ... or `@inject` / `[Inject]` in components (0.3.2+) | Active window |
| Low-level host (`UIHost` / `UIRoot`) | `host.Platform` / `root.Platform` | That host's window |

- **Automatic owner binding**: `Platform.Files` and `Platform.Dialogs` obtained from a component or window automatically bind that window as the owner.
- **Extension lookup**: use `Platform.Get<T>()` to resolve optional services or window features (`IAppearancePreference`, `IAppActivationService`, etc.), replacing separate `GetService<T>()` and `GetFeature<T>()` calls.
- **Legacy aliases**: `Window.StorageProvider`, `Window.Launcher`, `Window.Notifications`, `Window.MenuBar`, `UIRoot.StorageProvider`, and `UIRoot.Launcher` are `[Obsolete]` forwarders to `Platform` (see [Migrating to AwAUI 0.3.0](../migrating-to-0-3.md)).

> **Design rule**: Keep shared components and ViewModels decoupled from concrete OS backends (`Win32`, `MacOS`, `Android`, `Ios`, `Ohos`). Read `Platform` or inject `AwAUI.Platform` abstractions so CI tests can substitute `AwAUI.Headless` doubles.

## Cross-Platform Service Matrix

| Service | Property on `Platform` | Contract | Desktop | Browser | Android / iOS | HarmonyOS | Headless |
|---|---|---|---|---|---|---|---|
| **Clipboard** | `Platform.Clipboard` | `Clipboard` | Text, HTML, Image, Files, Custom | Text, HTML, Image | Text, HTML | Text, HTML | `HeadlessClipboard` |
| **File / Folder Dialogs** | `Platform.Files` | `StorageProvider` | Open / Save / Folder | File pickers | SAF / UIDocumentPicker | File pickers | `HeadlessStorageProvider` |
| **Dialogs & Message Boxes** | `Platform.Dialogs` | `DialogService` | MessageBox / NSAlert / zenity-kdialog | `alert` / `confirm` | AlertDialog / UIAlertController | ArkTS `showDialog` | `HeadlessDialogService` |
| **URI / File Launcher** | `Platform.Launcher` | `Launcher` | URI, File, Folder, `RevealAsync` | URI (`window.open`) | Intent / `OpenUrl` | Want / URI | `HeadlessLauncher` |
| **App Directories** | `Platform.Paths` | `AppPaths` | AppData, Cache, Config, Temp | Virtual FS | App dirs | App dirs | `HeadlessAppPaths` |
| **System Notifications** | `Platform.Notifications` | `NotificationService` | WinRT / UNUserNotification / libnotify | Web Notifications | Android Channels / UNUserNotification | HarmonyOS Notification | `HeadlessNotificationService` |
| **Native Menu Bar** | `Platform.MenuBar` | `NativeMenuBar` | Win32 / macOS / Linux | — | — | HarmonyOS PC | `HeadlessMenuBar` |
| **System Tray Icon** | `Platform.Tray` | `TrayIconProvider` | Win32 / macOS / Linux (incl. Flatpak & Snap) | — | — | HarmonyOS PC | `HeadlessTrayIconProvider` |
| **Global Hot Keys** | `Platform.HotKeys` | `GlobalHotKeyService` | Win32 / macOS / X11 / Wayland portal | — | — | — | Stub |
| **Displays & HiDPI** | `Platform.Screens` | `Screens` | Multi-monitor + DPI | Viewport screen | Display metrics | NativeDisplay | `HeadlessScreens` |
| **System Share** | `Platform.Share` | `IShareService` | WinRT / NSSharingServicePicker / Linux portal Email | Web Share | Sharesheet / UIActivityViewController | Share | Stub |
| **Preferences** | `Platform.Preferences` | `PreferencesStore` | Persistent key/value store | Storage fallback | Preferences / UserDefaults | Preferences | In-memory fallback (`IsSupported == false` if unimplemented) |
| **Secure Storage** | `Platform.SecureStorage` | `SecureStorage` | Credential / Keychain | — | Keystore / Keychain | HUKS / Asset | Stub |
| **Haptics** | `Platform.Haptics` | `IHapticsService` | — | — | Android / iOS | HarmonyOS | Stub |
| **OS Preferences** | `Platform.Settings` / `Platform.Get<T>()` | `PlatformSettings`, `IAppearancePreference`, `IReducedMotionPreference` | Dark, Accent, HighContrast, ReducedMotion | Media queries | Dark, FontScale, ReducedMotion | Dark, ReducedMotion | `HeadlessPlatformSettings` |

## 1. Clipboard (`Platform.Clipboard`)

`Platform.Clipboard` supports asynchronous text, HTML, bitmap image, file list, custom MIME formats (`SupportedFormats`), and clear operations:

```csharp
await Platform.Clipboard.SetTextAsync("Copied from AwAUI");
string? text = await Platform.Clipboard.GetTextAsync();

// Custom application format (optionally with plain-text fallback)
if (Platform.Clipboard.SupportedFormats.HasFlag(ClipboardFormats.Custom))
    await Platform.Clipboard.SetDataAsync("application/x-myapp-node", bytes, text: "Node");
byte[]? data = await Platform.Clipboard.GetDataAsync("application/x-myapp-node");

await Platform.Clipboard.ClearAsync();
```

## 2. Native File & Folder Pickers (`Platform.Files`)

`Platform.Files` (`StorageProvider`) provides `PickFilesAsync`, `PickSaveFileAsync`, and `PickFolderAsync` returning `PickerResult<T>` to distinguish `Ok`, `Cancelled`, `Unsupported`, and `Failed`. Returned `StorageFile` / `StorageFolder` handles expose portable `OpenReadAsync()` and `OpenWriteAsync()` streams across desktop paths, Android SAF, iOS security-scoped URLs, and Browser files.

```csharp
var options = new FilePickerOptions { Title = "Open Document", AllowMultiple = true };
var markdownType = new FilePickerFileType("Markdown")
{
    Patterns = { "*.md", "*.markdown" },
    MimeTypes = { "text/markdown" },
    AppleUniformTypeIdentifiers = { "net.daringfireball.markdown" },
};
options.FileTypes.Add(markdownType);

var result = await Platform.Files.PickFilesAsync(options, cancellationToken);
switch (result.Status)
{
    case PickerStatus.Ok:
        foreach (var file in result.Value!)
        {
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream);
            string content = await reader.ReadToEndAsync();
        }
        break;
    case PickerStatus.Cancelled:
        break;
    case PickerStatus.Unsupported:
        ShowHint("No file picker is available in this environment.");
        break;
    case PickerStatus.Failed:
        Log(result.Error);
        break;
}

// Save dialog & folder picker
var save = await Platform.Files.PickSaveFileAsync(new FilePickerOptions
{
    Title = "Export Report",
    SuggestedFileName = "report.json",
    DefaultExtension = "json",
});
var folder = await Platform.Files.PickFolderAsync(new FilePickerOptions { Title = "Select Workspace" });
```

> **Note**: Legacy `OpenFilesAsync` / `SaveFileAsync` / `OpenFolderAsync` remain supported and return an empty list or `null` on cancellation.

## 3. Native Dialogs & URI / File Launcher (`Platform.Dialogs`, `Platform.Launcher`)

```csharp
if (await Platform.Dialogs.ConfirmAsync("Delete 3 files?", "This cannot be undone.",
        confirm: "Delete", cancel: "Cancel", destructive: true))
{
    await Platform.Dialogs.ShowMessageAsync("Deleted", kind: MessageBoxKind.Info);
}

// Open web links or reveal a local file in Explorer / Finder / file manager
await Platform.Launcher.LaunchUriAsync(new Uri("https://awaui.com/docs"));
await Platform.Launcher.RevealAsync(exportPath);
```

## 4. Cross-Platform System Notifications (`Platform.Notifications`)

`Platform.Notifications` (`NotificationService`) provides a unified notification API across Windows, macOS, Linux, Browser, Android, iOS, and HarmonyOS, with explicit capability inspection (`NotificationCapabilities`), permission flows, Android 8+ channels, interactive action buttons, and UI-thread activation/dismissal callbacks:

```csharp
var notifications = Platform.Notifications;
if (!notifications.IsSupported) return;

// 1. Register channels (required on Android 8+, safe no-op elsewhere)
if (notifications.Capabilities.HasFlag(NotificationCapabilities.Channels))
{
    await notifications.RegisterChannelAsync(new NotificationChannel("builds", "Build Status")
    {
        Description = "CI build and deployment updates",
        DefaultUrgency = NotificationUrgency.Normal,
    });
}

// 2. Check or request permission
var perm = await notifications.GetPermissionAsync();
if (perm == NotificationPermission.NotDetermined)
{
    perm = await notifications.RequestPermissionAsync();
}
if (perm != NotificationPermission.Granted) return;

// 3. Subscribe to click & dismiss callbacks (always raised on the UI thread)
notifications.Activated += args =>
{
    // args.NotificationId, args.ActionId (null when clicking body), args.Payload
};
notifications.Dismissed += args =>
{
    // args.NotificationId, args.Reason (User, Expired, Programmatic)
};

// 4. Send or update a notification by stable Id
var request = new NotificationRequest
{
    Id = "build-42",
    ChannelId = "builds",
    Title = "Build #42 Succeeded",
    Subtitle = "AwAUI.Desktop",
    Body = "Published Release artifacts in 18s.",
    Urgency = NotificationUrgency.Normal,
    Payload = "build:42",
};
request.Actions.Add(new NotificationAction("open-log", "View Logs"));

string? deliveredId = await notifications.ShowAsync(request);
```

Inspect `notifications.Capabilities` (`Actions`, `Icon`, `Subtitle`, `Silent`, `UpdateById`, `CloseById`, `Channels`, `PermissionRequest`) when tailoring notification UX per platform. Call `CloseAsync(id)` or `ClearAllAsync()` to dismiss active notifications programmatically.

## 5. Native Menu Bars & System Tray Icons (`NativeMenu`, `TrayIcon`)

`NativeMenu` and `NativeMenuItem` are shared by macOS global menus, Win32/Linux window menus, HarmonyOS PC menus, and system tray context menus.

### Native Menu Bar

`Platform.MenuBar` resolves the application-level menu bar (macOS) or the window-level menu bar (Windows / Linux / HarmonyOS PC) automatically:

```csharp
var menu = new NativeMenu();
var fileMenu = new NativeMenu();
fileMenu.Items.Add(new NativeMenuItem("&Save", SaveDocument) { Gesture = "Control+S" });
fileMenu.Items.Add(NativeMenuItem.Separator());
fileMenu.Items.Add(new NativeMenuItem("&Quit", () => Application.Current?.Shutdown()) { Role = NativeMenuItemRole.Quit });

menu.Items.Add(new NativeMenuItem("&File") { Submenu = fileMenu });

if (Platform.MenuBar.IsSupported)
{
    Platform.MenuBar.Menu = menu;
}
```

Whenever you mutate `NativeMenu.Items` or item properties (`Text`, `IsEnabled`, `IsChecked`), call `menu.NotifyChanged()` so the host updates the native menu.

### System Tray Icon (`Platform.Tray` & `TrayIcon`)

```csharp
if (Platform.Tray.IsSupported)
{
    TrayIcon tray = Platform.Tray.Create();
    tray.ToolTip = "AwAUI Sync";
    tray.Title = "Synced";               // macOS status bar text (ignored where unsupported)
    tray.IsTemplateIcon = true;          // Auto-adapts to macOS light/dark menu bar
    tray.ClickBehavior = TrayIconClickBehavior.ClickOpensActionRightClickOpensMenu;
    tray.Menu = trayMenu;
    tray.Clicked += () => RestoreMainWindow();
    tray.IsVisible = true;
}
```

For tray-resident desktop apps that stay running after all windows close, pair `TrayIcon` with `ShutdownMode.OnExplicitShutdown` on `DesktopApplicationLifetime` (which sets `PlatformBackend.ExitOnLastWindowClose = false`). Always `Dispose()` the `TrayIcon` on application exit.

## 6. Displays & HiDPI Geometry (`Platform.Screens`)

Query connected displays, logical bounds, taskbar-excluded working areas, and DPI scale factors via `Platform.Screens`:

```csharp
var screens = Platform.Screens;
if (screens.IsSupported)
{
    Screen primary = screens.Primary;
    // primary.Bounds, primary.WorkingArea, primary.Scaling, primary.IsPrimary
    Screen? current = screens.FromWindow(windowImpl);
    screens.Changed += () => RepositionFloatingPanels();
}
```

## 7. OS Preferences & Accessibility (`Platform.Settings`)

React to system theme, accent color, high-contrast mode, reduced-motion preferences, pointer precision, and mobile font scaling:

- **`IAppearancePreference`** (via `Platform.Get<IAppearancePreference>()`): `PrefersDark` + `Changed` event for automatic light/dark switching.
- **`IReducedMotionPreference`** (via `Platform.Get<IReducedMotionPreference>()`): `PrefersReducedMotion` + `Changed` event to disable or simplify animations.
- **`Platform.Settings`** (`PlatformSettings?`): `AccentColor`, `HighContrast` (CSS `forced-colors: active` / `prefers-contrast: more`), `DoubleClickTime`, `DoubleClickDistance`, `TouchDoubleClickDistance`, `PrimaryPointerCapability` / `AnyPointerCapability` (`Fine` vs `Coarse`), `FontScale` (Android `Configuration.FontScale` / iOS Dynamic Type), and `Changed` event.
- **`AccessibilityBridge`**: Exposed on `WindowImpl.Accessibility` to publish semantic snapshots (`AccessibilitySnapshot`, `AccessibilityPoliteness`) to platform assistive technologies (UI Automation, NSAccessibility, AT-SPI, TalkBack, VoiceOver).

## 8. Mobile & Cross-Device Services

`Platform.Share` and `Platform.Haptics` are first-class properties on `PlatformServices` (desktop hosts also implement `Platform.Share` on Windows, macOS, and Linux via portal / `xdg-email`, and browsers implement Web Share). Additional device services are resolved through `Platform.Get<T>()`:

| Interface / Property | Purpose | Key Members |
|---|---|---|
| **`Platform.Haptics`** (`IHapticsService`) | Tactile haptic feedback | `Perform(HapticFeedbackKind)` (`Light`, `Medium`, `Heavy`, `Selection`, `Success`, `Warning`, `Error`) |
| **`Platform.Share`** (`IShareService`) | Native OS share sheet (`Sharesheet` / `UIActivityViewController` / desktop share / Web Share) | `ShareAsync(ShareRequest)` (`Title`, `Text`, `Uri`, `Files`) |
| **`IAppActivationService`** (`Platform.Get<IAppActivationService>()`) | Deep links, Universal Links, and external file open | `InitialActivation` (cold start) and `Activated` event (warm start) with `AppActivationKind` (`Uri`, `File`) |
| **`ISystemBarsService`** (`Platform.Get<ISystemBarsService>()`) | Status bar & navigation bar foreground contrast | `SetStatusBarStyle(SystemBarStyle)`, `SetNavigationBarStyle(SystemBarStyle)` (`Default`, `LightContent`, `DarkContent`) |
| **`IBackButtonService`** (`Platform.Get<IBackButtonService>()`) | System back button / back gesture routing | `event Action? BackRequested` (UI thread) |

Combine `ISystemBarsService` with `WindowImpl.SafeAreaInsets` (`Thickness` in logical pixels covering notches, rounded corners, and soft keyboards) to build edge-to-edge mobile layouts. See [Mobile Hosting (Android & iOS)](../mobile.md) for full mobile setup examples.

## 9. Multi-Window, Frameless Chrome & Headless Testing

- **Multi-window, owned modals, and custom titlebars**: See [Multi-Window & Modal Dialogs](multi-window.md) for `WindowOptions`, `IWindowChrome`, `WindowCapabilities`, `WindowManager`, `ShowDialogAsync<T>`, and `RequestAttention`.
- **Headless CI test doubles**: `AwAUI.Headless` and `AwAUI.Media` ship deterministic in-memory implementations (`HeadlessClipboard`, `HeadlessStorageProvider`, `HeadlessDialogService`, `HeadlessAppPaths`, `HeadlessNotificationService`, `HeadlessTrayIconProvider`, `HeadlessMenuBar`, `HeadlessLauncher`, `HeadlessScreens`, `HeadlessPlatformSettings`, `HeadlessAppearancePreference`, `HeadlessReducedMotionPreference`, `HeadlessMediaBackend`) so every OS-integrated workflow can be tested without real dialogs or desktop windows.
- **Linux sandbox & localization notes (0.3.0+)**: Flatpak trays register via the unique D-Bus connection name when `--own-name=org.kde.*` is unavailable; Email portal attachment staging copies private `/tmp` files into `~/.var/app/<app-id>/cache/awaui-share/` (Flatpak) or `$SNAP_USER_COMMON/awaui-share/` (Snap). Dialog Yes/No buttons localize via the shared `MessageBoxButtonLabels` table across Android, iOS, and macOS.

## Next Steps

- [Multi-Window & Modal Dialogs](multi-window.md)
- [Cross-Platform Audio & Video Playback](media-playback.md)
- [Platforms & Desktop Hosting](../platforms.md)
- [Mobile Hosting (Android & iOS)](../mobile.md)
- [HarmonyOS Host & Native Integration](../harmonyos.md)
- [Browser Hosting](../browser.md)
- [Testing & Headless UI](../testing.md)

---
# Component Library Overview
Slug: `component-library` | Section: `controls` | Raw: `https://awaui.com/docs/component-library.md`

# Component Library Overview

AwAUI shares **one element tree, CSS cascade engine, layout engine, and rendering pipeline** across a structured **five-layer component ecosystem**. Use this page as the single panoramic map of every component family in AwAUI and how to choose between visual stacks.

> [!TIP]
> Point Claude Code, Cursor, or Codex directly to `https://awaui.com/llms.txt` (concise index + starter kit) or `https://awaui.com/llms-full.txt` (complete documentation + all component snippets), or browse the interactive [Component Atlas](/components) to search and copy ready-to-run `.awaui` snippets.

## Visual Preview

![AwAUI Shadcn Button variants and sizes rendered natively with Tailwind v4 styling and focus rings](/images/controls/shadcn/button.png)

![AwAUI Shadcn DataTable rendered with filtering, column sorting, row selection, and pagination](/images/controls/shadcn/data-table.png)

![AwAUI Fluent DataGrid rendered with virtualized rows, column headers, sorting, and desktop selection styling](/images/controls/fluent/datagrid.png)

![AwAUI Charts LineChart rendered in pure C# with smooth multi-series curves, area fill, gridlines, and legend](/images/controls/charts/line-chart.png)

## Five-Layer Ecosystem at a Glance

![AwAUI Five-Layer Component Ecosystem: shared AwAUI.UI and AwAUI.Controls.Primitives foundation branching into AwAUI.Shadcn + Tailwind v4 and AwAUI.Controls + Fluent + DataGrid, topped by cross-stack AwAUI.Charts and AwAUI.Icons.Lucide](/diagrams/component-ecosystem.svg)

| Stack / Package | Role | Key Components | Best For |
|---|---|---|---|
| **AwAUI.Shadcn** + `AwAUI.Tailwind` | Modern composable UI stack (New York v4) | `Button`, `Card`, `Dialog`, `Sheet`, `Command`, `DataTable`, `Sidebar`, `Bubble`/`Message`, `Chat`/`Tool`/`Trace` (50+ components) | Modern SaaS apps across desktop/web/HarmonyOS, AI apps, Tailwind & AI-assisted workflows |
| **AwAUI.Controls** + `AwAUI.Controls.DataGrid` + `AwAUI.Themes.Fluent` | Classic Fluent desktop suite | `DataGrid`, `TreeDataGrid`, `TreeView`, `TabControl`, `SplitView`, `NumericUpDown`, `ColorPicker` (40+ controls) | Desktop productivity tools, data-heavy enterprise apps, Avalonia / WPF migrations |
| **AwAUI.Charts** | Pure C# vector charts | `LineChart`, `BarChart`, `PieChart`, `ScatterChart`, `CandlestickChart`, `StreamingLineChart` | Dashboards, financial OHLC views, real-time telemetry waveforms, analytics with zero JS bridge |
| **AwAUI.Icons.Lucide** | Curated vector SVG documents | 34 static `LucideIcons.*` properties (33 icons + `MoreHorizontal` alias) rendered via `<Icon>` or `<Svg>` | Cross-stack crisp `currentColor` icons with zero font dependencies and NativeAOT friendliness |
| **AwAUI.UI** + `AwAUI.Controls.Primitives` | Built-in elements & headless primitives | `div`/`text`/`ScrollViewer`, `FocusScope`, `RovingFocusGroup`, `DismissableLayer`, `PopperEngine`, `Virtualizer` | Building custom branded design systems |

**Golden rule for stack selection:** pick **one** primary visual stack per product (**Shadcn** or **Fluent**), then freely layer `AwAUI.Charts`, `AwAUI.Icons.Lucide`, and `AwAUI.UI` / `AwAUI.Controls.Primitives` on top.

## 1. AwAUI.Shadcn Complete Inventory (Modern Composable Stack)

Call `ShadcnTheme.Register()` in `Application.Initialize()` and add `@using AwAUI.Shadcn` in `.awaui` files. Pass Tailwind v4 utilities via `Class="..."`.

| Category | Components | Typical Usage |
|---|---|---|
| **Actions** | `Button`, `ButtonGroup`, `Toggle`, `ToggleGroup` | `<Button Variant="ButtonVariant.Default" Size="ButtonSize.Sm" @onclick="Save">Save</Button>` |
| **Layout & Surface** | `Card` (`CardHeader`/`CardTitle`/`CardDescription`/`CardAction`/`CardContent`/`CardFooter`), `Sidebar`, `ScrollArea`, `Resizable`, `Separator`, `AspectRatio`, `Empty`, `Item` | `<Card Class="p-6"><CardTitle>Overview</CardTitle></Card>` |
| **Forms & Inputs** | `Input`, `InputGroup`, `Textarea`, `InputOTP`, `Checkbox`, `RadioGroup`, `Switch`, `Slider`, `Select`, `NativeSelect`, `Combobox`, `Calendar`, `DatePicker`, `Form`, `Field`, `Label` | `<Input @bind-Value="_query" Placeholder="Search..." />` |
| **Navigation & Menus** | `Tabs`, `Command`, `DropdownMenu`, `ContextMenu`, `NavigationMenu`, `Menubar`, `Breadcrumb`, `Pagination` | `<Tabs DefaultValue="a"><TabsList>...</TabsList></Tabs>` |
| **Overlays & Feedback** | `Dialog`, `AlertDialog`, `Sheet`, `Drawer`, `Popover`, `HoverCard`, `Tooltip`, `Alert`, `Sonner`, `Progress`, `Skeleton`, `Spinner`, `Badge`, `Avatar` (`AvatarGroup`) | `<Dialog @bind-Open="_open"><DialogContent>...</DialogContent></Dialog>` |
| **Data & Display** | `Table`, `DataTable`, `Accordion`, `Collapsible`, `Carousel`, `CodeBlock`, `Kbd` / `KbdGroup` | `<DataTable Rows="@_rows" Columns="@_cols" />` |
| **AI & Chat UI** | `Bubble`, `Message`, `MessageScroller`, `Attachment`, `Questionnaire`, `Chat`, `PromptInput`, `Reasoning`, `ChainOfThought`, `Tool`, `Plan`, `Confirmation`, `Trace`, `ModelSelector` | `<Chat><ChatMessages>...</ChatMessages><ChatFooter>...</ChatFooter></Chat>` |

Quick setup for the Shadcn stack:

```csharp
using AwAUI.Desktop;
using AwAUI.Shadcn;

return AwAppBuilder.Create()
    .UseShadcnTheme()
    .Run<MyApp>(args);
```

Runnable gallery sample:

```sh
dotnet run --project samples/ShadcnGallery/ShadcnGallery.Desktop
```

## 2. AwAUI.Controls + Fluent Complete Inventory (Desktop Suite)

Fluent is enabled automatically when referencing `AwAUI.Desktop.App` (or any `.App` entry package). For manual host composition, call `.ConfigureHost(host => host.UseFluentTheme())` in `Program.cs` to enable classic desktop controls, commands, and MVVM binding patterns familiar to Avalonia and WPF teams.

| Category | Controls | Highlights |
|---|---|---|
| **Data & Collections** | `DataGrid`, `TreeDataGrid`, `ListBox`, `TreeView`, `ItemsControl`, `ItemsRepeater` | `AwAUI.Controls.DataGrid` provides row virtualization, sorting, multi-select, inline editing, and hierarchical trees |
| **Buttons** | `Button`, `ToggleButton`, `RepeatButton`, `DropDownButton`, `SplitButton`, `HyperlinkButton` | Supports accent styling, `Command` binding, and keyboard mnemonics |
| **Inputs & Pickers** | `TextBox`, `MaskedTextBox`, `AutoCompleteBox`, `NumericUpDown`, `ComboBox`, `CheckBox`, `RadioButton`, `Slider`, `ColorPicker`, `Calendar`, `DatePicker`, `CalendarDatePicker`, `TimePicker`, `Form` | Built for high-density desktop settings and structured data entry |
| **Desktop Panels** | `StackPanel`, `Grid`, `WrapPanel`, `DockPanel`, `RelativePanel`, `Canvas`, `Viewbox`, `Decorator`, `GridSplitter` | Complements CSS Flex/Grid and eases XAML migrations |
| **Navigation & Feedback** | `TabControl`, `TabStrip`, `SplitView`, `Carousel`, `Menu`, `ContextMenu`, `MenuFlyout`, `Separator`, `InfoBar`, `ProgressBar`, `ProgressRing`, `Expander`, `ToolTip`, `Popup`, `SelectableTextBlock`, `TransitioningContentControl` | Covers multi-document workbenches and desktop status banners |

Quick setup for the Fluent stack (default in `AwAUI.Desktop.App`):

```csharp
return AwAppBuilder.Create()
    .Run<MyApplication>(args);
```

Runnable catalog sample:

```sh
dotnet run --project samples/ControlCatalog/ControlCatalog.Desktop
```

## 3. Charts (`AwAUI.Charts`) & Icons (`AwAUI.Icons.Lucide`)

Both packages render through AwAUI's pure C# vector pipeline with zero JavaScript bridges, targeting desktop, WebAssembly, Android, iOS, and HarmonyOS identically.

```razor
@using AwAUI.Charts
@using AwAUI.Icons.Lucide

<div class="flex flex-col gap-4">
    <div class="flex items-center gap-2">
        <Icon Document="@LucideIcons.LayoutDashboard" Size="18px" />
        <text class="font-semibold">Frame Time &amp; Throughput</text>
    </div>
    <LineChart Series="@_metrics" Smooth="true" ShowGridLines="true" ShowCrosshair="true" />
</div>
```

- [`LineChart`](controls/charts/line-chart.md): multi-series polylines and Catmull-Rom smooth curves, area fill, Min-Max decimation, viewport zoom/pan, and split-layer hover crosshairs.
- [`BarChart`](controls/charts/bar-chart.md): `BarChartMode.Grouped` and `BarChartMode.Stacked` bar charts with corner radius, gridlines, and value labels.
- [`PieChart`](controls/charts/pie-chart.md): pie and donut charts via `InnerRadiusRatio`, slice highlighting, and legend integration.
- [`ScatterChart`](controls/charts/scatter-chart.md): 2D scatter and 3-variable bubble plots with per-point radii/colors, `ChartViewportController` zoom/pan, and O(1) `ChartSpatialIndex` hit-testing.
- [`CandlestickChart`](controls/charts/candlestick-chart.md): financial OHLC candles (`OhlcCandle`), automatic visible-window Y rescaling, dual crosshairs, and `ChartSyncGroup` multi-pane synchronization.
- [`StreamingLineChart`](controls/charts/streaming-line-chart.md): zero-allocation real-time waveforms backed by fixed-capacity `RingBufferSeries` and automatic per-pixel-column Min-Max decimation.
- [`LucideIcons` / `Icon` / `Svg`](controls/icons/lucide-icon.md): `AwAUI.Icons.Lucide` does not define a `<LucideIcon>` tag; instead it ships 34 curated static `SvgDocument` properties (`33` distinct Lucide icons plus the `MoreHorizontal` alias for `Ellipsis`) rendered via `<Icon Document="@LucideIcons.Search" />` or `<Svg Document="@LucideIcons.Search" />`.

## 4. Headless Primitives (`AwAUI.Controls.Primitives`)

Both Shadcn and Fluent stacks share unstyled accessibility and interaction primitives so custom design systems never rebuild complex state machines from scratch:

- **Focus management**: `FocusScope` (modal focus trapping and restoration), `RovingFocusGroup` (arrow-key roving focus).
- **Overlays & positioning**: `DismissableLayer` (Escape / outside-pointer dismissal), `PopperEngine` (flip, shift, and collision avoidance), `SubmenuGraceArea` (diagonal safe-triangle hit zone).
- **Virtualization & state**: `Virtualizer` (`PrefixSumTree` for O(log N) large-list scrolling), `SelectionModel`, `ControllableState<T>`, and `PresenceGate`.

## 5. Stack Selection & Interoperability Boundaries

Choose **one** primary visual stack per product, then layer cross-stack visuals and primitives freely:

| Combination | Recommendation | Engineering guidance |
|---|---|---|
| `Shadcn` + `Charts` + `Lucide` | Recommended | Default modern product stack; shared CSS tokens and `currentColor` icons |
| `Fluent` + `DataGrid` + `Charts` + `Lucide` | Recommended | Standard desktop LOB stack with native light/dark Fluent tokens |
| `Shadcn` shell + isolated `DataGrid` island | Acceptable with care | Wrap `DataGrid` in a dedicated boundary component and align its CSS custom properties |
| Mixing Fluent & Shadcn `Button`/`Input` side by side | Avoid | Creates conflicting focus rings, height cadence, spacing tokens, and cascade rules |

> [!WARNING]
> Do not register both `UseFluentTheme()` and `ShadcnTheme.Register()` unconditionally in the same `UIHost`. Both packages install root-level theme variables and reset rules whose cascade order can collide.

When planning binary size for desktop, mobile, or WebAssembly targets, keep your package references scoped to the visual stack you actually ship. Unused controls do not impose runtime registration overhead.

> [!TIP]
> Because `.awaui` compiles to static C# with zero runtime XAML reflection, unused component stacks and unreferenced controls are stripped automatically during IL Trimming and NativeAOT builds.

## Deep-Dive Component Guides

- **Shadcn Stack**: [Shadcn Overview & Theming](shadcn-overview.md) · [Actions & Form Inputs](shadcn-actions-inputs.md) · [Layout & Navigation](shadcn-layout-navigation.md) · [Overlays & Feedback](shadcn-overlays-feedback.md) · [Data Tables & AI Chat UI](shadcn-data-ai.md)
- **Fluent Desktop Stack**: [Fluent Desktop Controls](fluent-controls.md) · [DataGrid & TreeDataGrid](fluent-datagrid.md) · [Lists, TreeView & Virtualization](fluent-collections.md)
- **Charts & Icons**: [Pure C# Charts & Lucide Icons](charts-and-icons.md) · [LineChart](controls/charts/line-chart.md) · [BarChart](controls/charts/bar-chart.md) · [PieChart](controls/charts/pie-chart.md) · [ScatterChart](controls/charts/scatter-chart.md) · [CandlestickChart](controls/charts/candlestick-chart.md) · [StreamingLineChart](controls/charts/streaming-line-chart.md) · [Lucide Icons, Icon & Svg](controls/icons/lucide-icon.md)
- **Primitives & Interactive Atlas**: [Headless Primitives](headless-primitives.md) · Explore [Component Atlas](/components) or pass `https://awaui.com/llms.txt` / `https://awaui.com/llms-full.txt` to your AI coding assistant.

---
# Fluent Desktop Controls Guide
Slug: `fluent-controls` | Section: `fluent` | Raw: `https://awaui.com/docs/fluent-controls.md`

# Fluent Desktop Controls Guide

`AwAUI.Controls` paired with `AwAUI.Themes.Fluent` provides AwAUI's classic desktop control stack for high-density business applications, internal tools, and teams migrating from Avalonia or WPF. It runs on the exact same `AwAUI.UI` element tree, CSS cascade, layout engine, and GPU/software renderers as the [Shadcn Stack](shadcn-overview.md), while exposing desktop control semantics, MVVM `ICommand` routing, `FormContext` validation, and native compact density.

![Fluent desktop button variants including accent, standard, toggle, split, dropdown, repeat, and hyperlink controls](/images/controls/fluent/buttons.png)

## Architecture & Choosing Fluent vs. Shadcn

The Fluent stack separates headless interaction logic, desktop controls, and visual styling into focused packages:

| Package | Responsibility | Typical Entry Point |
|---|---|---|
| `AwAUI.Controls` | Standard desktop controls (`Button`, `TextBox`, `NumericUpDown`, `ComboBox`, `SplitView`, `InfoBar`, `ListBox`, `TreeView`, panels) and `AwAUI.Controls.Primitives` | `@using AwAUI.Controls` |
| `AwAUI.Themes.Fluent` | Bundled Fluent stylesheet (`fluent.css`), `--aw-*` design tokens, `FluentThemeVariant` switching, and compact density | `host.UseFluentTheme()` |
| `AwAUI.Controls.DataGrid` | Virtualized `DataGrid` and hierarchical `TreeDataGrid` with typed sources | `@using AwAUI.Controls.DataGrid` |

Choose the right stack based on your application ergonomics:

| Dimension | Fluent Stack (`AwAUI.Controls` + `AwAUI.Themes.Fluent`) | Shadcn Stack (`AwAUI.Shadcn`) |
|---|---|---|
| Primary target | Classic desktop LOB apps, IDE/tool windows, Avalonia/WPF migrations | Modern SaaS dashboards, web-inspired apps, AI chat interfaces |
| Styling model | Bundled `fluent.css` with `--aw-*` tokens, `[part="..."]` hooks, and compact mode | New York v4 neutral tokens, Tailwind v4 utilities, `TailwindMerge`, `Cva` |
| Control semantics | Desktop conventions (`IsAccent`, `Command`, `Watermark`, `SplitView`, `DockPanel`) | Composable primitives (`AsChild`, `Dialog`, `Sheet`, `Command`, AI elements) |
| Interoperability | Full — can mix with Tailwind layout utilities and headless primitives on the same page | Full — shares `AwAUI.Controls.Primitives` and the same `UIRoot` |

## Enabling `FluentTheme`, Variants & Compact Density

When using `AwAUI.Desktop.App` (or any 0.3 `.App` entry package), `FluentTheme` is registered automatically by default. Use `.ConfigureHost(...)` when you want to customize the initial variant or compact density (or call `host.UseFluentTheme()` explicitly when composing a host without an `.App` package):

```csharp
using AwAUI.Desktop;
using AwAUI.Themes.Fluent;

return AwAppBuilder.Create()
    .ConfigureHost(host =>
    {
        FluentTheme.SetVariant(host.Root, FluentThemeVariant.System);
        FluentTheme.SetCompact(host.Root, compact: false);
    })
    .Run<DesktopApplication>(args);
```

Run the interactive desktop catalog to inspect every control live:

```sh
dotnet run --project samples/ControlCatalog/ControlCatalog.Desktop
```

### Runtime Palette & Density Switching

Switch palettes or compact density at runtime on any window's `UIRoot`:

```csharp
using AwAUI.Themes.Fluent;
using AwAUI.UI;

// Follow OS color scheme and forced-colors / prefers-contrast media queries
FluentTheme.SetVariant(root, FluentThemeVariant.System);

// Or force an explicit palette (writes data-theme="light" | "dark" | "high-contrast")
FluentTheme.SetVariant(root, FluentThemeVariant.Dark);
FluentTheme.SetVariant(root, FluentThemeVariant.HighContrast);

// Toggle high-density desktop spacing (writes or removes data-aw-compact)
FluentTheme.SetCompact(root, compact: true);
```

When `FluentThemeVariant.System` is active, `fluent.css` automatically reacts to `@media (prefers-color-scheme: dark)` and `@media (forced-colors: active), (prefers-contrast: more)`.

### CSS Cascade Layers & Design Tokens

`fluent.css` declares an explicit cascade layer order so application styles override Fluent defaults cleanly without `!important`:

```css
@layer theme, base, aw-controls-defaults, aw-fluent-tokens, aw-fluent-controls, components, utilities;
```

Customize the Fluent theme globally or per subtree by overriding `--aw-*` custom properties:

| Token Group | CSS Variables | Default (Light) / Compact |
|---|---|---|
| Surfaces & Text | `--aw-bg`, `--aw-surface`, `--aw-text`, `--aw-text-muted`, `--aw-border` | `#f3f3f3`, `#ffffff`, `#1b1b1b`, `#616161`, `#d1d1d1` |
| Accent & Focus | `--aw-accent`, `--aw-accent-text`, `--aw-accent-hover`, `--aw-accent-pressed`, `--aw-focus` | `#005fb8`, `#ffffff`, `#00549f`, `#004578`, `#005fb8` |
| Semantic Status | `--aw-danger`, `--aw-success`, `--aw-warning` | `#b10e1e`, `#0f7b0f`, `#9d5d00` |
| Control Chrome | `--aw-control`, `--aw-control-hover`, `--aw-control-pressed`, `--aw-control-edge`, `--aw-input-edge` | `#ffffff`, `#f5f5f5`, `#ebebeb`, `#b3b3b3`, `#707070` |
| Disabled State | `--aw-disabled-surface`, `--aw-disabled-border`, `--aw-disabled-text` | `#ededed`, `#cccccc`, `#727272` |
| Typography & Radius | `--aw-font-family`, `--aw-font-size`, `--aw-line-height`, `--aw-radius` | `system-ui, "Segoe UI", sans-serif`, `14px`, `20px`, `4px` |
| Density & Spacing | `--aw-control-height`, `--aw-control-padding-x`, `--aw-control-padding-y`, `--aw-control-gap`, `--aw-content-padding`, `--aw-textarea-height` | Standard: `32px / 12px / 4px / 8px / 12px / 80px` — Compact: `26px / 8px / 2px / 6px / 8px / 64px` |

```css
@layer components {
  :root[data-aw-fluent] {
    --aw-accent: #0f6cbd;
    --aw-accent-hover: #115ea3;
    --aw-radius: 6px;
  }
}
```

## Control Families Overview

Every control in `AwAUI.Controls` exposes stable `aw-*` class names, semantic `[part="..."]` attributes, and controlled/uncontrolled state pairs (`Value` + `DefaultValue` + `ValueChanged`):

| Category | Controls | Detailed Reference |
|---|---|---|
| Buttons & Commands | `Button` (`IsAccent`, `Command`, `CommandParameter`), `ToggleButton`, `RepeatButton` (`Delay`, `Interval`), `DropDownButton`, `SplitButton`, `ToggleSplitButton`, `HyperlinkButton` (`NavigateUri`, `OnNavigate`) | [Buttons](controls/fluent/buttons.md) |
| Text & Numeric Entry | `TextBox` (`Watermark`, `AcceptsReturn`, `IsPassword`, `InnerLeftContent`, `InnerRightContent`), `MaskedTextBox`, `Label` (`Target`), `NumericUpDown` (`Minimum`, `Maximum`, `Increment`, `FormatString`, `Culture`, `ClipValueToMinMax`) | [TextBox](controls/fluent/textbox.md), [NumericUpDown](controls/fluent/numeric-up-down.md) |
| Selection & Pickers | `ComboBox` (`ItemsSource`, `SelectedIndex`, `Placeholder`, `ItemText`, `IsItemEnabled`), `AutoCompleteBox`, `CheckBox` (`IsThreeState`), `ToggleSwitch`, `RadioButton` (`GroupName`), `Slider`, `ColorPicker`, `Calendar`, `DatePicker`, `CalendarDatePicker`, `TimePicker`, `Form` | [Inputs & Pickers](controls/fluent/inputs-pickers.md), [ComboBox & AutoComplete](controls/fluent/combobox-autocomplete.md), [Date & Time Pickers](controls/fluent/date-time-pickers.md), [ColorPicker](controls/fluent/color-picker.md) |
| Classic Desktop Panels | `StackPanel`, `WrapPanel`, `Grid`, `UniformGrid`, `DockPanel` (`data-dock`), `RelativePanel`, `GridSplitter`, `Viewbox`, `Canvas` (`data-canvas-left/top/right/bottom`), `Decorator`, `Border`, `ScrollViewer` | [Layout Panels](controls/fluent/panels.md), [Layout Engine](layout.md) |
| Navigation & Overlays | `SplitView` (`Inline`, `Overlay`, `CompactInline`, `CompactOverlay`), `TabControl`, `TabStrip`, `Carousel`, `TransitioningContentControl`, `Menu`, `ContextMenu`, `MenuFlyout`, `Popup`, `Flyout`, `ToolTip`, `DialogHost`, `Separator` | [SplitView & TabControl](controls/fluent/splitview-tabcontrol.md), [Navigation & Menus](controls/fluent/navigation-menus.md), [Menus & Flyouts](controls/fluent/menus-flyouts.md) |
| Feedback & Status | `InfoBar` (`Informational`, `Success`, `Warning`, `Error`), `ProgressBar` (`IsIndeterminate`, `ShowProgressText`, `ProgressTextFormat`), `ProgressRing`, `Expander`, `SelectableTextBlock` | [InfoBar & Progress](controls/fluent/infobar-progress.md) |
| Lists, Trees & Tables | `ItemsControl`, `ItemsRepeater`, `ListBox`, `TreeView`, `DataGrid`, `TreeDataGrid` | [Virtualized Collections](fluent-collections.md), [DataGrid & TreeDataGrid](fluent-datagrid.md) |

![Fluent InfoBar severity banners paired with determinate and indeterminate ProgressBar and ProgressRing indicators](/images/controls/fluent/infobar-progress.png)

## End-to-End Desktop Settings Shell Example

The example below combines a compact-inline `SplitView` shell, `Form` validation, desktop inputs (`TextBox`, `NumericUpDown`, `ComboBox`, `ToggleSwitch`, `CheckBox`), command buttons, runtime `FluentTheme` switching, and `InfoBar`/`ProgressBar` feedback:

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives
@using AwAUI.Themes.Fluent

<SplitView DisplayMode="SplitViewDisplayMode.CompactInline"
           OpenPaneLength="240"
           CompactPaneLength="48"
           IsPaneOpen="@_paneOpen.Value"
           IsPaneOpenChanged="@(open => _paneOpen.Value = open)"
           Trigger="☰"
           TriggerAriaLabel="Toggle navigation pane"
           PaneAriaLabel="Settings navigation"
           class="h-full">
    <Pane>
        <div class="flex flex-col gap-2 p-3">
            <ToggleButton IsChecked="@_compact.Value" IsCheckedChanged="@ToggleCompact">
                Compact density
            </ToggleButton>
            <Button OnClick="@(_ => SetPalette(FluentThemeVariant.Light))">Light theme</Button>
            <Button OnClick="@(_ => SetPalette(FluentThemeVariant.Dark))">Dark theme</Button>
            <Button OnClick="@(_ => SetPalette(FluentThemeVariant.HighContrast))">High contrast</Button>
        </div>
    </Pane>
    <CompactPane>
        <div class="flex flex-col items-center gap-2 py-3">
            <Button AriaLabel="Toggle density" OnClick="@(_ => ToggleCompact(!_compact.Value))">⇄</Button>
        </div>
    </CompactPane>

    <div class="flex flex-col gap-4 p-5 max-w-xl">
        <InfoBar Severity="InfoBarSeverity.Success" Title="Workspace ready"
                 Message="Settings are validated through FormContext before saving."
                 IsOpen="@_saved.Value" IsOpenChanged="@(open => _saved.Value = open)" />

        <Form Context="@_form" OnValid="@(_ => SaveSettings())">
            <div class="flex flex-col gap-3">
                <Label Target="server-host">Host address</Label>
                <TextBox Id="server-host" Name="host" Required="true" Watermark="127.0.0.1"
                         Text="@_host.Value" TextChanged="@(v => _host.Value = v)" />

                <Label Target="server-port">Listen port</Label>
                <NumericUpDown Id="server-port" Name="port" Value="@_port.Value" ValueChanged="@(v => _port.Value = v)"
                               Minimum="1024" Maximum="65535" Increment="1" ClipValueToMinMax="true" />

                <ComboBox Name="renderer" ItemsSource="@_renderers" Placeholder="Select renderer"
                          SelectedIndex="@_rendererIndex.Value" SelectedIndexChanged="@(i => _rendererIndex.Value = i)" />

                <ToggleSwitch IsChecked="@_autoReload.Value" IsCheckedChanged="@(v => _autoReload.Value = v)">
                    Enable hot reload
                </ToggleSwitch>
                <CheckBox IsChecked="@_telemetry.Value" IsCheckedChanged="@(v => _telemetry.Value = v)" IsThreeState="true">
                    Include diagnostic metrics
                </CheckBox>

                <ProgressBar Value="@_progress.Value" Maximum="100" ShowProgressText="true" />

                <div class="flex items-center gap-2 pt-2">
                    <Button IsAccent="true" OnClick="@(_ => _form.Submit())">Save configuration</Button>
                    <RepeatButton Delay="300" Interval="80" OnClick="@(_ => _progress.Value = Math.Min(100, _progress.Value + 5))">
                        Test +5%
                    </RepeatButton>
                    <HyperlinkButton NavigateUri="https://awaui.com/docs" OnNavigate="@(uri => OpenExternal(uri))">
                        Documentation
                    </HyperlinkButton>
                </div>
            </div>
        </Form>
    </div>
</SplitView>

@code {
    readonly FormContext _form = new();
    readonly State<bool> _paneOpen = new(true);
    readonly State<bool> _compact = new(false);
    readonly State<bool> _saved = new(false);
    readonly State<string> _host = new("127.0.0.1");
    readonly State<double?> _port = new(5288);
    readonly State<int> _rendererIndex = new(0);
    readonly State<bool> _autoReload = new(true);
    readonly State<bool?> _telemetry = new(null);
    readonly State<double> _progress = new(65);
    readonly string[] _renderers = ["GPU (Auto)", "Vulkan", "Software"];

    void SetPalette(FluentThemeVariant variant)
    {
        if (Root is { } root) FluentTheme.SetVariant(root, variant);
    }

    void ToggleCompact(bool compact)
    {
        _compact.Value = compact;
        if (Root is { } root) FluentTheme.SetCompact(root, compact);
    }

    void SaveSettings() => _saved.Value = true;
    void OpenExternal(Uri uri) => Console.WriteLine($"Open: {uri}");
}
```

## Keyboard, Accessibility & NativeAOT

- **Single tab stops & ARIA contracts**: `NumericUpDown` exposes `role="spinbutton"` with culture-invariant `aria-valuemin`/`aria-valuemax`/`aria-valuenow` while keeping its spinner buttons out of the tab order (`tabindex="-1"`). `NumericUpDown` handles `ArrowUp`/`ArrowDown` (`±1 * Increment`), `PageUp`/`PageDown` (`±10 * Increment`), and `Home`/`End` (`Minimum`/`Maximum`).
- **Live regions**: `InfoBar` automatically maps `Informational`, `Success`, and `Warning` to `role="status"` (`aria-live="polite"`) and `Error` to `role="alert"` (`aria-live="assertive"`).
- **Focus restoration**: `SplitView` in `Overlay` or `CompactOverlay` mode wires `DismissableLayer` for light-dismiss and restores keyboard focus to the trigger or prior control after closing.
- **NativeAOT safe by design**: `AwAUI.Controls` and `AwAUI.Themes.Fluent` parse embedded CSS without runtime XAML loaders or reflection-heavy bindings. Pair with [NativeAOT Publishing](native-aot.md) for fast startup desktop binaries.

## Common Pitfalls & Best Practices

> [!WARNING]
> **Raise `ICommand.CanExecuteChanged` on the UI thread.** `Button`, `RepeatButton`, `SplitButton`, and `HyperlinkButton` subscribe directly to `ICommand.CanExecuteChanged` and call `Invalidate()`. Raising the event from a background thread will bypass UI-thread synchronization.

> [!WARNING]
> **`HyperlinkButton` does not launch URLs automatically.** It validates that `NavigateUri` is a well-formed absolute `http` or `https` URI and reports the validated `Uri` through `OnNavigate`, leaving platform launch policy to your application.

> [!TIP]
> **Understand `SplitView` slot lifetimes.** In `CompactInline` and `CompactOverlay` modes, `SplitView` unmounts the inactive slot (`Pane` vs. `CompactPane`), including any popups or portals owned inside it. Keep persistent state outside the slot templates, and constrain the `SplitView` height when using overlay modes.

> [!TIP]
> **Prefer CSS Flexbox/Grid for new views; keep classic panels for migrations.** New screens benefit from standard CSS `flex` and `grid` (see [Layout Engine](layout.md)), while `DockPanel`, `GridSplitter`, `RelativePanel`, and `Viewbox` preserve Avalonia/WPF layout idioms during incremental migration.

## Related Guides & Next Steps

- High-throughput tables and trees: [DataGrid & TreeDataGrid Guide](fluent-datagrid.md)
- Lists, trees, and virtualization: [Lists, TreeView & Virtualized Collections](fluent-collections.md)
- Token architecture & theming: [Themes & Design Tokens](themes-tokens.md)
- Building custom controls on primitives: [Headless Primitives & Custom Design Systems](headless-primitives.md)
- Coming from Avalonia or WPF: [Migrating from Avalonia](migrating-from-avalonia.md)

---
# DataGrid & TreeDataGrid Guide
Slug: `fluent-datagrid` | Section: `fluent` | Raw: `https://awaui.com/docs/fluent-datagrid.md`

# DataGrid & TreeDataGrid Guide

`AwAUI.Controls.DataGrid` provides two high-throughput virtualized grid controls for desktop, browser, and HarmonyOS data workflows: **`DataGrid`** for flat editable tables and **`TreeDataGrid`** for reflection-free flat or hierarchical multi-column trees. Both own an internal `Virtualizer` and `ScrollController` so only rows inside the viewport (plus `Overscan`) are realized and drawn.

![Fluent DataGrid showing sticky sortable column headers, horizontal grid lines, selection highlight, checkbox column, and inline text editing](/images/controls/fluent/datagrid.png)

## Choosing Between `DataGrid`, `TreeDataGrid`, and Shadcn `DataTable`

Pick the grid whose data access model and feature set match your workload:

| Capability | `DataGrid` | `TreeDataGrid` | Shadcn `DataTable` |
|---|---|---|---|
| Data source | `IEnumerable? ItemsSource` (with optional `INotifyCollectionChanged`) | `FlatTreeDataGridSource<T>` or `HierarchicalTreeDataGridSource<T>` | Typed array/list with Shadcn table composition |
| Column access | Reflection-based `Binding` property paths (`"Address.City"`) or `DataGridTemplateColumn` | Strongly typed delegates (`TextColumn<T>`, `TemplateColumn<T>`, `HierarchicalExpanderColumn<T>`) | Declarative render callbacks |
| Hierarchy | Flat rows only | Multi-level expandable/collapsible tree rows | Flat rows |
| In-place editing | Built-in (`DataGridTextColumn`, `DataGridCheckBoxColumn`, `F2`/`Enter`/`Escape`) | Display & custom interactive `TemplateColumn<T>` | Custom cell editors |
| Virtualization | Fixed-height `O(1)` vertical virtualization (`IsVirtualized = true`) | Fixed-height `O(1)` vertical virtualization (`IsVirtualized = true`) | Standard or virtualized wrapper |
| NativeAOT safety | Requires trimming preservation for `Binding` paths, or `DataGridTemplateColumn` | **100% reflection-free & NativeAOT safe by default** | NativeAOT safe |

For lightweight web-style tables paired with Tailwind utilities, see [Data Tables & AI Chat UI (Shadcn)](shadcn-data-ai.md).

## `DataGrid`: End-to-End Editable Table

Add `AwAUI.Controls.DataGrid` and configure columns in C# or markup. `DataGrid` snapshots `ItemsSource` on assignment and `INotifyCollectionChanged` updates; scrolling, sorting, and selection never re-enumerate the source.

```razor
@using AwAUI.Controls
@using AwAUI.Controls.DataGrid
@using AwAUI.UI
@using System.Collections.ObjectModel

<div class="flex flex-col gap-3 h-full min-h-0">
    <div class="flex items-center gap-2">
        <Button IsAccent="true" OnClick="@(_ => AddRow())">Add service</Button>
        <Button OnClick="@(_ => _grid.Current?.Refresh())">Refresh</Button>
        <span class="text-sm">Selected: @_selectedSummary.Value</span>
    </div>

    <DataGrid ItemsSource="@_deployments"
              Columns="@_columns"
              AutoGenerateColumns="false"
              RowHeight="32"
              HeaderHeight="34"
              GridLines="DataGridGridLines.Horizontal"
              HeadersVisibility="DataGridHeadersVisibility.Column"
              SelectionMode="SelectionMode.Extended"
              CanUserSortColumns="true"
              RowKey="@(row => ((DeploymentRow)row!).Id)"
              SelectionChanged="@OnSelectionChanged"
              Style="flex: 1; min-height: 0;" />
</div>

@code {
    readonly Ref<DataGrid> _grid = new();
    readonly State<string> _selectedSummary = new("none");
    readonly ObservableCollection<DeploymentRow> _deployments =
    [
        new("svc-api", "AwAUI.Server.Api", "linux-x64", 128.4, true),
        new("svc-web", "AwAUI.Server.Web", "linux-x64", 214.0, false),
        new("svc-worker", "Telemetry.Worker", "osx-arm64", 64.2, true),
    ];

    readonly IList<DataGridColumn> _columns =
    [
        new DataGridTextColumn
        {
            Header = "Service",
            Binding = nameof(DeploymentRow.Service),
            Width = DataGridLength.Star(2),
            MinWidth = 140,
        },
        new DataGridTextColumn
        {
            Header = "Runtime",
            Binding = nameof(DeploymentRow.Target),
            Width = DataGridLength.Pixel(120),
        },
        new DataGridTextColumn
        {
            Header = "Memory (MB)",
            Binding = nameof(DeploymentRow.MemoryMb),
            FormatString = "N1",
            Width = DataGridLength.Auto,
        },
        new DataGridCheckBoxColumn
        {
            Header = "AOT",
            Binding = nameof(DeploymentRow.IsAot),
            Width = 76,
        },
        new DataGridTemplateColumn
        {
            Header = "Profile",
            Width = DataGridLength.Star(1),
            SortMemberPath = nameof(DeploymentRow.Target),
            CellTemplate = row => new Text(((DeploymentRow)row!).IsAot ? "NativeAOT" : "JIT"),
        },
    ];

    void OnSelectionChanged(DataGridSelectionChangedEventArgs args)
    {
        _selectedSummary.Value = args.SelectedItems.Count == 0
            ? "none"
            : $"{args.SelectedItems.Count} row(s), primary #{args.SelectedIndex}";
    }

    void AddRow() => _deployments.Add(new($"svc-{_deployments.Count + 1}", "Edge.Proxy", "linux-x64", 48.0, true));

    sealed class DeploymentRow(string id, string service, string target, double memoryMb, bool isAot)
    {
        public string Id { get; } = id;
        public string Service { get; set; } = service;
        public string Target { get; set; } = target;
        public double MemoryMb { get; set; } = memoryMb;
        public bool IsAot { get; set; } = isAot;
    }
}
```

### Column Types & `DataGridLength` Sizing

`DataGridColumn` supports `Header`, `Binding`, `SortMemberPath`, `Width`, `MinWidth` (default `24`), `MaxWidth`, `CanUserSort`, `SortDirection`, `Comparer`, `IsReadOnly`, and read-only `ActualWidth`:

| Column Type | Built-in Behavior | Key Members |
|---|---|---|
| `DataGridTextColumn` | Displays formatted text and opens an inline `Input` (`.aw-datagrid-editor`) on edit | `Binding`, `FormatString`, `Formatter` (`Func<object?, string?>?`) |
| `DataGridCheckBoxColumn` | Displays a checkbox indicator and toggles boolean properties on click, `Space`, or `Enter` | `Binding`, `IsReadOnly` |
| `DataGridTemplateColumn` | Custom read-only cell content (`CanEdit` is always `false`) | `CellTemplate` (`Func<object?, Node>?`), `SortMemberPath` |

Column widths use `DataGridLength` (falling back to the grid's `ColumnWidth`, which defaults to `DataGridLength.Star(1)`):

- `DataGridLength.Pixel(160)` (or implicit `double`, e.g. `Width = 160`): fixed logical pixels.
- `DataGridLength.Star(2)`: weighted share of remaining viewport width after fixed and auto columns.
- `DataGridLength.Auto`: estimated from header and sampled cell text width.

### Sorting, Selection & In-Place Editing

1. **Stable single-column sorting**: Clicking a sortable column header cycles `DataGridSortDirection.None` → `Ascending` → `Descending` → `None` and clears other columns' directions. Equal values preserve source order. Supply `SortMemberPath` or a custom `IComparer` for derived sort keys.
2. **Selection with identity preservation**: `DataGrid` uses `AwAUI.Controls.DataGrid.SelectionMode` (`Single`, `Multiple`, `Extended`) backed by `SelectionModel<int>`. When sorting or refreshing data, `DataGrid` remaps selection onto the surviving row references first and then by `RowKey` (or value equality), so selected rows follow their data rather than staying pinned to an old index. Use `IsSelectionControlled="true"` when driving `SelectedItem` or `SelectedIndex` externally on every build, and call `SelectAll()` or `ClearSelection()` for toolbar commands.
3. **In-place editing & validation**: Double-click a cell or press `F2` / `Enter` to begin editing (or call `BeginEdit()`, `CommitEdit()`, `CancelEdit()`, and `SetEditText()` programmatically). `Enter` commits and moves down one row; `Tab` / `Shift+Tab` commits and advances to the adjacent cell; `Escape` reverts the draft. If type conversion or the property setter fails, `CommitEdit()` returns `false`, keeps the editor open, sets `IsEditInvalid = true`, and marks the cell `data-invalid`.

## `TreeDataGrid`: Typed Flat & Hierarchical Grids

`TreeDataGrid` replaces reflection-based string paths with strongly typed `TreeDataGridSource` implementations and generic columns:

- **`FlatTreeDataGridSource<T>`**: Flat, high-throughput rows with zero reflection.
- **`HierarchicalTreeDataGridSource<T>`**: Flattens expanded branches on demand using `childrenSelector` and an optional `hasChildrenSelector`, preserving `O(1)` fixed-height row virtualization.

![Fluent TreeDataGrid displaying an indented multi-column hierarchy with expand/collapse chevrons, metadata columns, and row selection](/images/controls/fluent/treedatagrid.png)

```razor
@using AwAUI.Controls
@using AwAUI.Controls.DataGrid
@using AwAUI.UI

<div class="flex flex-col gap-2 h-full min-h-0">
    <div class="flex items-center gap-2">
        <Button OnClick="@(_ => _source.ExpandAll())">Expand all</Button>
        <Button OnClick="@(_ => _source.CollapseAll())">Collapse all</Button>
    </div>

    <TreeDataGrid Source="@_source"
                  RowHeight="30"
                  HeaderHeight="32"
                  SelectionMode="SelectionMode.Extended"
                  CanUserSortColumns="true"
                  Style="flex: 1; min-height: 0;" />
</div>

@code {
    readonly HierarchicalTreeDataGridSource<FileNode> _source;

    public WorkspaceExplorer()
    {
        var roots = new[]
        {
            new FileNode("src", isDirectory: true, bytes: 0, status: "Folder", children:
            [
                new FileNode("Program.cs", false, 1_840, "Modified"),
                new FileNode("App.awaui", false, 4_210, "Clean"),
            ]),
            new FileNode("README.md", false, 2_560, "Clean"),
        };

        _source = new HierarchicalTreeDataGridSource<FileNode>(
            roots,
            node => node.Children,
            node => node.IsDirectory);

        _source.Columns.Add(new HierarchicalExpanderColumn<FileNode>(
            new TextColumn<FileNode>("Name", n => n.Name, DataGridLength.Star(2)))
        {
            IndentSize = 18,
        });
        _source.Columns.Add(new TextColumn<FileNode>("Size", n => n.Bytes, DataGridLength.Pixel(110))
        {
            Formatter = v => v is long b && b > 0 ? $"{b:N0} B" : "—",
        });
        _source.Columns.Add(new TemplateColumn<FileNode>("Status", BuildStatus, DataGridLength.Pixel(110))
        {
            SortBy = n => n.Status,
        });
        _source.SetExpanded(roots[0], true);
    }

    static Node BuildStatus(FileNode node) => new Span { Children = [new Text(node.Status)] };

    sealed class FileNode(string name, bool isDirectory, long bytes, string status, IReadOnlyList<FileNode>? children = null)
    {
        public string Name { get; } = name;
        public bool IsDirectory { get; } = isDirectory;
        public long Bytes { get; } = bytes;
        public string Status { get; } = status;
        public IReadOnlyList<FileNode>? Children { get; } = children;
    }
}
```

For flat NativeAOT tables, swap `HierarchicalTreeDataGridSource<T>` for `FlatTreeDataGridSource<T>(items)` and add `TextColumn<T>` / `TemplateColumn<T>` directly without `HierarchicalExpanderColumn<T>`.

## Keyboard Navigation & Accessibility

| Gesture | `DataGrid` | `TreeDataGrid` |
|---|---|---|
| `ArrowUp` / `ArrowDown` | Move current row (`Shift` extends selection) | Move current row (`Shift` extends selection) |
| `ArrowLeft` / `ArrowRight` | Move current column | Collapse / jump to parent (`Left`), expand / move into children (`Right`) |
| `Home` / `End` | Row start/end (`Ctrl`/`Cmd` jumps to first/last row) | Jump to first / last visible row |
| `PageUp` / `PageDown` | Scroll and move by one viewport page | Scroll and move by one viewport page |
| `Tab` / `Shift+Tab` | Commit edit (if active) and move to next/previous cell | Standard focus traversal |
| `F2` / `Enter` / `Escape` | Begin edit / commit edit & move down / cancel edit | `Enter` toggles expand on parent rows |
| `Space` / `Ctrl+A` (`Cmd+A`) | Toggle checkbox cell or row selection / select all (non-single modes) | Toggle row selection |

## Virtualization, Performance & NativeAOT

- **Fixed-height `O(1)` virtualization**: Both `DataGrid` and `TreeDataGrid` configure their internal `Virtualizer` with `ItemSize = RowHeight` (default `32px`), `Overscan = 2`, and `ScrollMargin = HeaderHeight`. Because row height is uniform, offset math is `O(1)` and allocates zero per-row size arrays regardless of row count.
- **NativeAOT publishing**: `DataGridBinding` resolves string `Binding` paths via reflection (`IL2070`). When publishing with `<PublishAot>true</PublishAot>`, prefer `TreeDataGrid` (`FlatTreeDataGridSource<T>` or `HierarchicalTreeDataGridSource<T>`), use `DataGridTemplateColumn`, or annotate row classes with `[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]`. See [NativeAOT Publishing](native-aot.md).

## Common Pitfalls & Best Practices

> [!WARNING]
> **Never wrap `DataGrid` or `TreeDataGrid` inside an unbounded `ScrollViewer`.** Both grids own their own scroll container. An unbounded height forces every row to mount and disables virtualization. Always constrain the grid with an explicit CSS height or a flex container using `flex: 1; min-height: 0;`.

> [!WARNING]
> **Editable `DataGrid` rows must be reference types (`class`), not `struct`.** Writing through reflection to a boxed value-type copy cannot persist back into the source collection, so `DataGridBinding.TrySet` rejects value-type rows.

> [!TIP]
> **Watch out for `SelectionMode` namespace ambiguity.** `AwAUI.Controls.DataGrid.SelectionMode` (`Single`, `Multiple`, `Extended`) is distinct from `AwAUI.Controls.Primitives.SelectionMode` (flags enum used by `ListBox`). If you import both namespaces in one `.awaui` file, qualify the type explicitly.

> [!TIP]
> **Call `Refresh()` after mutating plain collections or properties in place.** `ObservableCollection<T>` updates automatically on the UI thread; for `List<T>` or arrays mutated externally, call `DataGrid.Refresh()` to resnapshot and re-sort. Supply `RowKey` when replacing rows with fresh immutable instances so selection remains intact.

## Related Controls & Next Steps

- Detailed API reference: [DataGrid Reference](controls/fluent/datagrid.md) and [TreeDataGrid Reference](controls/fluent/treedatagrid.md)
- General Fluent desktop controls: [Fluent Desktop Controls Guide](fluent-controls.md)
- Virtualized lists, trees, and `Virtualizer`: [Lists, TreeView & Virtualized Collections](fluent-collections.md) and [Virtualizer Primitive](controls/primitives/virtualizer.md)
- Shadcn table alternative: [Data Tables & AI Chat UI (Shadcn)](shadcn-data-ai.md)

---
# Lists, TreeView & Virtualized Collections
Slug: `fluent-collections` | Section: `fluent` | Raw: `https://awaui.com/docs/fluent-collections.md`

# Lists, TreeView & Virtualized Collections

Rendering hundreds or tens of thousands of dynamic items with a plain `@foreach` creates unnecessary elements, layout passes, and draw calls. `AwAUI.Controls` provides four layered collection controls powered by `SelectionModel<T>` and the `Virtualizer` / `PrefixSumTree` engine so you can match exact ergonomics and performance to each screen.

![Fluent ListBox multi-selection list paired with an expandable TreeView hierarchy](/images/controls/fluent/listbox-treeview.png)

## Choosing the Right Collection Control

| Control | Data Source | Virtualization | Built-in Selection | Multi-Lane / Horizontal | Best For |
|---|---|---|---|---|---|
| `ItemsControl` | `IEnumerable? ItemsSource` or `Children` | Opt-in (`IsVirtualized`, off by default) | No | Vertical or `Orientation.Horizontal` (single lane) | Small static lists, custom `ItemsPanel` layouts, base presenter |
| `ItemsRepeater` | `IList? ItemsSource` (indexed, zero copy) | **Always on** (fixed `O(1)` or variable `O(log N)`) | Optional (compose with `SelectionModel<T>`) | **Yes** (`Lanes`, `RowGap`, `ColumnGap`, `Orientation`) | Huge card grids, log viewers, chat feeds, horizontal carousels |
| `ListBox` | `IEnumerable? ItemsSource` (inherits `ItemsControl`) | Opt-in (`IsVirtualized`, fixed or variable height) | **Yes** (`SelectionModel<object?>`, flags `SelectionMode`) | Vertical | Settings lists, pickers, sidebars with keyboard navigation |
| `TreeView` | `IReadOnlyList<TreeViewItem>? Items` + `LoadChildren` | Opt-in (`IsVirtualized`, flattens visible rows) | **Yes** (single selection retained by stable `SelectedKey`) | Vertical | Explorers, file trees, nested navigation with lazy loading |

Need multi-column sorting, editing, or tabular trees? Upgrade to [DataGrid & TreeDataGrid Guide](fluent-datagrid.md).

## How `Virtualizer` & `PrefixSumTree` Work

`ItemsControl`, `ItemsRepeater`, `ListBox`, and `TreeView` share `AwAUI.Controls.Primitives.Virtualizer` and `VirtualizerHost`:

- **Fixed-size mode** (`ItemHeight` / `ItemWidth` set to a positive number): Every offset-to-index and index-to-offset lookup is **O(1)** and allocates zero per-item size arrays, scaling smoothly to millions of rows. `ItemsRepeater` also reuses cached realized row nodes across scroll frames in fixed-size mode.
- **Variable-size mode** (`ItemHeight="@((double?)null)"` or `ItemWidth="@((double?)null)"`): Rows render at `EstimatedItemHeight` / `EstimatedItemWidth` until mounted, then post-layout measurements update an internal Fenwick tree (`PrefixSumTree`). Both point updates (`Add`) and scroll-offset binary searches (`Search`) run in **O(log N)** time.
- **Scroll anchoring & safety guards**: `VirtualizerOptions` enables `AdjustScrollOnMeasure = true` (adjusting scroll offset when items above the viewport resize so visible content never jumps), `MaxRenderedItems = 10_000`, `StickyIndices` for sticky section headers, and `RecyclingMode` (`VirtualizerRecyclingMode.Default` vs. `ReuseElements`).

For custom virtualized canvases or timelines built directly on `Virtualizer`, see [Virtualizer Primitive](controls/primitives/virtualizer.md).

## `ListBox` & `SelectionModel<T>`

`ListBox` inherits `ItemsControl` and adds a single tab stop, roving focus, pointer/keyboard selection gestures, and `SelectionMode` flags (`Single`, `Multiple`, `Toggle`, `AlwaysSelected`). When `IsVirtualized="true"`, pressing `ArrowDown` or `End` automatically scrolls unmounted target rows into view and hands focus to them after layout.

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives
@using AwAUI.UI

<div class="flex flex-col gap-3 max-w-md">
    <div class="text-sm">Selected targets: @_summary.Value</div>

    <ListBox ItemsSource="@_targets"
             IsVirtualized="true"
             ItemHeight="34"
             Overscan="3"
             SelectionMode="@(SelectionMode.Multiple | SelectionMode.AlwaysSelected)"
             DefaultSelectedIndex="0"
             SelectionChanged="@OnSelectionChanged"
             ItemTemplate="@(item => RenderTarget((BuildTarget)item!))"
             Style="height: 240px;" />
</div>

@code {
    readonly State<string> _summary = new("linux-x64");
    readonly BuildTarget[] _targets = Enumerable.Range(1, 500)
        .Select(i => new BuildTarget(i == 1 ? "linux-x64" : $"node-{i:D3}", i % 2 == 0 ? "AOT" : "JIT"))
        .ToArray();

    void OnSelectionChanged(SelectionModelSelectionChangedEventArgs<object?> args)
    {
        _summary.Value = $"{args.SelectedItems.Count} added, {args.DeselectedItems.Count} removed";
    }

    static Node RenderTarget(BuildTarget target) =>
        new Div
        {
            Class = "flex items-center justify-between px-3 w-full",
            Children = [new Text(target.Name), new Text(target.Profile)],
        };

    sealed record BuildTarget(string Name, string Profile);
}
```

### Sharing State Directly with `SelectionModel<T>`

When multiple components need synchronized selection (such as an `ItemsRepeater` paired with a bulk-action toolbar), instantiate `AwAUI.Controls.Primitives.SelectionModel<T>` directly:

```csharp
using AwAUI.Controls.Primitives;

var selection = new SelectionModel<string>(items) { SingleSelect = false };
selection.SelectionChanged += (_, e) =>
    Console.WriteLine($"Added {e.SelectedIndexes.Count}, removed {e.DeselectedIndexes.Count}");

using (selection.BatchUpdate())
{
    selection.SelectRange(0, 99);
    selection.Deselect(10);
}
```

`SelectionModel<T>` stores selections as disjoint sorted `IndexRange` intervals (`SelectedRanges`), so selecting ten million rows consumes `O(1)` memory. It also adjusts indexes automatically on `INotifyCollectionChanged` inserts, removes, and moves, emitting `SelectionChanged`, `IndexesChanged`, `LostSelection`, and `SourceReset`.

## `ItemsRepeater`: Variable-Height Feeds & Multi-Lane Grids

Unlike `ItemsControl`, `ItemsRepeater` accepts an `IList?` (`ItemsSource`) and reads only realized indices without copying or enumerating offscreen entries. Combine `ItemHeight="@((double?)null)"` for variable-height logs/messages, or set `Lanes`, `RowGap`, and `ColumnGap` for virtualized multi-column grids.

![Fluent ItemsRepeater rendering a virtualized multi-lane grid of uniform cards with row and column gaps](/images/controls/fluent/items-repeater.png)

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives
@using AwAUI.UI

<div class="flex flex-col gap-2">
    <div class="flex items-center gap-2">
        <Button OnClick="@(_ => _scroll.JumpTo(new Point(0, 0)))">Jump to top</Button>
    </div>

    <ItemsRepeater ItemsSource="@_entries"
                   ItemKey="@(item => ((LogEntry)item!).Id)"
                   ItemTemplate="@(item => RenderEntry((LogEntry)item!))"
                   ItemHeight="@((double?)null)"
                   EstimatedItemHeight="56"
                   RowGap="8"
                   Overscan="4"
                   ScrollController="@_scroll"
                   Style="height: 360px;" />
</div>

@code {
    readonly ScrollController _scroll = new();
    readonly List<LogEntry> _entries = Enumerable.Range(1, 5000)
        .Select(i => new LogEntry(i, i % 5 == 0 ? "WARN" : "INFO", $"Event #{i}: pipeline reconciled."))
        .ToList();

    static Node RenderEntry(LogEntry entry) =>
        new Div
        {
            Class = "p-2 border rounded",
            Children = [new Text($"[{entry.Level}] {entry.Message}")],
        };

    sealed record LogEntry(int Id, string Level, string Message);
}
```

To build a virtualized 3-column card grid, keep `ItemHeight="140"` and add `Lanes="3" RowGap="12" ColumnGap="12"`. For horizontal strips, set `Orientation="Orientation.Horizontal"`, `ItemWidth="220"`, and constrain the repeater's CSS `width`.

## `TreeView`: Lazy-Loading & Virtualized Hierarchies

`TreeView` takes a snapshot `IReadOnlyList<TreeViewItem>` where each `TreeViewItem(object Key, string Header, IReadOnlyList<TreeViewItem>? Children = null, bool IsEnabled = true, bool? HasChildren = null)` has a unique non-null `Key`. Selection is retained by `SelectedKey` even while an ancestor branch is collapsed.

```razor
@using AwAUI.Controls

<TreeView Items="@_roots"
          AriaLabel="Workspace explorer"
          LoadChildren="@LoadChildrenAsync"
          ChildLoadFailed="@((item, ex) => Console.Error.WriteLine($"{item.Header}: {ex.Message}"))"
          SelectedKey="@_selectedKey.Value"
          SelectedKeyChanged="@(k => _selectedKey.Value = k)"
          ExpandedKeys="@_expandedKeys.Value"
          ExpandedKeysChanged="@(keys => _expandedKeys.Value = keys)"
          ItemActivated="@(item => _activated.Value = item.Header)"
          IsVirtualized="true"
          ItemHeight="30"
          Style="height: 320px;" />

@code {
    readonly State<object?> _selectedKey = new("src");
    readonly State<IReadOnlyCollection<object>> _expandedKeys = new(["src"]);
    readonly State<string> _activated = new("");

    readonly IReadOnlyList<TreeViewItem> _roots =
    [
        new TreeViewItem("src", "src", Children: null, HasChildren: true),
        new TreeViewItem("README.md", "README.md", Children: null, HasChildren: false),
    ];

    static Task<IReadOnlyList<TreeViewItem>> LoadChildrenAsync(TreeViewItem parent)
    {
        IReadOnlyList<TreeViewItem> loaded = parent.Key switch
        {
            "src" =>
            [
                new TreeViewItem("src/controls", "Controls", Children: null, HasChildren: false),
                new TreeViewItem("src/themes", "Themes", Children: null, HasChildren: false),
            ],
            _ => Array.Empty<TreeViewItem>(),
        };
        return Task.FromResult(loaded);
    }
}
```

Call `TreeView.RefreshChildren(key)` (or `RefreshChildren(null)` for the entire tree) to drop cached lazy results and reload currently expanded branches.

## Keyboard Navigation & Accessibility

- **`ListBox` (`Role.ListBox` / `Role.Option`)**: Exposes a single tab stop, `aria-multiselectable`, `aria-selected`, `aria-posinset`, and `aria-setsize`. Supports `ArrowUp`, `ArrowDown`, `Home`, `End`, `Space`/`Enter` selection, `Shift` range extension, and `Ctrl`/`Cmd` toggling.
- **`TreeView` (`Role.Tree`)**: Implements WAI-ARIA tree navigation with one tab stop across visible enabled nodes — `ArrowUp`/`ArrowDown`/`Home`/`End` move focus without changing selection, `ArrowRight` expands a branch or moves to its first child, `ArrowLeft` collapses or returns to the parent, `Space` selects, and `Enter` selects and invokes `ItemActivated`. Always supply `AriaLabel` or `aria-labelledby`.
- **`ItemsControl` & `ItemsRepeater`**: Emit `aria-posinset` and `aria-setsize` on virtualized rows for assistive technology.

## Common Pitfalls & Best Practices

> [!WARNING]
> **Every virtualized collection requires a constrained viewport size.** Without an explicit CSS `height`, `max-height`, or `flex: 1; min-height: 0;` (or `width` for `Orientation.Horizontal`), virtualized `ItemsControl`, `ListBox`, and `TreeView` cannot compute a viewport, and `ItemsRepeater` falls back to its default `240px` limit.

> [!WARNING]
> **Offscreen virtualized rows unmount.** Never keep durable item state (checked flags, draft inputs, expansion state) inside ephemeral row component fields; store it in your data source, `SelectionModel<T>`, or `ExpandedKeys`, and provide stable `ItemKey` delegates whenever rows can reorder.

> [!WARNING]
> **Setting `SelectedIndex` on `ListBox` disables multi-selection.** Because `SelectedIndex` puts `ListBox` into controlled single-selection mode (`SelectionMode & ~SelectionMode.Multiple`), leave `SelectedIndex` unset when using `SelectionMode.Multiple` and read changes through `SelectionChanged`, `SelectedIndexes`, and `SelectedItems`.

> [!TIP]
> **Keep `TreeViewItem.Key` unique and non-null, and raise collection notifications on the UI thread.** Duplicate or null `TreeViewItem.Key` values throw `ArgumentException`. `INotifyCollectionChanged` events and `SelectionModel<T>` updates must occur on the UI thread; clear `SelectionModel<T>.Source = null` when detaching from long-lived collections to release event subscriptions.

## Related Controls & Next Steps

- Granular API references: [ListBox & TreeView](controls/fluent/listbox-treeview.md) and [ItemsControl & ItemsRepeater](controls/fluent/items-repeater.md)
- Multi-column tables & trees: [DataGrid & TreeDataGrid Guide](fluent-datagrid.md)
- Low-level virtualization & headless building blocks: [Virtualizer Primitive](controls/primitives/virtualizer.md) and [Headless Primitives & Custom Design Systems](headless-primitives.md)
- Core Fluent desktop controls: [Fluent Desktop Controls Guide](fluent-controls.md)

---
# Buttons (Fluent Desktop)
Slug: `controls/fluent/buttons` | Section: `fluent` | Raw: `https://awaui.com/docs/controls/fluent/buttons.md`

# Buttons (Fluent Desktop)

`AwAUI.Controls` provides seven desktop button controls styled with `AwAUI.Themes.Fluent`: `Button`, `ToggleButton`, `RepeatButton`, `DropDownButton`, `SplitButton`, `ToggleSplitButton`, and `HyperlinkButton`. They share Fluent geometry, focus rings, high-contrast palettes, coarse-pointer touch targets, and MVVM `ICommand` integration.

## Visual Preview

![AwAUI Fluent Buttons showcase: Accent, Default, ToggleButton, RepeatButton, SplitButton, and HyperlinkButton](/images/controls/fluent/buttons.png)

## Overview & When to Use

| Control | Best For | Alternatives |
|---|---|---|
| `Button` | Primary (`IsAccent="true"`) or standard desktop commands | Use [Shadcn Button](../shadcn/button.md) for web-inspired variant/size tokens |
| `ToggleButton` | Two-state toolbar toggles (bold, pin window, mute) | Use `CheckBox` (`IsThreeState="true"`) for tri-state or form fields; `ToggleSwitch` for immediate settings |
| `RepeatButton` | Hold-to-repeat stepping (zoom, timeline scrubbing, steppers) | Use [NumericUpDown](numeric-up-down.md) when typing a number directly matters |
| `DropDownButton` | Single trigger button opening a flat `MenuFlyoutItem` list | Use [ComboBox](combobox-autocomplete.md) for value selection instead of command execution |
| `SplitButton` | Frequent default action paired with secondary `MenuItem` choices (including submenus) | Use `DropDownButton` when no single action is the clear default |
| `ToggleSplitButton` | Sticky primary mode paired with variant options (e.g. list bullet style, highlight color) | Use `ToggleButton` when no secondary menu is needed |
| `HyperlinkButton` | Inline navigation links delegating validated HTTP/HTTPS URIs to the app | Use `Button` for destructive or non-navigation commands |

## Complete `.awaui` Examples

### Desktop Action Bar with All Seven Button Types

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<div class="flex flex-wrap items-center gap-2">
    <Button IsAccent="true" @onclick="OnSave">Save changes</Button>
    <Button @onclick="OnCancel">Cancel</Button>

    <ToggleButton @bind-IsChecked="_pinWindow">Always on top</ToggleButton>

    <RepeatButton Delay="300" Interval="60" @onclick="ZoomIn">
        Zoom +5% (@_zoom.Value%)
    </RepeatButton>

    <DropDownButton Placement="Placement.BottomStart" MenuAriaLabel="Export formats">
        <Content>Export</Content>
        <Items>
            <MenuFlyoutItem OnClick="@(_ => Export("pdf"))">Export PDF</MenuFlyoutItem>
            <MenuFlyoutItem OnClick="@(_ => Export("csv"))">Export CSV</MenuFlyoutItem>
        </Items>
    </DropDownButton>

    <SplitButton OnClick="@(_ => RunBuild("Release"))"
                 DropDownAriaLabel="More build configurations"
                 MenuAriaLabel="Build configurations">
        <Children>Build Release</Children>
        <Items>
            <MenuItem Header="Build Debug" OnClick="@(_ => RunBuild("Debug"))" />
            <MenuItem Header="Publish NativeAOT">
                <MenuItem Header="win-x64" OnClick="@(_ => Publish("win-x64"))" />
                <MenuItem Header="osx-arm64" OnClick="@(_ => Publish("osx-arm64"))" />
            </MenuItem>
        </Items>
    </SplitButton>

    <ToggleSplitButton @bind-IsChecked="_highlight"
                       DropDownAriaLabel="Highlight colors"
                       MenuAriaLabel="Highlight colors">
        <Children>Highlight</Children>
        <Items>
            <MenuItem Header="Yellow" OnClick="@(_ => SelectColor("yellow"))" />
            <MenuItem Header="Cyan" OnClick="@(_ => SelectColor("cyan"))" />
        </Items>
    </ToggleSplitButton>

    <HyperlinkButton NavigateUri="https://awaui.com/docs"
                     OnNavigate="OpenExternalLink">
        Open Docs
    </HyperlinkButton>
</div>

@code {
    readonly State<bool> _pinWindow = new(false);
    readonly State<bool> _highlight = new(true);
    readonly State<int> _zoom = new(100);

    void OnSave() { }
    void OnCancel() { }
    void ZoomIn() => _zoom.Value = Math.Min(400, _zoom.Value + 5);
    void Export(string format) { }
    void RunBuild(string config) { }
    void Publish(string rid) { }
    void SelectColor(string color) => _highlight.Value = true;
    void OpenExternalLink(Uri destination) => _ = destination; // Delegate to Launcher or router.
}
```

### MVVM `ICommand` Binding in C#

`Button`, `RepeatButton`, `SplitButton`, `ToggleSplitButton`, and `HyperlinkButton` all subscribe to `ICommand.CanExecuteChanged` automatically and disable themselves when `CanExecute(CommandParameter)` returns `false`. Call `e.PreventDefault()` inside `OnClick` to cancel the command dynamically:

```csharp
using System.Windows.Input;
using AwAUI.Controls;
using AwAUI.UI;

Node BuildDeployAction(ICommand deployCommand, string environment) => new Button
{
    IsAccent = true,
    Command = deployCommand,
    CommandParameter = environment,
    OnClick = e =>
    {
        if (environment == "prod" && !ConfirmProduction())
            e.PreventDefault(); // Skips Command.Execute
    },
    Children = [$"Deploy to {environment}"],
};
```

## API Reference

All button controls inherit `Control` (`Id`, `Class`, `Style`, `Ref`, `AriaLabel`, and unmatched `Attributes`). `DropDownButton` also inherits `ContentControl` (`Content`, `ContentTemplate`, `Children`, `Template`).

### Button, ToggleButton & RepeatButton

| Control | Property / Event | Type | Default | Description |
|---|---|---|---|---|
| `Button` | `IsAccent` | `bool` | `false` | Applies `.accent` Fluent primary fill styling |
| `Button` | `IsEnabled` | `bool` | `true` | Enables or disables interaction (combined with `Command.CanExecute`) |
| `Button` | `Command` / `CommandParameter` | `ICommand?` / `object?` | `null` | MVVM command executed after uncanceled `OnClick` |
| `Button` | `OnClick` | `Action<PointerEvent>?` | `null` | Runs before `Command`; `e.PreventDefault()` skips `Command` |
| `Button` | `Children` | `NodeList?` | `null` | Button content |
| `ToggleButton` | `IsChecked` | `bool?` | `null` | Controlled pressed state (`null` uses internal state) |
| `ToggleButton` | `DefaultIsChecked` | `bool` | `false` | Initial uncontrolled pressed state |
| `ToggleButton` | `IsCheckedChanged` | `Action<bool>?` | `null` | Fires on toggle; supports `@bind-IsChecked` |
| `ToggleButton` | `IsEnabled` / `Children` | `bool` / `NodeList?` | `true` / `null` | Enabled state and button label content |
| `RepeatButton` | `Delay` | `int` | `300` | Milliseconds before first repeat (values `< 1` clamped to `1`) |
| `RepeatButton` | `Interval` | `int` | `100` | Milliseconds between repeats (values `< 16` clamped to `16`) |
| `RepeatButton` | `IsEnabled` / `Command` / `CommandParameter` / `OnClick` / `Children` | Same as `Button` | `true` / `null` | Invoked once on short release or repeatedly while held |

### DropDownButton, SplitButton, ToggleSplitButton & HyperlinkButton

| Control | Property / Event | Type | Default | Description |
|---|---|---|---|---|
| `DropDownButton` | `Content` / `ContentTemplate` / `Children` | `object?` / `Func<object, Node>?` / `NodeList?` | `null` | Trigger label (falls back to `"Open menu"` when empty) |
| `DropDownButton` | `Items` | `NodeList?` | `null` | Flat menu entries, typically `MenuFlyoutItem` nodes |
| `DropDownButton` | `IsOpen` / `DefaultIsOpen` / `IsOpenChanged` | `bool?` / `bool` / `Action<bool>?` | `null` / `false` / `null` | Controlled or uncontrolled flyout open state |
| `DropDownButton` | `Placement` / `SideOffset` | `Placement` / `float` | `Placement.BottomStart` / `4` | Anchor placement (`Side` + `PopperAlign`) and pixel offset |
| `DropDownButton` | `MenuAriaLabel` / `IsEnabled` | `string?` / `bool` | `null` / `true` | Accessible menu label and enabled state |
| `SplitButton` | `Children` / `Items` | `NodeList?` | `null` | Primary button content and dropdown `MenuItem` entries (supports submenus) |
| `SplitButton` | `OnClick` / `Command` / `CommandParameter` | `Action<PointerEvent>?` / `ICommand?` / `object?` | `null` | Primary button action and command routing |
| `SplitButton` | `IsOpen` / `DefaultIsOpen` / `IsOpenChanged` | `bool?` / `bool` / `Action<bool>?` | `null` / `false` / `null` | Controlled or uncontrolled dropdown state |
| `SplitButton` | `DropDownAriaLabel` / `MenuAriaLabel` | `string?` | `null` | Accessible names for toggle button and menu (`DropDownAriaLabel` falls back to `MenuAriaLabel`) |
| `SplitButton` | `IsEnabled` / `ZOrder` | `bool` / `int` | `true` / `OverlayZOrder.Default` | Disables both parts; sets portal overlay stacking order |
| `ToggleSplitButton` | `IsChecked` / `DefaultIsChecked` / `IsCheckedChanged` | `bool?` / `bool` / `Action<bool>?` | `null` / `false` / `null` | Controlled or uncontrolled primary toggle state (inherits all `SplitButton` members) |
| `HyperlinkButton` | `NavigateUri` | `string?` | `null` | Absolute `http://` or `https://` URI without embedded credentials |
| `HyperlinkButton` | `OnNavigate` | `Action<Uri>?` | `null` | Receives validated `Uri` after uncanceled `OnClick` and `Command` |
| `HyperlinkButton` | `IsEnabled` / `Command` / `CommandParameter` / `OnClick` / `Children` | Same as `Button` | `true` / `null` | Enabled state, command routing, click hook, and link text |

### `Placement` Struct (`AwAUI.Controls.Primitives`)

`DropDownButton.Placement` is a `readonly struct` combining `Side` (`Top`, `Right`, `Bottom`, `Left`, `InlineStart`, `InlineEnd`) and `PopperAlign` (`Center`, `Start`, `End`), with ready-made presets: `Top`, `TopStart`, `TopEnd`, `Right`, `RightStart`, `RightEnd`, `Bottom`, `BottomStart`, `BottomEnd`, `Left`, `LeftStart`, `LeftEnd`.

## Keyboard Navigation, Accessibility & Styling

### Keyboard & ARIA Semantics

- **`Button` / `ToggleButton`**: Activate on `Enter` or `Space`. `ToggleButton` emits `aria-pressed="true"|"false"` and `data-state="on"|"off"`.
- **`RepeatButton`**: Holding primary pointer or `Space` begins repeating after `Delay` ms and ticks every `Interval` ms (bounded to 1 minute max hold if a release event is lost). A short press clicks on release; a hold that already repeated suppresses the trailing release click.
- **`DropDownButton` / `SplitButton` / `ToggleSplitButton`**: The split group renders `role="group"`. Its dropdown trigger (`[part="toggle"]`) emits `aria-haspopup="menu"`, `aria-expanded`, and `aria-controls`. `ArrowDown` opens and focuses the first item; `ArrowUp` opens and focuses the last item; `Escape` or outside press closes and restores focus.
- **`HyperlinkButton`**: Renders `role="link"` with `href` set only for validated `http`/`https` URIs. Activates on `Enter` only — `Space` is intentionally prevented to match WAI-ARIA link behavior.

### CSS Classes, Parts & Fluent Tokens

| Selector / Part | Purpose | Key Fluent Tokens |
|---|---|---|
| `.aw-button`, `.aw-button.accent` | Standard & accent button geometry | `--aw-control`, `--aw-control-hover`, `--aw-control-pressed`, `--aw-control-edge`, `--aw-input-edge`, `--aw-accent`, `--aw-accent-text`, `--aw-accent-hover`, `--aw-accent-pressed` |
| `.aw-toggle-button[data-state="on"]` | Pressed toggle button accent palette | `--aw-accent`, `--aw-accent-text` |
| `.aw-repeat-button` (`[part="button"]`) | Repeat button target | Inherits `.aw-button` tokens |
| `.aw-drop-down-button`, `.aw-drop-down-button-trigger > [part="indicator"]` | Drop-down trigger and chevron | `--aw-control`, `--aw-surface`, `--aw-border`, `--aw-radius` |
| `.aw-split-button`, `[part="primary"]`, `[part="toggle"]`, `[part="indicator"]` | Split group, joined corners, chevron | `--aw-control`, `--aw-border`, `--aw-focus` |
| `.aw-hyperlink-button` (`[part="link"]`) | Underlined inline link | `--aw-accent`, `--aw-accent-hover`, `--aw-accent-pressed`, `--aw-disabled-text` |

All button classes honor compact density (`:root[data-aw-fluent][data-aw-compact]` reduces `--aw-control-height` from `32px` to `26px`), `:focus-visible` outlines (`2px solid var(--aw-focus)`), high-contrast mode, and `@media (pointer: coarse)` (`44px × 44px` minimum touch targets).

## Common Pitfalls & Best Practices

> [!WARNING]
> **`HyperlinkButton` does not launch a browser automatically.** It validates that `NavigateUri` is a well-formed absolute `http://` or `https://` URI without embedded `user:pass@` credentials and passes the `Uri` to `OnNavigate`. Wire `OnNavigate` to `AwAUI.Platform.Launcher` or your router; `mailto:`, `file:`, or `javascript:` URIs are ignored by design.

> [!TIP]
> **Raise `ICommand.CanExecuteChanged` on the UI thread.** `Button`, `RepeatButton`, `SplitButton`, `ToggleSplitButton`, and `HyperlinkButton` call `Invalidate()` inside their `CanExecuteChanged` subscription. Also remember that `ToggleButton` is two-state (`bool`) — use `CheckBox` with `IsThreeState="true"` when you need a third `null` (mixed) state.

## Related Controls

- [Inputs & Pickers Overview](inputs-pickers.md)
- [Menu, ContextMenu, MenuFlyout & Popup](menus-flyouts.md)
- [Navigation & Menus](navigation-menus.md)
- [Shadcn Button](../shadcn/button.md)
- [MVVM & Commands](../../mvvm.md)
- [Themes & Design Tokens](../../themes-tokens.md)
- [Fluent Desktop Controls Guide](../../fluent-controls.md)

---
# Inputs & Pickers (Fluent Desktop)
Slug: `controls/fluent/inputs-pickers` | Section: `fluent` | Raw: `https://awaui.com/docs/controls/fluent/inputs-pickers.md`

# Inputs & Pickers (Fluent Desktop)

`AwAUI.Controls` provides high-density desktop data-entry controls styled with `AwAUI.Themes.Fluent`. All core form inputs integrate with the headless `Form` / `FormContext` validation pipeline, controlled and uncontrolled state pairs, full keyboard navigation, and accessible ARIA contracts.

## Visual Preview

![AwAUI Fluent Inputs & Pickers showcase: TextBox, NumericUpDown, ComboBox, Slider, CheckBox, ToggleSwitch, and RadioButton](/images/controls/fluent/inputs-pickers.png)

## Control Decision Matrix

Use this guide to pick the right Fluent desktop control (or its Shadcn counterpart):

| Need | Fluent Control | Detailed Reference | Shadcn Alternative |
|---|---|---|---|
| Free-form or multiline text, passwords, adornments | `TextBox`, `Label` | [TextBox & MaskedTextBox](textbox.md) | [Shadcn Input](../shadcn/input.md), [Textarea](../shadcn/textarea.md) |
| Fixed-pattern text (phone, license key, date code) | `MaskedTextBox` | [TextBox & MaskedTextBox](textbox.md) | [Shadcn Input OTP](../shadcn/input-otp.md) |
| Exact numeric entry with spinner buttons | `NumericUpDown` | [NumericUpDown & Slider](numeric-up-down.md) | [Shadcn Input](../shadcn/input.md) |
| Continuous range adjustment along a track | `Slider` | [NumericUpDown & Slider](numeric-up-down.md) | [Shadcn Slider](../shadcn/slider.md) |
| Fixed dropdown list or searchable async suggestions | `ComboBox`, `AutoCompleteBox` | [ComboBox & AutoCompleteBox](combobox-autocomplete.md) | [Shadcn Select](../shadcn/select.md), [Combobox](../shadcn/combobox.md) |
| Binary or tri-state form option | `CheckBox` | Covered below | [Shadcn Checkbox](../shadcn/checkbox.md) |
| Immediate on/off setting switch | `ToggleSwitch` | Covered below | [Shadcn Switch](../shadcn/switch.md) |
| Mutually exclusive single-choice group | `RadioButton` | Covered below | [Shadcn RadioGroup](../shadcn/radio-group.md) |
| HSV spectrum, hex/RGB, swatches, alpha channel | `ColorView`, `ColorPicker` | [ColorPicker & ColorView](color-picker.md) | — |
| Month grid, date spinners, date text+popup, time spinners | `Calendar`, `DatePicker`, `CalendarDatePicker`, `TimePicker` | [Calendar, DatePicker & TimePicker](date-time-pickers.md) | [Shadcn Calendar & DatePicker](../shadcn/calendar-datepicker.md) |
| Form state, sync/async validation, error focus | `Form`, `FormContext`, `FormValidators` | Covered below | [Shadcn Form Validation](../shadcn/form-validation.md) |

## Complete `.awaui` Examples

### Desktop Settings Form with `Form`, Validation, CheckBox, ToggleSwitch & RadioButton

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<Form Context="_form" OnValid="OnSaveValid" class="flex flex-col gap-3 max-w-lg">
    <Label Target="endpoint-input">Service endpoint</Label>
    <TextBox Id="endpoint-input"
             Name="endpoint"
             @bind-Text="_endpoint"
             Watermark="https://awaui.com"
             Required="true"
             RequiredMessage="Endpoint URL is required."
             Validators="_urlValidators" />

    <Label Target="workers-input">Worker threads</Label>
    <NumericUpDown Id="workers-input"
                   Name="workers"
                   @bind-Value="_workers"
                   Minimum="1"
                   Maximum="64"
                   Increment="1" />

    <ComboBox Name="target"
              ItemsSource="_targets"
              @bind-SelectedIndex="_targetIndex"
              Placeholder="Select build target" />

    <Slider Name="opacity"
            Minimum="0"
            Maximum="100"
            SmallChange="5"
            @bind-Value="_opacity"
            FormatValueText="@(v => $"{v:0}%")" />

    <div class="flex flex-col gap-1">
        <RadioButton GroupName="channel" Name="channel" Value="stable"
                     IsChecked="@(_channel.Value == "stable")"
                     IsCheckedChanged="@(c => { if (c) _channel.Value = "stable"; })">
            Stable channel
        </RadioButton>
        <RadioButton GroupName="channel" Name="channel" Value="preview"
                     IsChecked="@(_channel.Value == "preview")"
                     IsCheckedChanged="@(c => { if (c) _channel.Value = "preview"; })">
            Preview channel
        </RadioButton>
    </div>

    <CheckBox Name="acceptTerms"
              @bind-IsChecked="_acceptTerms"
              Validators="_mustAccept">
        Enable NativeAOT ahead-of-time publishing
    </CheckBox>

    <CheckBox IsThreeState="true" @bind-IsChecked="_selectAll">
        Select all target platforms (supports mixed state)
    </CheckBox>

    <ToggleSwitch @bind-IsChecked="_telemetry">
        Send anonymous diagnostic telemetry
    </ToggleSwitch>

    <div class="flex gap-2">
        <Button IsAccent="true" @onclick="SubmitForm">Save configuration</Button>
        <Button @onclick="@(() => _form.Reset())">Reset</Button>
    </div>
</Form>

@code {
    readonly FormContext _form = new();
    readonly State<string?> _endpoint = new("https://awaui.com");
    readonly State<double?> _workers = new(8);
    readonly string[] _targets = ["Windows", "macOS", "Linux", "HarmonyOS", "WebAssembly"];
    readonly State<int?> _targetIndex = new(0);
    readonly State<double?> _opacity = new(90);
    readonly State<string> _channel = new("stable");
    readonly State<bool?> _acceptTerms = new(true);
    readonly State<bool?> _selectAll = new((bool?)null);
    readonly State<bool> _telemetry = new(false);

    static readonly FormValidator[] _urlValidators =
    [
        FormValidators.Pattern(@"^https?://.+", "Must start with http:// or https://"),
    ];

    static readonly FormValidator[] _mustAccept =
    [
        FormValidators.Custom(v => v is true, "You must opt in before continuing."),
    ];

    void SubmitForm() => _form.Submit();
    void OnSaveValid(FormContext ctx) { /* Persist ctx.GetValue("endpoint"), etc. */ }
}
```

### Asynchronous Validation with `SubmitAsync`

Whenever any field registers `AsyncValidators`, call `await _form.SubmitAsync(ct)` instead of synchronous `Submit()`:

```csharp
using AwAUI.Controls.Primitives;

AsyncFormValidator uniqueSlug = async (value, ct) =>
{
    var slug = value as string ?? "";
    bool available = await CheckSlugAvailabilityAsync(slug, ct);
    return available ? null : $"'{slug}' is already taken.";
};

// Trigger submission from an async click handler:
bool isValid = await _form.SubmitAsync(cancellationToken);
if (!isValid)
{
    // First invalid field is already focused; read summary via _form.GetErrors().
    IReadOnlyList<FormFieldError> errors = _form.GetErrors();
}
```

## API Reference

### CheckBox, ToggleSwitch & RadioButton

| Control | Property / Event | Type | Default | Description |
|---|---|---|---|---|
| `CheckBox` | `IsChecked` | `bool?` | `false` (uncontrolled) | Controlled tri-state value (`true`, `false`, or `null` mixed) |
| `CheckBox` | `DefaultIsChecked` | `bool?` | `false` | Initial uncontrolled checked state |
| `CheckBox` | `IsCheckedChanged` | `Action<bool?>?` | `null` | Fires on change; supports `@bind-IsChecked` |
| `CheckBox` | `IsThreeState` | `bool` | `false` | Cycles `false -> true -> null -> false` on activation |
| `CheckBox` | `IsEnabled` / `Disabled` / `ReadOnly` | `bool` | `true` / `false` / `false` | `Disabled` is additive with `IsEnabled`; `ReadOnly` stays focusable |
| `CheckBox` | `Name`, `Required`, `RequiredMessage`, `Validators`, `AsyncValidators`, `Invalid`, `ValidationMessage` | Form contract | — | Registers with nearest `FormContext` when `Name` is non-empty |
| `ToggleSwitch` | `IsChecked` / `DefaultIsChecked` / `IsCheckedChanged` | `bool?` / `bool` / `Action<bool>?` | `null` / `false` / `null` | Controlled or uncontrolled on/off switch (`Role.Switch`) |
| `ToggleSwitch` | `IsEnabled` / `Children` | `bool` / `NodeList?` | `true` / `null` | Enabled state and optional text label |
| `RadioButton` | `GroupName` | `string?` | `null` | Groups radios within a `UIRoot`; falls back to form `Name`, then immediate parent |
| `RadioButton` | `Name` / `Value` | `string?` / `string` | `null` / `"on"` | Form field name and value submitted when selected |
| `RadioButton` | `IsChecked` / `DefaultIsChecked` / `IsCheckedChanged` | `bool?` / `bool` / `Action<bool>?` | `null` / `false` / `null` | Controlled or uncontrolled selection state |
| `RadioButton` | `IsEnabled` / `Disabled` / `ReadOnly` / `Children` | `bool` / `NodeList?` | `true` / `false` / `false` / `null` | Interaction state and non-interactive label content |
| `RadioButton` | `Required`, `RequiredMessage`, `Validators`, `AsyncValidators`, `Invalid`, `ValidationMessage` | Form contract | — | Integrates group selection with `FormContext` |

### `Form` & `FormContext` (`AwAUI.Controls` / `AwAUI.Controls.Primitives`)

| Type | Member | Signature | Description |
|---|---|---|---|
| `Form` | `Context` / `EffectiveContext` | `FormContext?` / `FormContext` | External model or auto-created owned context |
| `Form` | `OnSubmit` / `OnValid` / `OnInvalid` | `Action<FormContext>?` | Callbacks wired to `Submitted`, `SubmitSucceeded`, `SubmitFailed` |
| `FormContext` | `Submit()` / `SubmitAsync(ct)` | `bool` / `Task<bool>` | Marks all fields submitted, validates, focuses first error, invokes callbacks |
| `FormContext` | `Validate()` / `ValidateAsync(ct)` | `bool` / `Task<bool>` | Validates all fields without marking submitted |
| `FormContext` | `ValidateField(name)` / `ValidateFieldAsync(name, ct)` | `string?` / `Task<string?>` | Validates a single field (cancels stale in-flight async passes) |
| `FormContext` | `GetValue(name)` / `SetValue(name, value)` / `GetError(name)` | `object?` / `void` / `string?` | Reads/writes field values (writes back to controls) and reads field errors |
| `FormContext` | `GetErrors()` / `HasErrors` / `ErrorCount` / `IsValidating` | Query members | Inspect error summary in registration order and async validation status |
| `FormContext` | `Reset()` / `ClearErrors()` / `FocusFirstError()` / `FocusField(name)` | Utility methods | Restore initial values, clear errors, or focus invalid fields |

### Built-In `FormValidators` Factories

| Factory | Behavior |
|---|---|
| `FormValidators.Required(message?)` | Fails when value is `null` or a blank/whitespace string |
| `FormValidators.MinLength(length, message?)` | Fails when text representation is shorter than `length` |
| `FormValidators.MaxLength(length, message?)` | Fails when text representation is longer than `length` |
| `FormValidators.Pattern(regex, message?)` | Fails unless entire text matches the invariant-culture regex |
| `FormValidators.Email(message?)` | Validates non-empty local part, `@`, and dotted domain |
| `FormValidators.Custom(predicate, message)` | Runs an arbitrary `Func<object?, bool>` rule |

## Keyboard Navigation, Accessibility & Styling

- **Binary & Radio Controls**: `CheckBox` (`role="checkbox"`) and `ToggleSwitch` (`role="switch"`) activate on `Enter` and `Space`. `RadioButton` (`role="radio"`) uses roving tabindex — only one radio per group is a `Tab` stop, while `ArrowLeft`, `ArrowRight`, `ArrowUp`, and `ArrowDown` move focus and selection with wrap-around (RTL-aware via `dir="rtl"`).
- **Form ARIA Contract**: `FormControlBehavior` writes `name`, `required`, `aria-required="true"`, `aria-invalid="true"`, `aria-errormessage`, and merges the `.aw-validation-message` (`[part="error"]`) ID into `aria-describedby`.
- **Fluent CSS & Tokens**: `.aw-checkbox`, `.aw-toggle-switch`, and `.aw-radio-button` paint `[part="indicator"]`, `[part="mark"]`/`[part="thumb"]`, and `[part="label"]` using `--aw-control`, `--aw-input-edge`, `--aw-accent`, `--aw-accent-text`, `--aw-focus`, `--aw-danger`, and `--aw-disabled-*`.

## Common Pitfalls & Best Practices

> [!WARNING]
> **`CheckBox.Required` checks for `null`, not `false`.** Because `false` is a concrete boolean value, `Required="true"` on a `CheckBox` only fails when `IsChecked` is `null` (indeterminate). To enforce "must be checked" (e.g., terms acceptance), pass `FormValidators.Custom(v => v is true, "Required")`.

> [!WARNING]
> **Do not call synchronous `FormContext.Submit()` when using `AsyncValidators`.** Both `Submit()` and `Validate()` throw `InvalidOperationException` if any registered field has asynchronous validators. Always use `await _form.SubmitAsync()` for forms with async rules.

> [!TIP]
> **Disabled fields are skipped; read-only fields are still validated.** During `FormContext` validation, fields with `IsEnabled="false"` or `Disabled="true"` produce no errors, whereas `ReadOnly="true"` fields remain validated and focusable.

## Related Controls

- [TextBox & MaskedTextBox](textbox.md)
- [NumericUpDown & Slider](numeric-up-down.md)
- [ComboBox & AutoCompleteBox](combobox-autocomplete.md)
- [ColorPicker & ColorView](color-picker.md)
- [Calendar, DatePicker & TimePicker](date-time-pickers.md)
- [Buttons (Fluent Desktop)](buttons.md)
- [Shadcn Form Validation](../shadcn/form-validation.md)
- [Input, Focus & Gesture Interaction](../../concepts/input-events.md)

---
# Panels (Classic Desktop Layout)
Slug: `controls/fluent/panels` | Section: `fluent` | Raw: `https://awaui.com/docs/controls/fluent/panels.md`

# Panels (Classic Desktop Layout)

Alongside standard CSS Flexbox and Grid (see [Layout Engine](../../layout.md)), `AwAUI.Controls` provides classic desktop layout panels familiar to Avalonia and WPF teams. Every panel compiles down to the same AwAUI layout and CSS pipeline, so you can freely mix desktop panels with Tailwind or CSS `<div>` containers in the same tree.

## Visual Preview

![AwAUI Fluent classic desktop layout panels showing DockPanel, GridSplitter, StackPanel, WrapPanel, RelativePanel, Viewbox, and Canvas](/images/controls/fluent/panels.png)

## Overview & When to Use

Choose the simplest container that matches your layout geometry:

| Panel | Layout Model | Best For | CSS / Shadcn Alternative |
|---|---|---|---|
| `StackPanel` | Single-axis Flexbox (`row` / `column`) with `Spacing` | Toolbars, vertical forms, button strips | `<div class="flex flex-col gap-2">` |
| `WrapPanel` | Wrapping Flexbox (`flex-wrap: wrap`) | Tag clouds, ribbon groups, thumbnail tiles | `<div class="flex flex-wrap gap-2">` |
| `ScrollViewer` | Scrollable `ContentControl` with `ScrollController` | Scrollable inspectors, log panes, forms | `<div class="overflow-y-auto">` or [ScrollArea](../shadcn/scroll-area.md) |
| `Grid` | CSS Grid with `ColumnDefinitions` / `RowDefinitions` | Dialog forms, multi-column dashboards | `<div class="grid grid-cols-[...]">` |
| `UniformGrid` | Equal-width columns (`minmax(0,1fr)`) & `1fr` rows | Numeric keypads, swatch palettes, card grids | `<div class="grid grid-cols-3">` |
| `DockPanel` | Edge-docking (`Left`/`Top`/`Right`/`Bottom`) + center fill | IDE shells (toolbar + sidebar + status bar + editor) | Nested Flexbox or CSS Grid areas |
| `RelativePanel` | Sibling- and panel-edge anchor constraints | Flat, non-nested badge/overlay arrangements | CSS Grid or absolute positioning |
| `GridSplitter` | Two panes + draggable & keyboard-accessible resize bar | Resizable explorer sidebars, split console panes | [Shadcn Resizable](../shadcn/resizable.md) |
| `Viewbox` | Post-layout uniform scaling (`transform: scale`) | Scalable vector logos, dashboards, fixed-aspect art | CSS `aspect-ratio` / SVG `viewBox` |
| `Canvas` | Logical-pixel edge offsets (`left`/`top`/`right`/`bottom`) | Node graphs, diagram editors, freeform overlays | `position: relative` + `position: absolute` |
| `Decorator` / `Border` / `HeaderedContentControl` | Single-surface wrapper, Fluent bordered card, header + body box | Group boxes, section frames, visual dividers | `<div class="border rounded p-3">` or [Card](../shadcn/card.md) |

## `.awaui` & C# Examples

### IDE Shell with DockPanel, GridSplitter & ScrollViewer

In markup, assign dock edges on direct children with `data-dock="top" | "bottom" | "left" | "right"`. By default, `LastChildFill="true"` stretches the final child across the remaining area.

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<DockPanel Class="h-full w-full">
    <Border data-dock="top" Class="flex items-center gap-2 rounded-none border-x-0 border-t-0">
        <text class="font-semibold">AwAUI Studio</text>
        <Separator Orientation="Orientation.Vertical" />
        <text>Release · linux-x64</text>
    </Border>

    <Border data-dock="bottom" Class="flex items-center justify-between rounded-none border-x-0 border-b-0 py-1">
        <text>Ready · Pure C#</text>
        <text>Split: @($"{_split.Value * 100:0}%")</text>
    </Border>

    <GridSplitter Orientation="Orientation.Horizontal"
                  @bind-SplitPosition="_split"
                  MinSize="180"
                  SplitterSize="6"
                  SplitterAriaLabel="Resize explorer pane">
        <ScrollViewer VerticalScroll="true" Class="h-full p-3">
            <StackPanel Spacing="6">
                <text class="font-semibold">Explorer</text>
                <text>App.awaui</text>
                <text>Program.cs</text>
            </StackPanel>
        </ScrollViewer>

        <Grid ColumnDefinitions="1fr 240px" RowDefinitions="auto 1fr" ColumnSpacing="12" RowSpacing="8" Class="p-3">
            <div style="grid-column: 1 / 3;">
                <text class="font-semibold">Workspace Canvas</text>
            </div>
            <Border>
                <text>Primary editor surface</text>
            </Border>
            <HeaderedContentControl Header="Inspector">
                <WrapPanel Orientation="Orientation.Horizontal" Spacing="6">
                    <text>Width: 1280</text>
                    <text>Height: 720</text>
                </WrapPanel>
            </HeaderedContentControl>
        </Grid>
    </GridSplitter>
</DockPanel>

@code {
    readonly State<double> _split = new(0.28);
}
```

### RelativePanel, Viewbox & Canvas

```razor
@using AwAUI.Controls

<StackPanel Spacing="12">
    <RelativePanel Class="h-28 w-full border rounded p-2">
        <Border Id="anchorBadge" data-relative-align-left-with-panel="true" data-relative-align-top-with-panel="true">
            <text>Primary</text>
        </Border>
        <Border data-relative-right-of="anchorBadge" data-relative-align-vertical-center-with="anchorBadge">
            <text>Beside Primary</text>
        </Border>
        <Border data-relative-align-right-with-panel="true" data-relative-align-bottom-with-panel="true">
            <text>Corner Status</text>
        </Border>
    </RelativePanel>

    <Viewbox Stretch="ViewboxStretch.Uniform" Class="h-24 w-48 border rounded">
        <StackPanel Orientation="Orientation.Horizontal" Spacing="8" Class="p-2">
            <text class="text-2xl font-bold">AwAUI</text>
            <text>120fps</text>
        </StackPanel>
    </Viewbox>

    <Canvas Class="h-32 w-full border rounded">
        <Border data-canvas-left="16" data-canvas-top="12"><text>Node A</text></Border>
        <Border data-canvas-right="16" data-canvas-bottom="12"><text>Node B</text></Border>
    </Canvas>
</StackPanel>
```

### Pure C# Attached Helpers

When composing nodes in C#, use the fluent static helper methods (`DockPanel.SetDock`, `Canvas.SetPosition`, `RelativePanel.Set*`) which store layout metadata via `ConditionalWeakTable` and return the child node:

```csharp
using AwAUI.Controls;
using AwAUI.UI;

var header = new Border { Content = "Status Header" };
var badge = new Border { Content = "Aligned Right" };

var relative = new RelativePanel
{
    Style = "height: 120px; width: 100%;",
    Children =
    [
        RelativePanel.SetAlignLeftWithPanel(header),
        RelativePanel.SetAlignRightWithPanel(RelativePanel.SetBelow(badge, header)),
    ],
};

var canvas = new Canvas
{
    Style = "height: 140px; width: 100%;",
    Children =
    [
        Canvas.SetPosition(new Border { Content = "Origin" }, left: 12, top: 12),
        Canvas.SetPosition(new Border { Content = "Footer" }, right: 12, bottom: 12),
    ],
};
```

## API Reference

### StackPanel, WrapPanel, ScrollViewer, Grid & UniformGrid

| Control | Property | Type | Default | Description |
|---|---|---|---|---|
| `StackPanel` | `Orientation` | `Orientation` | `Vertical` | Axis (`Horizontal` = row, `Vertical` = column) |
| `StackPanel` | `Spacing` | `double` | `0` | Gap between children in logical pixels |
| `StackPanel` | `Children` | `NodeList?` | `null` | Child nodes |
| `WrapPanel` | `Orientation` | `Orientation` | `Horizontal` | Primary flow axis before wrapping |
| `WrapPanel` | `Spacing` | `double` | `0` | Gap between wrapped items in logical pixels |
| `WrapPanel` | `Children` | `NodeList?` | `null` | Child nodes |
| `ScrollViewer` | `HorizontalScroll` | `bool` | `false` | Enables `overflow-x: auto` when `true` (`hidden` when `false`) |
| `ScrollViewer` | `VerticalScroll` | `bool` | `true` | Enables `overflow-y: auto` when `true` (`hidden` when `false`) |
| `ScrollViewer` | `ScrollController` | `ScrollController?` | `null` | Programmatic scroll access (inherits `Content`, `ContentTemplate`, `Children`) |
| `Grid` | `ColumnDefinitions` / `RowDefinitions` | `string?` | `null` | Raw CSS `grid-template-columns` / `grid-template-rows` track lists |
| `Grid` | `ColumnSpacing` / `RowSpacing` | `double` | `0` | Column and row gaps in logical pixels |
| `UniformGrid` | `Columns` | `int` | `1` | Number of equal-width columns (clamped to `>= 1`) |
| `UniformGrid` | `Spacing` | `double` | `0` | Uniform gap between cells in logical pixels |

### DockPanel, Canvas & RelativePanel

| Control | Member / Attribute | Type / Signature | Default | Description |
|---|---|---|---|---|
| `DockPanel` | `LastChildFill` | `bool` | `true` | Stretches the last child to fill remaining space |
| `DockPanel` | `SetDock<T>(child, dock)` / `GetDock(child)` | `Dock` (`Left`, `Top`, `Right`, `Bottom`) | `Dock.Left` | C# edge assignment; markup uses `data-dock="left\|top\|right\|bottom"` |
| `Canvas` | `SetPosition<T>(child, left, top, right, bottom)` | `double?` logical pixels | `left: 0, top: 0` | C# offsets (`left`/`top` take precedence over `right`/`bottom`); markup uses `data-canvas-left\|top\|right\|bottom` |
| `RelativePanel` | Sibling methods & `data-relative-*` | `Node` (C#) / target `Id` (markup) | — | `SetLeftOf`, `SetRightOf`, `SetAbove`, `SetBelow`, `SetAlignLeftWith`, `SetAlignRightWith`, `SetAlignTopWith`, `SetAlignBottomWith`, `SetAlignHorizontalCenterWith`, `SetAlignVerticalCenterWith` |
| `RelativePanel` | Panel-edge methods & `data-relative-*="true"` | `bool` (default `true`) | — | `SetAlignLeftWithPanel` (`data-relative-align-left-with-panel`), `SetAlignRightWithPanel` (`-right-with-panel`), `SetAlignTopWithPanel` (`-top-with-panel`), `SetAlignBottomWithPanel` (`-bottom-with-panel`), `SetAlignHorizontalCenterWithPanel` (`data-relative-align-horizontal-center`), `SetAlignVerticalCenterWithPanel` (`data-relative-align-vertical-center`) |

### GridSplitter, Viewbox, Decorator, Border & HeaderedContentControl

| Control | Property / Event | Type | Default | Description |
|---|---|---|---|---|
| `GridSplitter` | `Children` | `NodeList?` | — | Must contain **exactly two** pane nodes (throws `InvalidOperationException` otherwise) |
| `GridSplitter` | `Orientation` | `Orientation` | `Horizontal` | `Horizontal` places panes side by side (vertical bar); `Vertical` stacks them (horizontal bar) |
| `GridSplitter` | `SplitPosition` / `DefaultSplitPosition` / `SplitPositionChanged` | `double?` / `double` / `Action<double>?` | `null` / `0.5` / `null` | First-pane fraction (`0..1`); supports `@bind-SplitPosition` |
| `GridSplitter` | `MinSize` / `SplitterSize` | `double` | `64` / `6` | Minimum pane size and bar thickness in logical pixels |
| `GridSplitter` | `IsEnabled` / `SplitterAriaLabel` | `bool` / `string?` | `true` / `null` | Enables dragging/keyboard resize and sets separator accessible name |
| `Viewbox` | `Stretch` | `ViewboxStretch` | `Uniform` | `None` (natural size) or `Uniform` (proportional scale + center) |
| `Decorator` | `Child` / `Children` | `Node?` / `NodeList?` | `null` | Plain container (`Child` takes precedence over `Children`; `Viewbox` inherits this) |
| `Border` | `Content` / `ContentTemplate` / `Children` | `ContentControl` | — | Themeable single-surface card with border, radius, padding, and surface fill |
| `HeaderedContentControl` | `Header` / `HeaderTemplate` | `object?` / `Func<object, Node>?` | `null` | Renders `[part="header"]` above `[part="content"]` inside a Fluent surface |

### Enums

- **`Orientation`** (`AwAUI.Controls.Primitives`): `Horizontal`, `Vertical`
- **`Dock`** (`AwAUI.Controls`): `Left`, `Top`, `Right`, `Bottom`
- **`ViewboxStretch`** (`AwAUI.Controls`): `None`, `Uniform`

## Keyboard, Accessibility & Fluent Styling

- **`GridSplitter`** delegates to `ResizableSplit`, rendering a focusable `[part="splitter"]` with `role="separator"`, `aria-orientation`, `aria-valuemin="0"`, `aria-valuemax="100"`, and `aria-valuenow`. Arrow keys move the split by **2%**, `Shift` + Arrow moves by **10%**, and `Home` / `End` jump to the clamped bounds. Pointer drag captures the pointer so panning never drops the drag.
- **`DockPanel`** keeps children in declaration order using CSS Grid line spans, preserving Tab order and keyed reconciliation when panes resize.
- **Fluent CSS classes & tokens** (`fluent.css`):
  - `.aw-border` & `.aw-headered-content-control`: `--aw-content-padding`, `--aw-border`, `--aw-radius`, `--aw-surface`, `--aw-text`, `--aw-control-gap`.
  - `.aw-grid-splitter > [part="splitter"]`: `--aw-border` resting, `--aw-accent` on `:hover`, `--aw-focus` outline on `:focus-visible`.
  - `.aw-decorator`, `.aw-viewbox`, `.aw-relative-panel`: inherit `--aw-text` and enforce `min-width: 0; min-height: 0`.
  - `.aw-stack-panel`, `.aw-wrap-panel`, `.aw-scroll-viewer`, `.aw-grid`, `.aw-uniform-grid`, `.aw-dock-panel`, `.aw-canvas`: structural defaults only—style directly with `Class` or `Style`.

## Common Pitfalls & Best Practices

> [!WARNING]
> **`Grid` uses CSS track syntax, not XAML `*` or `Grid.Row` attributes.** Pass standard CSS values such as `ColumnDefinitions="220px 1fr auto"` and place spanning children with `style="grid-column: 1 / 3"` or Tailwind utilities (`col-span-2`).

> [!WARNING]
> **`Canvas`, `GridSplitter`, and `RelativePanel` need explicit or parent-allocated dimensions.** `Canvas` children are absolutely positioned and do not contribute to canvas height; give `Canvas` and `GridSplitter` an explicit size (`Class="h-64 w-full"` or flex-grow inside a sized parent). In `RelativePanel`, right/bottom/center panel alignment also requires a sized panel box.

> [!TIP]
> **Prefer CSS Flexbox/Grid for new cross-platform layouts.** Classic panels shine when porting Avalonia/WPF views or when you specifically want `DockPanel` edge-docking, `GridSplitter` keyboard-accessible resizing, or `Viewbox` uniform scaling without reflow.

## Related Controls

- [Layout Engine](../../layout.md)
- [Migrating from Avalonia](../../migrating-from-avalonia.md)
- [Navigation, Menus & Feedback Overview](navigation-menus.md)
- [SplitView, TabControl & TabStrip](splitview-tabcontrol.md)
- [Shadcn Resizable](../shadcn/resizable.md)
- [Themes & Design Tokens](../../themes-tokens.md)

---
# Navigation, Menus & Feedback (Fluent Desktop)
Slug: `controls/fluent/navigation-menus` | Section: `fluent` | Raw: `https://awaui.com/docs/controls/fluent/navigation-menus.md`

# Navigation, Menus & Feedback (Fluent Desktop)

`AwAUI.Controls` ships a complete desktop shell family styled by `AwAUI.Themes.Fluent`: navigation containers, hierarchical menus, anchored overlays, progress/status feedback, and utility presenters. Use this page as your shell-composition roadmap and as the full API reference for `Carousel`, `TransitioningContentControl`, `Separator`, and `SelectableTextBlock`.

## Visual Preview

![AwAUI Fluent navigation shell, menus, Carousel, TransitioningContentControl, InfoBar, ProgressBar, Separator, and SelectableTextBlock](/images/controls/fluent/navigation-menus.png)

## Control Decision Matrix

| Category | Control | Role | Deep-Dive Reference / Alternative |
|---|---|---|---|
| **Navigation** | `SplitView` | Collapsible side navigation pane (`Inline`, `Overlay`, `CompactInline`, `CompactOverlay`) | [SplitView, TabControl & TabStrip](splitview-tabcontrol.md) · [Shadcn Sidebar](../shadcn/sidebar.md) |
| **Navigation** | `TabControl` / `TabStrip` | Self-contained tabs vs decoupled `tablist` headers | [SplitView, TabControl & TabStrip](splitview-tabcontrol.md) · [Shadcn Tabs](../shadcn/tabs.md) |
| **Navigation** | `Carousel` | Horizontally paged slides with swipe/drag, prev/next buttons & dot indicators | Documented below · [Shadcn Accordion & Carousel](../shadcn/accordion-carousel.md) |
| **Navigation** | `TransitioningContentControl` | Identity-keyed content switcher with enter/exit CSS keyframes & focus handoff | Documented below |
| **Menus & Overlays** | `Menu` / `MenuItem` | Top horizontal menu bar with nested submenus, checks, radios & `ICommand` | [Menu, ContextMenu, MenuFlyout & Popup](menus-flyouts.md) |
| **Menus & Overlays** | `ContextMenu` / `MenuFlyout` | Right-click/long-press menu & button-triggered action flyout | [Menu, ContextMenu, MenuFlyout & Popup](menus-flyouts.md) · [Shadcn Dropdown & Context Menu](../shadcn/dropdown-context-menu.md) |
| **Menus & Overlays** | `Popup` / `ToolTip` / `Flyout` | Low-level anchored dialog, hover/focus hint, and trigger-bound non-modal surface | [Menus & Popup](menus-flyouts.md) · [InfoBar & ToolTip](infobar-progress.md) |
| **Feedback** | `InfoBar` / `Expander` | Live-region status banner (`status`/`alert`) & collapsible disclosure section | [InfoBar, Progress & Disclosure](infobar-progress.md) |
| **Feedback** | `ProgressBar` / `ProgressRing` | Linear bar & SVG circular indicator (determinate or indeterminate) | [InfoBar, Progress & Disclosure](infobar-progress.md) |
| **Utilities** | `Separator` | Accessible horizontal or vertical divider (`role="separator"`) | Documented below |
| **Utilities** | `SelectableTextBlock` | Read-only multiline text with pointer selection & OS copy shortcuts | Documented below |

## Shell Composition & `.awaui` Examples

### Complete Desktop App Shell

A typical desktop window pairs a `DockPanel` frame with a top `Menu`, a `SplitView` navigation rail, a `TabStrip` driving a `TransitioningContentControl`, inline `InfoBar`/`ProgressBar` feedback, `Separator` dividers, and a copyable `SelectableTextBlock` for diagnostics:

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<DockPanel Class="h-full w-full">
    <div data-dock="top" class="flex items-center gap-2 px-2 py-1 border-b">
        <Menu>
            <MenuItem Header="File">
                <MenuItem Header="Reload Snapshot" InputGesture="Ctrl+R" OnClick="@(_ => Reload())" />
                <Separator />
                <MenuItem Header="Close Banner" OnClick="@(_ => _bannerOpen.Value = false)" />
            </MenuItem>
            <MenuItem Header="View">
                <MenuItem Header="Toggle Sidebar" OnClick="@(_ => _paneOpen.Value = !_paneOpen.Value)" />
            </MenuItem>
        </Menu>
        <Separator Orientation="Orientation.Vertical" />
        <text class="text-sm opacity-75">AwAUI Desktop Shell</text>
    </div>

    <SplitView DisplayMode="SplitViewDisplayMode.CompactInline"
               @bind-IsPaneOpen="_paneOpen"
               OpenPaneLength="220"
               CompactPaneLength="48"
               PaneAriaLabel="Workspace navigation">
        <Pane>
            <StackPanel Spacing="6">
                <text class="font-semibold">Views</text>
                <Button OnClick="@(_ => _tab.Value = 0)">Overview</Button>
                <Button OnClick="@(_ => _tab.Value = 1)">Diagnostics</Button>
            </StackPanel>
        </Pane>
        <CompactPane>
            <StackPanel Spacing="6" Class="items-center">
                <text>◉</text>
                <text>≡</text>
            </StackPanel>
        </CompactPane>

        <StackPanel Spacing="12" Class="p-4">
            <InfoBar Severity="InfoBarSeverity.Success"
                     Title="Hot reload active"
                     Message="Changes apply incrementally without restarting the window."
                     @bind-IsOpen="_bannerOpen" />

            <TabStrip Items="@_views" @bind-SelectedIndex="_tab" AriaLabel="Workspace views" />
            <Separator />

            <TransitioningContentControl ContentKey="@_tab.Value"
                                         TransitionDuration="@TimeSpan.FromMilliseconds(180)">
                @if (_tab.Value == 0)
                {
                    <StackPanel Spacing="8">
                        <ProgressBar Value="72" Maximum="100" ShowProgressText="true" />
                        <Expander Header="Renderer details" DefaultIsExpanded="true">
                            <text>Prefers platform GPU RHI with automatic software fallback.</text>
                        </Expander>
                    </StackPanel>
                }
                else
                {
                    <SelectableTextBlock Text="Runtime: .NET 11 NativeAOT&#10;Renderer: Metal / Vulkan / D3D12&#10;Frame budget: 8.3ms (120fps)" />
                }
            </TransitioningContentControl>
        </StackPanel>
    </SplitView>
</DockPanel>

@code {
    readonly State<bool> _paneOpen = new(true);
    readonly State<bool> _bannerOpen = new(true);
    readonly State<int> _tab = new(0);

    static readonly IReadOnlyList<TabStripItem> _views =
    [
        new TabStripItem("Overview", Key: "overview"),
        new TabStripItem("Diagnostics", Key: "diagnostics"),
    ];

    void Reload() => _bannerOpen.Value = true;
}
```

### Paged Onboarding Wizard with `Carousel`

```razor
@using AwAUI.Controls

<Carousel Class="w-full max-w-lg"
          @bind-SelectedIndex="_slide"
          ShowNavigation="true"
          ShowIndicators="true"
          IsLooping="false"
          CarouselAriaLabel="Release highlights"
          IndicatorsAriaLabel="Highlight slides">
    <div class="p-8 text-center">
        <text class="font-semibold">1. Pure C# Layout & CSS Engine</text>
    </div>
    <div class="p-8 text-center">
        <text class="font-semibold">2. Fluent Desktop & Shadcn Themes</text>
    </div>
    <div class="p-8 text-center">
        <text class="font-semibold">3. NativeAOT Single-Binary Packaging</text>
    </div>
</Carousel>

@code {
    readonly State<int> _slide = new(0);
}
```

## API Reference

### Carousel

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Children` | `NodeList?` | `null` | Slide nodes rendered in order (`flex: 0 0 100%`) |
| `SelectedIndex` | `int?` | `null` | Controlled visible slide index (clamped to `0..Count-1`; `null` uses internal state) |
| `DefaultSelectedIndex` | `int` | `0` | Initial slide index when uncontrolled |
| `SelectedIndexChanged` | `Action<int>?` | `null` | Fires when the active slide changes; supports `@bind-SelectedIndex` |
| `ShowNavigation` | `bool` | `true` | Renders previous/next overlay buttons when `Children.Count > 1` |
| `ShowIndicators` | `bool` | `true` | Renders dot tablist indicators when `Children.Count > 1` |
| `IsLooping` | `bool` | `true` | Wraps from last slide to first (and vice versa); when `false`, edge nav buttons disable |
| `IsEnabled` | `bool` | `true` | Enables dragging, navigation buttons, and indicators |
| `PreviousLabel` / `NextLabel` | `string?` | `"Previous slide"` / `"Next slide"` | Accessible `aria-label` on `[part="previous"]` and `[part="next"]` |
| `CarouselAriaLabel` | `string?` | `null` | Accessible label on the `role="region"` (`aria-roledescription="carousel"`) root |
| `IndicatorsAriaLabel` | `string?` | `null` | Accessible label on `[part="indicators"]` (`role="tablist"`) |

### TransitioningContentControl

Inherits `ContentControl` (`Content`, `ContentTemplate`, `Children`).

| Property | Type | Default | Description |
|---|---|---|---|
| `ContentKey` | `object?` | `null` | Identity key whose change triggers a transition. If omitted, compares data `Content` by equality or `Node.Key` |
| `IsTransitionEnabled` | `bool` | `true` | Enables enter/exit keyframe animations; `false` swaps immediately |
| `TransitionDuration` | `TimeSpan` | `150ms` | Enter & exit duration; `TimeSpan.Zero` or negative disables the exiting overlay phase |

### Separator & SelectableTextBlock

| Control | Property | Type | Default | Description |
|---|---|---|---|---|
| `Separator` | `Orientation` | `Orientation` | `Horizontal` | `Horizontal` divides rows (`width: 100%; height: 1px`); `Vertical` divides columns (`width: 1px; min-height: 1em`) |
| `Separator` | `AriaLabel` | `string?` | `null` | Optional accessible name on `role="separator"` (inherited from `Control`) |
| `SelectableTextBlock` | `Text` | `string?` | `null` | Plain text rendered inside a read-only `TextArea` (`role="textbox"`, `aria-readonly="true"`) |

## Keyboard Navigation, Accessibility & Fluent Styling

- **`Carousel` interaction**: Drag horizontally (mouse or touch) past **1/5 of the viewport width** to advance or reverse one slide; shorter drags snap back smoothly (`touch-action: pan-y` preserves vertical page scroll). `ArrowLeft`, `ArrowRight`, `Home`, and `End` page slides while focus is on the navigation buttons or on indicator tabs (`role="tablist"` / `role="tab"`).
- **`TransitioningContentControl` lifecycle & focus**: While exiting, the previous content keeps its instance key and subtree mounted under `[part="content"][data-exiting]` with `aria-hidden="true"`, `inert`, and `pointer-events: none` until `TransitionDuration` elapses on `Root.Clock`. If keyboard focus was inside the outgoing view, focus automatically moves to the incoming `[part="content"]` container after layout.
- **Reduced motion & coarse pointers**: Both `Carousel` and `TransitioningContentControl` honor `@media (prefers-reduced-motion: reduce)` by disabling CSS transitions/animations. Under `@media (pointer: coarse)`, Fluent expands `Carousel` `[part="previous"]` and `[part="next"]` buttons to at least `44px × 44px`.
- **Fluent CSS classes & tokens** (`fluent.css`):
  - `.aw-carousel`: parts `[part="viewport"]`, `[part="track"]`, `[part="slide"]`, `[part="previous"]`, `[part="next"]`, `[part="indicators"]`, `[part="indicator"]`; classes `.aw-carousel-nav`, `.aw-carousel-indicator`. Tokens: `--aw-border`, `--aw-radius`, `--aw-surface`, `--aw-text`, `--aw-control`, `--aw-control-edge`, `--aw-control-hover`, `--aw-input-edge`, `--aw-accent`, `--aw-focus`.
  - `.aw-transitioning-content`: injects `--aw-content-transition-duration` onto `[part="content"][data-entering]` and `[part="content"][data-exiting]`; inherits `--aw-text`.
  - `.aw-separator`: overrides default `opacity: 0.2` with `opacity: 1; background-color: var(--aw-border)`.
  - `.aw-selectable-textblock`: uses `field-sizing: content; user-select: text; white-space: pre-wrap; overflow-wrap: anywhere`, `--aw-focus` on `:focus-visible`, and `color-mix(in srgb, var(--aw-accent) 30%, transparent)` for `::selection`.

## Common Pitfalls & Best Practices

> [!WARNING]
> **Always pass `ContentKey` when using `TransitioningContentControl` with inline markup `Children`.** Unkeyed markup children keep the same identity across rebuilds, so without `ContentKey` the control updates in place without running enter/exit transitions.

> [!TIP]
> **Use `SelectableTextBlock` instead of `<text>` for logs, IDs, stack traces, and license keys.** Ordinary `<text>`/`TextBlock` nodes are non-selectable for fast layout and hit-testing; `SelectableTextBlock` opts into pointer drag selection and OS copy shortcuts (`Ctrl+C` / `Cmd+C`) while staying read-only and auto-sized.

## Related Controls

- [SplitView, TabControl & TabStrip](splitview-tabcontrol.md)
- [Menu, ContextMenu, MenuFlyout & Popup](menus-flyouts.md)
- [InfoBar, ProgressBar, ProgressRing, Expander & ToolTip](infobar-progress.md)
- [Panels (Classic Desktop Layout)](panels.md)
- [Buttons (Fluent Desktop)](buttons.md)
- [PopperEngine Primitive](../primitives/popper-engine.md) & [FocusScope Primitive](../primitives/focus-scope.md)

---
# DataGrid (Virtualized Enterprise Grid)
Slug: `controls/fluent/datagrid` | Section: `fluent` | Raw: `https://awaui.com/docs/controls/fluent/datagrid.md`

# DataGrid (Virtualized Enterprise Grid)

`AwAUI.Controls.DataGrid.DataGrid` is a virtualized desktop data grid for large tabular datasets with sticky column headers, single-column sorting, row selection (`Single`, `Multiple`, `Extended`), inline text/checkbox editing, and both vertical row and horizontal column virtualization.

## Overview & When to Use

Choose `DataGrid` when users inspect, sort, multi-select, and edit dense structured records in a keyboard-driven workspace (order books, audit logs, inventory tables, configuration matrices).

| Control | Best For | Editing | Hierarchy | Reflection-Free NativeAOT |
|---|---|---|---|---|
| **DataGrid** | Flat enterprise tables with sorting, inline editing, and horizontal + vertical virtualization | Built-in (`DataGridTextColumn`, `DataGridCheckBoxColumn`) | Flat | Use `DataGridTemplateColumn` or preserve row properties |
| [TreeDataGrid](treedatagrid.md) | Tree-tables or ultra-fast flat tables with strongly typed delegates | Custom via `TemplateColumn<T>` | Flat & Nested | 100% reflection-free by design |
| [ListBox & TreeView](listbox-treeview.md) | Single-column selectable lists or classic trees | Custom templates | Flat / Tree | Yes |
| [ItemsControl & ItemsRepeater](items-repeater.md) | Custom cards, feeds, or non-selectable virtualized layouts | Custom templates | Flat | Yes |
| [DataTable (Shadcn)](../shadcn/data-table.md) | Lightweight web-style composable tables with Shadcn styling | Custom | Flat | Yes |

## Visual Preview

![AwAUI Fluent DataGrid showing virtualized rows, sticky sortable column headers, checkbox column, and row selection](/images/controls/fluent/datagrid.png)

## Examples

### Complete `.awaui` Example

Because `DataGridColumn` instances are plain C# descriptors rather than UI `Node` elements, define and cache your `IList<DataGridColumn>` in `@code` and pass it to `Columns`. Always place `DataGrid` inside a height-bounded container so virtualization stays active.

```razor
@using System.Collections.ObjectModel
@using AwAUI.Controls.DataGrid
@using AwAUI.UI
@using GridSelectionMode = AwAUI.Controls.DataGrid.SelectionMode

<div class="dg-shell">
    <div class="dg-toolbar">
        <Button @onclick="AddNode">Add Node</Button>
        <text>Selected: @_selectedSummary.Value</text>
    </div>

    <DataGrid ItemsSource="@_nodes"
              Columns="@GridColumns"
              AutoGenerateColumns="false"
              CanUserSortColumns="true"
              SelectionMode="GridSelectionMode.Extended"
              GridLines="DataGridGridLines.Horizontal"
              HeadersVisibility="DataGridHeadersVisibility.All"
              RowHeight="34"
              HeaderHeight="34"
              RowKey="@(item => (item as ClusterNode)?.Id)"
              SelectionChanged="OnSelectionChanged"
              Style="flex:1;min-height:0;" />
</div>

@code {
    public sealed class ClusterNode
    {
        public required string Id { get; init; }
        public string Name { get; set; } = "";
        public string Backend { get; set; } = "";
        public double LatencyMs { get; set; }
        public bool AotEnabled { get; set; }
    }

    readonly ObservableCollection<ClusterNode> _nodes =
    [
        new() { Id = "win-01", Name = "Windows Host", Backend = "Direct3D 11", LatencyMs = 4.2, AotEnabled = true },
        new() { Id = "mac-01", Name = "macOS Host", Backend = "Metal", LatencyMs = 3.1, AotEnabled = true },
        new() { Id = "hmos-01", Name = "HarmonyOS Host", Backend = "GLES 3.0 / Vulkan", LatencyMs = 5.8, AotEnabled = true },
    ];

    readonly State<string> _selectedSummary = new("none");
    IList<DataGridColumn>? _columns;

    IList<DataGridColumn> GridColumns => _columns ??=
    [
        new DataGridTextColumn { Header = "Node", Binding = nameof(ClusterNode.Name), Width = DataGridLength.Star(2), MinWidth = 140 },
        new DataGridTextColumn { Header = "Backend", Binding = nameof(ClusterNode.Backend), Width = 160 },
        new DataGridTextColumn
        {
            Header = "Latency",
            Binding = nameof(ClusterNode.LatencyMs),
            FormatString = "0.0",
            Formatter = v => v is double ms ? $"{ms:0.0} ms" : "",
            Width = DataGridLength.Auto,
        },
        new DataGridCheckBoxColumn { Header = "AOT", Binding = nameof(ClusterNode.AotEnabled), Width = 72 },
        new DataGridTemplateColumn
        {
            Header = "Status",
            SortMemberPath = nameof(ClusterNode.LatencyMs),
            Width = 100,
            CellTemplate = item => item is ClusterNode n
                ? new Span { Children = { n.LatencyMs < 5.0 ? "Healthy" : "Elevated" } }
                : new Text(""),
        },
    ];

    void OnSelectionChanged(DataGridSelectionChangedEventArgs e)
    {
        _selectedSummary.Value = e.SelectedItems.Count == 0
            ? "none"
            : $"{e.SelectedItems.Count} row(s), primary #{e.SelectedIndex + 1}";
    }

    void AddNode()
    {
        int n = _nodes.Count + 1;
        _nodes.Add(new() { Id = $"node-{n:00}", Name = $"Worker #{n}", Backend = "Vulkan", LatencyMs = 4.5, AotEnabled = true });
    }
}

<style>
    .dg-shell { display: flex; flex-direction: column; gap: 8px; height: 360px; }
    .dg-toolbar { display: flex; align-items: center; gap: 12px; }
</style>
```

### Pure C# Construction & Programmatic Editing

When building UI trees in C# or automating inline edits, call `BeginEdit`, `SetEditText`, `CommitEdit`, `CancelEdit`, and `Refresh`:

```csharp
using AwAUI.Controls.DataGrid;
using AwAUI.UI;

var grid = new DataGrid
{
    ItemsSource = rows,
    AutoGenerateColumns = false,
    IsSelectionControlled = false,
    SelectionMode = SelectionMode.Extended,
    GridLines = DataGridGridLines.All,
    Columns =
    [
        new DataGridTemplateColumn
        {
            Header = "Service",
            Width = DataGridLength.Star(1.5),
            CanUserSort = false, // Avoid reflection-based SortMemberPath under strict NativeAOT
            CellTemplate = item => new Text(((ServiceRow)item!).Name),
        },
        new DataGridTextColumn { Header = "Replicas", Binding = nameof(ServiceRow.Replicas), Width = 100 },
    ],
};

// Programmatic edit cycle
if (grid.BeginEdit(rowIndex: 0, columnIndex: 1))
{
    grid.SetEditText("6");
    if (!grid.CommitEdit())
    {
        // Conversion or setter failed; grid.IsEditInvalid is true and the editor remains open.
        grid.CancelEdit();
    }
}

// Required after mutating a non-observable list or row properties externally
grid.Refresh();
```

## API Reference

### `DataGrid` Properties

| Property | Type | Default | Description |
|---|---|---|---|
| `ItemsSource` | `IEnumerable?` | `null` | Row collection; snapshotted on assignment and on `INotifyCollectionChanged`. Call `Refresh()` after in-place edits to plain lists. |
| `Columns` | `IList<DataGridColumn>` | empty `List` | Columns in display order. Auto-generated columns are appended here when `AutoGenerateColumns` is `true`. |
| `AutoGenerateColumns` | `bool` | `false` | Generates a `DataGridTextColumn` for each public readable non-indexer instance property (excluding non-`string` `IEnumerable`s). |
| `RowHeight` | `double` | `32` | Fixed height of every data row in logical pixels (`<= 0` or infinity falls back to `32`). |
| `ColumnWidth` | `DataGridLength` | `DataGridLength.Star(1)` | Default width for columns whose `Width` is `null`. |
| `GridLines` | `DataGridGridLines` | `None` | Separator lines drawn between rows/columns (`None`, `Horizontal`, `Vertical`, `All`). |
| `HeadersVisibility` | `DataGridHeadersVisibility` | `Column` | Visible header regions (`None`, `Column`, `Row`, `All`). Row headers display 1-based row numbers. |
| `HeaderHeight` | `double` | `32` | Height of the sticky column-header row in logical pixels. |
| `RowHeaderWidth` | `double` | `32` | Width of the row-header column in logical pixels. |
| `SelectionMode` | `SelectionMode` | `Extended` | `Single`, `Multiple`, or `Extended`. |
| `CanUserSortColumns` | `bool` | `true` | Allows clicking column headers to cycle sort direction. |
| `IsReadOnly` | `bool` | `false` | Blocks inline editing across all columns and sets `aria-readonly="true"`. |
| `IsEnabled` | `bool` | `true` | Enables focus and input; sets `aria-disabled="true"` when `false`. |
| `IsVirtualized` | `bool` | `true` | Mounts only rows near the viewport; set `false` to mount all rows. |
| `Overscan` | `int` | `2` | Extra rows mounted above and below the viewport. |
| `RowKey` | `Func<object?, object?>?` | `null` | Stable key selector used to preserve selection across refreshes/re-sorts when row instances are replaced. |
| `IsSelectionControlled` | `bool` | `false` | When `true`, `SelectedItem` / `SelectedIndex` are enforced on every build (including clearing). |
| `SelectedItem` | `object?` | `null` | Primary selected row object (`SelectedItem` wins if both `SelectedItem` and `SelectedIndex` are set). |
| `SelectedIndex` | `int` | `-1` | Primary selected row index in display (sorted) order. |

### Read-Only State, Callbacks & Methods

| Member | Signature | Description |
|---|---|---|
| `RowCount` / `CurrentRowIndex` / `CurrentColumnIndex` | `int` | Displayed row count and focused cell coordinates (`-1` when absent). |
| `ActiveColumns` / `ColumnActualWidths` | `IReadOnlyList<DataGridColumn>` / `IReadOnlyList<double>` | Active columns (including auto-generated) and their last allocated pixel widths. |
| `SelectedItems` / `CurrentSelectedItem` / `CurrentSelectedIndex` | `IReadOnlyList<object?>` / `object?` / `int` | Live selection snapshot in display order. |
| `IsEditing` / `EditRowIndex` / `EditColumnIndex` / `EditText` / `IsEditInvalid` | `bool` / `int` / `int` / `string?` / `bool` | Active inline edit state and validation failure flag (`data-invalid="true"`). |
| `SelectedIndexChanged` | `Action<int>?` | Invoked when the primary selected display index changes. |
| `SelectionChanged` | `Action<DataGridSelectionChangedEventArgs>?` | Invoked with `SelectedItems`, `AddedItems`, `RemovedItems`, and `SelectedIndex`. |
| `Refresh()` | `void` | Drops the cached source snapshot, marks sort order dirty, and rebuilds. |
| `BeginEdit(...)` / `CommitEdit()` / `CancelEdit()` / `SetEditText(string?)` | `bool` / `bool` / `void` / `void` | Programmatic inline editing (`BeginEdit` accepts `()`, `(row, col)`, or `(row, DataGridColumn)`). |
| `ClearSelection()` / `SelectAll()` | `void` | Clears selection (including in uncontrolled mode) or selects all rows in multi-select modes. |

### Column Types & Properties

All built-in columns inherit from `DataGridColumn` (`closed class`):

| Column / Base Member | Type | Default | Description |
|---|---|---|---|
| `DataGridColumn.Header` | `object?` | `null` | `Node` or text formatted with `CultureInfo.CurrentCulture`. |
| `DataGridColumn.Binding` | `string?` | `null` | Public instance property path (supports dotted paths such as `"Address.City"`). |
| `DataGridColumn.SortMemberPath` | `string?` | `null` | Property path used for sorting; falls back to `Binding`. |
| `DataGridColumn.Width` | `DataGridLength?` | `null` | Explicit width; falls back to `DataGrid.ColumnWidth`. |
| `DataGridColumn.MinWidth` / `MaxWidth` | `double` | `24` / `∞` | Clamping bounds in logical pixels. |
| `DataGridColumn.CanUserSort` / `SortDirection` / `Comparer` | `bool` / `DataGridSortDirection` / `IComparer?` | `true` / `None` / `null` | Sorting control; stable sort preserves source order on ties. |
| `DataGridColumn.IsReadOnly` / `CanEdit` / `ActualWidth` | `bool` / `bool` / `double` | `false` / `!IsReadOnly` / `0` | Per-column editability and last layout width. |
| `DataGridTextColumn` | `Formatter` (`Func<object?, string?>?`), `FormatString` (`string?`) | `null` | Displays formatted text; edits via inline `<Input>` (`Role.TextBox`). `Formatter` takes precedence over `FormatString`. |
| `DataGridCheckBoxColumn` | *(inherits `DataGridColumn`)* | — | Displays a checkbox (`Role.CheckBox`); toggles and commits immediately on click, `Space`, or `Enter`. |
| `DataGridTemplateColumn` | `CellTemplate` (`Func<object?, Node>?`) | `null` | Read-only custom cell template (`CanEdit` is always `false`). |

### `DataGridLength` & Enums

- **`DataGridLength`** (`readonly struct`): `DataGridLength.Auto`, `DataGridLength.Pixel(double)` (or implicit `double`), `DataGridLength.Star(double value = 1)`. Properties: `Value`, `UnitType` (`DataGridLengthUnitType`: `Auto`, `Pixel`, `Star`), `IsAuto`, `IsAbsolute`, `IsStar`. Fixed and `Auto` columns allocate first; `Star` columns share remaining viewport width (falling back to `120px * weight` before first measurement). `Auto` samples up to 2,000 rows (`chars * 7.5 + 20`, clamped to `40..400px`).
- **`SelectionMode`**: `Single` (`0`), `Multiple` (`1`, click toggles), `Extended` (`2`, click replaces; `Ctrl/Cmd` toggles; `Shift` selects range).
- **`DataGridSortDirection`**: `None` (`0`), `Ascending` (`1`), `Descending` (`2`).
- **`DataGridGridLines`**: `None` (`0`), `Horizontal` (`1`), `Vertical` (`2`), `All` (`3`).
- **`DataGridHeadersVisibility`**: `None` (`0`), `Column` (`1`), `Row` (`2`), `All` (`3`).
- **`DataGridSelectionChangedEventArgs`**: `SelectedItems`, `AddedItems`, `RemovedItems`, `SelectedIndex`.

## Keyboard Navigation & Accessibility

- **Navigation**: `ArrowUp` / `ArrowDown` / `ArrowLeft` / `ArrowRight` move the current cell (`Shift` extends row range; `Ctrl`/`Cmd` moves focus without replacing selection). `PageUp` / `PageDown` step by one viewport page. `Home` / `End` jump to the first/last column (`Ctrl`/`Cmd + Home`/`End` jump to the first/last row). `Tab` / `Shift+Tab` advance cell-by-cell across rows. `Ctrl+A` / `Cmd+A` selects all rows in `Multiple`/`Extended` modes.
- **Editing**: `F2` enters edit mode on the current editable cell; `Enter` toggles an editable checkbox, enters edit mode on an editable text cell, or moves down if read-only; `Space` toggles an editable checkbox or selects/toggles the current row. While editing, `Enter` commits and advances down, `Tab` / `Shift+Tab` commits and advances horizontally, and `Escape` cancels and discards the draft.
- **ARIA**: Root emits `role="grid"`, `aria-rowcount`, `aria-colcount`, `aria-multiselectable`, `aria-readonly`, and `aria-disabled`. Headers emit `role="columnheader"`, `aria-colindex`, `data-sortable`, and `data-sorted`. Rows emit `role="row"`, `aria-rowindex`, `aria-selected`, and `data-selected`; cells emit `role="gridcell"`, `data-current`, `data-editing`, `data-invalid`, and `aria-invalid`.

## Styling, Virtualization & NativeAOT

- **CSS Classes & Parts**: `.aw-datagrid` (plus `.aw-datagrid-gridlines-horizontal` / `.aw-datagrid-gridlines-vertical`), `.aw-datagrid-header` (`part="header"`), `.aw-datagrid-column-header`, `.aw-datagrid-sort-indicator`, `.aw-datagrid-corner`, `.aw-datagrid-row` (`part="row"`), `.aw-datagrid-row-header`, `.aw-datagrid-cell` (`part="cell"`), `.aw-datagrid-editor`, `.aw-datagrid-checkbox`.
- **Fluent Theme Tokens**: Styled by `--aw-surface`, `--aw-bg` (alternating rows), `--aw-control`, `--aw-control-hover`, `--aw-border`, `--aw-radius`, `--aw-text`, `--aw-text-muted`, `--aw-disabled-text`, `--aw-accent`, `--aw-accent-text`, `--aw-focus`, `--aw-danger`, `--aw-input-edge`, `--aw-control-padding-x`, and `--aw-font-size`. Supports compact density (`data-aw-compact`) and high-contrast selection outlines (`data-theme="high-contrast"` / `forced-colors: active`).
- **Virtualization**: Uses `AwAUI.Controls.Primitives.Virtualizer` (the same engine that pairs with `PrefixSumTree` for variable-height lists) in fixed-height `O(1)` mode (`ItemSize = RowHeight`, `MaxRenderedItems = 10_000`) plus horizontal column windowing (`ComputeVisibleColumns` with 1-column overscan). During vertical-only scrolls where grid inputs are unchanged, realized `DataGridRow` components skip rebuilding via revision tracking.
- **NativeAOT (`<PublishAot>true</PublishAot>`)**: `DataGridBinding` and `AutoGenerateColumns` use runtime reflection (`IL2070`), so `AwAUI.Controls.DataGrid` sets `<IsAotCompatible>false</IsAotCompatible>`. For AOT apps: keep `AutoGenerateColumns="false"`, use `DataGridTemplateColumn` for reflection-free display, preserve public properties on any row type bound via string `Binding` paths, or use [TreeDataGrid](treedatagrid.md) with `FlatTreeDataGridSource<T>` for a 100% reflection-free flat grid.

## Common Pitfalls & Best Practices

> [!WARNING]
> **Unbounded container height disables virtualization**: Never place `DataGrid` directly inside an auto-sized container or outer `ScrollViewer` without a constrained height. Use a bounded height or flex chain (`display: flex; flex-direction: column;` with `Style="flex:1;min-height:0;"`) so `ScrollController` measures a finite viewport.

> [!WARNING]
> **Inline editing requires reference-type rows**: `DataGridBinding.TrySet` rejects `struct` / value-type rows because boxed copies cannot write back to the source collection. Use mutable `class` models with public setters for editable columns.

> [!TIP]
> **Cache the `Columns` list and qualify `SelectionMode`**: Re-creating `Columns` on every render resets column `SortDirection` and forces full rebuilds. Cache it in a field (`_columns ??= [...]`), and alias `AwAUI.Controls.DataGrid.SelectionMode` when `@using AwAUI.Controls` is also imported to avoid enum name collisions.

## Related Controls

- [TreeDataGrid (Hierarchical Grid)](treedatagrid.md)
- [DataGrid & TreeDataGrid Guide](../../fluent-datagrid.md)
- [ListBox & TreeView](listbox-treeview.md)
- [ItemsControl & ItemsRepeater](items-repeater.md)
- [DataTable (Shadcn)](../shadcn/data-table.md)
- [Lists, TreeView & Virtualized Collections](../../fluent-collections.md)
- [Fluent Desktop Controls Guide](../../fluent-controls.md)
- [NativeAOT Publishing](../../native-aot.md)
- [Avalonia Migration: DataGrid & Testing](../../migration/avalonia-datagrid-testing.md)

---
# TreeDataGrid (Hierarchical Grid)
Slug: `controls/fluent/treedatagrid` | Section: `fluent` | Raw: `https://awaui.com/docs/controls/fluent/treedatagrid.md`

# TreeDataGrid (Hierarchical Grid)

`AwAUI.Controls.DataGrid.TreeDataGrid` combines expandable tree hierarchies with multi-column grid alignment, per-level stable sorting, row selection, and fixed-height viewport virtualization. All column accessors and child selectors are strongly typed C# delegates—eliminating runtime reflection for NativeAOT deployments.

## Overview & When to Use

Use `TreeDataGrid` for file explorers, project trees, dependency graphs, profiler call stacks, and multi-level BOM/accounting tables—or use it with `FlatTreeDataGridSource<T>` as a 100% reflection-free high-throughput flat grid under `<PublishAot>true</PublishAot>`.

| Control | Data Model | Column Access | Built-In Inline Editing | Hierarchy & Indentation |
|---|---|---|---|---|
| **TreeDataGrid** | `FlatTreeDataGridSource<T>` or `HierarchicalTreeDataGridSource<T>` | Strongly typed delegates (`TextColumn<T>`, `TemplateColumn<T>`) | Custom via `TemplateColumn<T>` | `HierarchicalExpanderColumn<T>` |
| [DataGrid](datagrid.md) | `IEnumerable` (`ItemsSource`) | Property-path `Binding` + `DataGridTemplateColumn` | Built-in text & checkbox editors | Flat only |
| [ListBox & TreeView](listbox-treeview.md) | `ItemsSource` / `TreeViewItem` | `ItemTemplate` | Custom | Single-column tree |
| [ItemsControl & ItemsRepeater](items-repeater.md) | `ItemsSource` | `ItemTemplate` | Custom | Flat only |
| [DataTable (Shadcn)](../shadcn/data-table.md) | Composable Shadcn markup | Direct component markup | Custom | Flat only |

## Visual Preview

![AwAUI Fluent TreeDataGrid showing expandable hierarchical branches, multi-column alignment, sortable headers, and selected rows](/images/controls/fluent/treedatagrid.png)

## Examples

### Hierarchical `TreeDataGrid` (`.awaui`)

Create and cache a `HierarchicalTreeDataGridSource<T>` in `@code`, wrap the primary column in `HierarchicalExpanderColumn<T>`, and constrain the grid's container height so row virtualization remains active.

```razor
@using AwAUI.Controls.DataGrid
@using AwAUI.UI
@using GridSelectionMode = AwAUI.Controls.DataGrid.SelectionMode

<div class="tdg-shell">
    <div class="tdg-toolbar">
        <Button @onclick="() => Source.ExpandAll()">Expand all</Button>
        <Button @onclick="() => Source.CollapseAll()">Collapse all</Button>
        <text>Selected: @SelectedSummary</text>
    </div>

    <TreeDataGrid Source="@Source"
                  SelectionMode="GridSelectionMode.Extended"
                  CanUserSortColumns="true"
                  RowHeight="32"
                  HeaderHeight="32"
                  SelectedIndexChanged="idx => _selectedIndex.Value = idx"
                  Style="flex:1;min-height:0;" />
</div>

@code {
    public sealed class PackageNode(string name, string kind, int sizeKb, params PackageNode[] children)
    {
        public string Name { get; } = name;
        public string Kind { get; } = kind;
        public int SizeKb { get; } = sizeKb;
        public IReadOnlyList<PackageNode> Children { get; } = children;
    }

    readonly State<int> _selectedIndex = new(-1);
    HierarchicalTreeDataGridSource<PackageNode>? _source;

    HierarchicalTreeDataGridSource<PackageNode> Source => _source ??= CreateSource();

    static HierarchicalTreeDataGridSource<PackageNode> CreateSource()
    {
        var controls = new PackageNode(
            "AwAUI.Controls.DataGrid", "Project", 310,
            new PackageNode("DataGrid.cs", "C# Source", 48),
            new PackageNode("TreeDataGrid.cs", "C# Source", 32),
            new PackageNode("TreeDataGridSource.cs", "C# Source", 14));

        var root = new PackageNode("src", "Folder", 990, controls);

        var source = new HierarchicalTreeDataGridSource<PackageNode>(
            items: [root],
            childrenSelector: node => node.Children,
            hasChildrenSelector: node => node.Children.Count > 0);

        source.Columns.Add(new HierarchicalExpanderColumn<PackageNode>(
            new TextColumn<PackageNode>("Name", n => n.Name, DataGridLength.Star(2)))
        {
            IndentSize = 18,
        });
        source.Columns.Add(new TextColumn<PackageNode>("Kind", n => n.Kind, 120));
        source.Columns.Add(new TextColumn<PackageNode>("Size", n => n.SizeKb, DataGridLength.Star(1))
        {
            Formatter = v => v is int kb ? $"{kb} KB" : "—",
            Comparer = Comparer<PackageNode>.Create((a, b) => a.SizeKb.CompareTo(b.SizeKb)),
        });
        source.Columns.Add(new TemplateColumn<PackageNode>(
            header: "Badge",
            cellTemplate: n => new Span { Children = { n.Children.Count > 0 ? "Branch" : "Leaf" } },
            width: 96)
        {
            SortBy = n => n.Children.Count,
        });

        source.SetExpanded(root, true);
        return source;
    }

    string SelectedSummary
    {
        get
        {
            int idx = _selectedIndex.Value;
            return idx >= 0 && idx < Source.Rows.Count && Source.Rows[idx].Model is PackageNode node
                ? $"{node.Name} ({node.Kind})"
                : "none";
        }
    }
}

<style>
    .tdg-shell { display: flex; flex-direction: column; gap: 8px; height: 340px; }
    .tdg-toolbar { display: flex; align-items: center; gap: 8px; }
</style>
```

### Reflection-Free Flat Grid in Pure C# (`FlatTreeDataGridSource<T>`)

For flat high-throughput tables under `<PublishAot>true</PublishAot>`, pair `TreeDataGrid` with `FlatTreeDataGridSource<T>`:

```csharp
using AwAUI.Controls.DataGrid;
using AwAUI.UI;

public sealed record MetricRow(string Host, double CpuPercent, long MemoryMb);

var flatSource = new FlatTreeDataGridSource<MetricRow>(metrics);
flatSource.Columns.Add(new TextColumn<MetricRow>("Host", m => m.Host, DataGridLength.Star(2)));
flatSource.Columns.Add(new TextColumn<MetricRow>("CPU", m => m.CpuPercent, 110) { FormatString = "0.0'%'" });
flatSource.Columns.Add(new TemplateColumn<MetricRow>(
    "Memory",
    m => new Span { Children = { $"{m.MemoryMb} MB" } },
    DataGridLength.Auto)
{
    SortBy = m => m.MemoryMb,
});

var grid = new TreeDataGrid
{
    Source = flatSource,
    SelectionMode = SelectionMode.Extended,
    RowHeight = 30,
    HeaderHeight = 32,
};
grid.SelectionChanged += (_, e) =>
{
    // Inspect e.SelectedItems, e.AddedItems, e.RemovedItems, e.SelectedIndex
};

// Replace data at runtime; automatically rebuilds rows and notifies TreeDataGrid.
flatSource.Items = updatedMetrics;
```

## API Reference

### `TreeDataGrid` Properties

| Property | Type | Default | Description |
|---|---|---|---|
| `Source` | `TreeDataGridSource?` | `null` | Flat or hierarchical source (`FlatTreeDataGridSource<T>` / `HierarchicalTreeDataGridSource<T>`). Swapping clears selection and resets `CurrentRowIndex`. |
| `RowHeight` | `double` | `32` | Fixed height of every visible row in logical pixels (`<= 0` or infinity falls back to `32`). |
| `HeaderHeight` | `double` | `32` | Height of the sticky header bar in logical pixels. Set to `0` to hide headers. |
| `ColumnWidth` | `DataGridLength` | `DataGridLength.Star(1)` | Default column width when `TreeDataGridColumn.Width` is `null`. |
| `SelectionMode` | `SelectionMode` | `Single` | `Single`, `Multiple`, or `Extended`. (Note: defaults to `Single`, unlike `DataGrid`'s `Extended`.) |
| `CanUserSortColumns` | `bool` | `true` | Allows clicking column headers to cycle sort direction (`None` -> `Ascending` -> `Descending` -> `None`). |
| `IsEnabled` | `bool` | `true` | Enables focus, pointer selection, header sorting, and keyboard navigation. |
| `IsVirtualized` | `bool` | `true` | Mounts only rows intersecting the viewport plus `Overscan`. |
| `Overscan` | `int` | `2` | Extra rows rendered above and below the viewport. |

### Read-Only State, Events & Methods

| Member | Signature | Description |
|---|---|---|
| `RowCount` / `CurrentRowIndex` | `int` | Count of currently flattened visible rows and active keyboard row index (`-1` when empty). |
| `SelectedIndex` / `SelectedIndices` | `int` / `IReadOnlyList<int>` | Primary selected row index and all selected row indices. |
| `SelectedItems` | `IReadOnlyList<object?>` | Underlying `TreeDataGridRowModel.Model` objects for all selected rows. |
| `SelectionChanged` | `event EventHandler<DataGridSelectionChangedEventArgs>?` | .NET event raised whenever the selection set changes. |
| `SelectedIndexChanged` | `Action<int>?` | Callback property invoked with the primary selected index when selection changes. |
| `Refresh()` | `void` | Forces a visual rebuild of the grid. |

### Sources & Row Model

| Type / Member | Signature / Purpose |
|---|---|
| `TreeDataGridSource` | Abstract contract exposing `Columns` (`IList<TreeDataGridColumn>`), `Rows` (`IReadOnlyList<TreeDataGridRowModel>`), `event Action? Changed`, `ToggleExpand(int)`, `Expand(int)`, `Collapse(int)`, `ExpandAll()`, `CollapseAll()`, `SortBy(TreeDataGridColumn?, DataGridSortDirection)`. |
| `FlatTreeDataGridSource<T>` | Constructed with `IEnumerable<T> items`. Assign `Items` to replace data and fire `Changed`. `SortBy` performs stable sorting; expand/collapse methods are no-ops. |
| `HierarchicalTreeDataGridSource<T>` | Constructed with `(IEnumerable<T> items, Func<T, IEnumerable<T>?> childrenSelector, Func<T, bool>? hasChildrenSelector = null)`. Exposes `Items`, `ChildrenSelector`, `HasChildrenSelector`, `IsExpanded(T)`, and `SetExpanded(T, bool)`. `SortBy` stably sorts each sibling level independently while preserving hierarchy. |
| `TreeDataGridRowModel` | Flattened visible row metadata: `Model` (`object?`), `Level` (`int`, 0-based), `HasChildren` (`bool`), `IsExpanded` (`bool`), `ParentIndex` (`int`, `-1` for roots). |

### Column Types & Enums

All columns derive from `TreeDataGridColumn` (`Header`, `Width`, `MinWidth` = `24`, `MaxWidth` = `∞`, `CanUserSort` = `true`, `SortDirection`, `ActualWidth`):

| Column Type | Constructors & Key Properties | Description |
|---|---|---|
| `TextColumn<T>` | `TextColumn(header, Func<T, object?> selector, DataGridLength? width = null)`; `Selector`, `FormatString`, `Formatter`, `Comparer` (`IComparer<T>?`) | Formats typed values with `Formatter` > `FormatString` > `CultureInfo.CurrentCulture` and sorts via `Comparer` or `Selector`. |
| `TemplateColumn<T>` | `TemplateColumn(header, Func<T, Node> cellTemplate, DataGridLength? width = null)`; `CellTemplate`, `SortBy` (`Func<T, object?>?`), `Comparer` (`IComparer<T>?`) | Renders arbitrary `Node` content per model and optionally sorts via `Comparer` or `SortBy`. |
| `HierarchicalExpanderColumn<T>` | `HierarchicalExpanderColumn(TreeDataGridColumn inner)`; `Inner`, `IndentSize` (default `16`) | Wraps any inner column with `Level * IndentSize` padding and a `▸`/`▾` expand button (or `18px` leaf spacer). Copies header, width bounds, and sort settings from `Inner`. |

Shared types from `AwAUI.Controls.DataGrid`: `DataGridLength` (`Auto`, `Pixel(double)` / implicit `double`, `Star(double = 1)`), `DataGridLengthUnitType` (`Auto`, `Pixel`, `Star`), `SelectionMode` (`Single`, `Multiple`, `Extended`), and `DataGridSortDirection` (`None`, `Ascending`, `Descending`).

## Keyboard Navigation & Accessibility

- **Row & Tree Navigation**: `ArrowUp` / `ArrowDown` and `Home` / `End` move the current row (`Shift` extends selection range in `Multiple` / `Extended` mode; in `Single` mode movement updates selection). `ArrowRight` expands a collapsed parent row or moves to its first child if already expanded. `ArrowLeft` collapses an expanded parent row or jumps to `ParentIndex`. `Enter` / `NumpadEnter` toggles expansion on parent rows; `Space` selects/toggles the current row; `Ctrl+A` / `Cmd+A` selects all visible rows in multi-select modes.
- **ARIA Semantics**: Root exposes `role="grid"`, `aria-rowcount`, `aria-colcount`, `aria-multiselectable`, and `aria-disabled`. Header buttons expose `role="columnheader"`, `part="column-header"`, `aria-colindex`, `data-sortable`, `data-sorted`, and `aria-sort`. Rows expose `role="row"`, `part="row"`, `aria-rowindex`, `aria-level` (`Level + 1`), `aria-selected`, `data-selected`, `data-current`, and `aria-expanded` (when `HasChildren`). Expander buttons emit `part="expander"`, `aria-expanded`, `data-expanded`, and `AriaLabel` (`"Expand"` / `"Collapse"`).

## Styling, Virtualization & NativeAOT

- **CSS Classes & Parts**: `.aw-treedatagrid`, `.aw-treedatagrid-header` (`part="header"`), `.aw-treedatagrid-column-header` (`part="column-header"`), `.aw-treedatagrid-sort-indicator`, `.aw-treedatagrid-row` (`part="row"`), `.aw-treedatagrid-cell` (`part="cell"`), `.aw-treedatagrid-expander` (`part="expander"`), plus leaf spacer `part="expander-spacer"`.
- **Fluent Tokens & Density**: Styled via `--aw-surface`, `--aw-control`, `--aw-control-hover`, `--aw-border`, `--aw-radius`, `--aw-text`, `--aw-text-muted`, `--aw-disabled-text`, `--aw-accent`, `--aw-focus`, `--aw-control-padding-x`, and `--aw-font-size`. High-contrast mode (`data-theme="high-contrast"`) outlines selected rows, and coarse pointers (`@media (pointer: coarse)`) enlarge `.aw-treedatagrid-expander` to `44px × 44px`.
- **Virtualization**: `TreeDataGrid` flattens only expanded branches into `Source.Rows` and feeds that count into `AwAUI.Controls.Primitives.Virtualizer` (the engine backed by `PrefixSumTree` for variable-height lists, running here in fixed-height `O(1)` `ItemSize = RowHeight` mode). `Auto` column widths sample up to 50 visible rows while accounting for `Level * 2` characters of indentation.
- **NativeAOT (`<PublishAot>true</PublishAot>`)**: Every data read, child lookup, comparison, and template runs through compiled generic delegates (`Func<T, ...>`, `IComparer<T>`) with zero reflection. Note that because `TreeDataGrid` lives in the shared `AwAUI.Controls.DataGrid` assembly (`<IsAotCompatible>false</IsAotCompatible>` due to `DataGrid`'s reflection binding), your `TreeDataGrid` code path itself requires no trimmer roots or dynamic property preservation.

## Common Pitfalls & Best Practices

> [!WARNING]
> **Constrain container height for virtualization**: Just like `DataGrid`, `TreeDataGrid` owns its internal `ScrollController`. Always give it an explicit height or flex constraint (`display: flex; flex-direction: column;` and `Style="flex:1;min-height:0;"`) so only viewport rows are mounted.

> [!WARNING]
> **Preserve object references for expanded state**: For reference types (`class`), `HierarchicalTreeDataGridSource<T>` tracks expanded nodes with `ReferenceEqualityComparer`. Rebuilding your tree with brand-new node instances resets expanded branches unless you keep stable instances or re-call `SetExpanded`.

> [!TIP]
> **Provide `HasChildrenSelector` for lazy or expensive child collections**: Passing `hasChildrenSelector` avoids forcing `childrenSelector` to enumerate or allocate child lists just to decide whether to show the `▸` expander chevron on collapsed rows.

## Related Controls

- [DataGrid (Virtualized Enterprise Grid)](datagrid.md)
- [DataGrid & TreeDataGrid Guide](../../fluent-datagrid.md)
- [ListBox & TreeView](listbox-treeview.md)
- [ItemsControl & ItemsRepeater](items-repeater.md)
- [DataTable (Shadcn)](../shadcn/data-table.md)
- [Lists, TreeView & Virtualized Collections](../../fluent-collections.md)
- [Fluent Desktop Controls Guide](../../fluent-controls.md)
- [NativeAOT Publishing](../../native-aot.md)
- [Avalonia Migration: DataGrid & Testing](../../migration/avalonia-datagrid-testing.md)

---
# TextBox & MaskedTextBox
Slug: `controls/fluent/textbox` | Section: `fluent-controls-ref` | Raw: `https://awaui.com/docs/controls/fluent/textbox.md`

# TextBox & MaskedTextBox

`AwAUI.Controls.TextBox` is a single-line or multiline Fluent desktop text editor with leading/trailing adornments and password masking. `AwAUI.Controls.MaskedTextBox` constrains single-line text through `MaskedTextProvider`. Both ship alongside `Label` and integrate directly with `Form` / `FormContext` validation.

## Visual Preview

![AwAUI Fluent TextBox & MaskedTextBox showcase: standard input, password field, adorned field, multiline TextBox, validation state, and MaskedTextBox](/images/controls/fluent/textbox.png)

## Overview & When to Use

- Use `TextBox` for free-form text: hostnames, search queries, passwords (`IsPassword="true"`), or multiline notes (`AcceptsReturn="true"`).
- Use `MaskedTextBox` for fixed-format strings: phone numbers, product keys, postal codes, or structured identifiers.
- Prefer [NumericUpDown & Slider](numeric-up-down.md) for numeric bounds/stepping, or [Shadcn Input](../shadcn/input.md) / [Shadcn Input OTP](../shadcn/input-otp.md) when building with the Shadcn stack.

## Complete `.awaui` Examples

### TextBox with `Label`, Adornments, Validation & Submit Handling

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<Form Context="_form" OnValid="Connect" class="flex flex-col gap-3 max-w-md">
    <Label Target="host-field">Server host</Label>
    <TextBox Id="host-field"
             Name="host"
             @bind-Text="_host"
             Watermark="api.awaui.com"
             Required="true"
             RequiredMessage="Host is required."
             InnerLeftContent="@(new TextBlock { Text = "https://", Class = "text-xs opacity-70" })"
             OnSubmit="@(_ => _form.Submit())" />

    <Label Target="password-field">Access token</Label>
    <TextBox Id="password-field"
             Name="password"
             @bind-Text="_password"
             IsPassword="true"
             Watermark="Enter secret token"
             Validators="_tokenValidators" />

    <Label Target="notes-field">Deployment notes</Label>
    <TextBox Id="notes-field"
             @bind-Text="_notes"
             AcceptsReturn="true"
             IsReadOnly="@_locked.Value"
             Watermark="Multi-line notes..." />

    <Button IsAccent="true" @onclick="@(() => _form.Submit())">Connect</Button>
</Form>

@code {
    readonly FormContext _form = new();
    readonly State<string?> _host = new("");
    readonly State<string?> _password = new("");
    readonly State<string?> _notes = new("");
    readonly State<bool> _locked = new(false);

    static readonly FormValidator[] _tokenValidators =
    [
        FormValidators.MinLength(12, "Token must be at least 12 characters."),
    ];

    void Connect(FormContext ctx) { /* Use ctx.GetValue("host") and _password.Value */ }
}
```

### MaskedTextBox with Phone & License Key Masks

```razor
@using System.Globalization
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<div class="flex flex-col gap-3 max-w-md">
    <Label Target="phone-field">Support phone</Label>
    <MaskedTextBox Id="phone-field"
                   Mask="(000) 000-0000"
                   @bind-Text="_phone"
                   Watermark="(___) ___-____"
                   PromptChar="_"
                   Culture="CultureInfo.InvariantCulture" />

    <Label Target="license-field">License key (auto-uppercased)</Label>
    <MaskedTextBox Id="license-field"
                   Mask=">AAAA-AAAA-AAAA-AAAA"
                   @bind-Text="_licenseKey"
                   PromptChar="•" />
</div>

@code {
    readonly State<string?> _phone = new("");
    readonly State<string?> _licenseKey = new("");
}
```

### Headless `MaskedTextProvider` & MVVM Binding in C#

`Text` and `TextChanged` on `MaskedTextBox` always carry the formatted value (including literals and `PromptChar`). To extract unformatted text or validate completion in a ViewModel, use `MaskedTextProvider` directly:

```csharp
using System.Globalization;
using AwAUI.Controls.Primitives;

var provider = new MaskedTextProvider("(000) 000-0000", CultureInfo.InvariantCulture);
provider.Set(_phone.Value);
if (provider.MaskCompleted)
{
    provider.IncludeLiterals = false;
    provider.IncludePrompt = false;
    string digitsOnly = provider.Text; // e.g. "5551234567"
}
```

## API Reference

### `TextBox` & `Label`

| Control | Property / Event | Type | Default | Description |
|---|---|---|---|---|
| `TextBox` | `Text` / `DefaultText` / `TextChanged` | `string?` / `string` / `Action<string>?` | `null` / `""` / `null` | Controlled or uncontrolled text pair; `@bind-Text` wires both |
| `TextBox` | `Watermark` | `string?` | `null` | Placeholder shown when empty |
| `TextBox` | `AcceptsReturn` | `bool` | `false` | Renders a multiline `TextArea` (`data-multiline="true"`) unless `IsPassword` is `true` |
| `TextBox` | `IsPassword` | `bool` | `false` | Masks input (`InputType = "password"`); always single-line |
| `TextBox` | `IsReadOnly` / `ReadOnly` | `bool` | `false` | Additive read-only flags (`IsReadOnly \|\| ReadOnly`) |
| `TextBox` | `IsEnabled` / `Disabled` | `bool` | `true` / `false` | Additive disabled flags (`!IsEnabled \|\| Disabled`) |
| `TextBox` | `IsInvalid` / `Invalid` | `bool` | `false` | Additive invalid flags combined with `FormContext` error state |
| `TextBox` | `InnerLeftContent` / `InnerRightContent` | `Node?` | `null` | Leading (`[part="leading"]`) and trailing (`[part="trailing"]`) adornments inside the box |
| `TextBox` | `OnSubmit` | `Action<SubmitEvent>?` | `null` | Invoked when `Enter` is pressed in single-line mode |
| `TextBox` | `Name`, `Required`, `RequiredMessage`, `Validators`, `AsyncValidators`, `ValidationMessage` | Form contract | — | Registers with nearest `FormContext` and renders `.aw-validation-message` |
| `Label` | `Target` | `string?` | `null` | Target control `Id` (`for` attribute); clicking focuses target (and activates checkboxes/radios/switches) |
| `Label` | `Children` | `NodeList?` | `null` | Label caption content |

### `MaskedTextBox`

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Mask` | `string?` | `null` | Mask pattern; empty/null accepts any single-line text |
| `Culture` | `CultureInfo` | `CultureInfo.CurrentCulture` | Expands culture-sensitive literals (`.`, `,`, `:`, `/`, `$`) |
| `Text` / `DefaultText` / `TextChanged` | `string?` / `string` / `Action<string>?` | `null` / `""` / `null` | Always carries the formatted value including literals and `PromptChar` |
| `PromptChar` | `char` | `'_'` | Placeholder for unfilled slots (must not be `'\0'` or a mask character) |
| `Watermark` | `string?` | `null` | Placeholder shown when empty |
| `IsReadOnly` / `ReadOnly` | `bool` | `false` | Additive read-only flags |
| `IsEnabled` / `Disabled` | `bool` | `true` / `false` | Additive disabled flags |
| `MaskFull` | `bool` (get-only) | — | `true` when every editable position (required + optional) is filled |
| `MaskCompleted` | `bool` (get-only) | — | `true` when every required editable position is filled |
| `SelectionStart` / `SelectionEnd` / `SelectionLength` / `CaretIndex` | `int` (get-only) | — | Live formatted selection and caret snapshot |
| `Name`, `Required`, `RequiredMessage`, `Validators`, `AsyncValidators`, `Invalid`, `ValidationMessage` | Form contract | — | Same `FormContext` validation contract as `TextBox` |

### Mask Placeholders (`MaskedTextProvider`)

| Token | Meaning |
|---|---|
| `0` / `9` / `#` | Required digit (`0`–`9`) / optional digit / optional digit |
| `L` / `?` | Required / optional ASCII letter (`a`–`z`, `A`–`Z`) |
| `A` / `a` | Required / optional ASCII letter or digit |
| `&` / `C` | Required / optional any non-control character |
| `>` / `<` / `\|` | Shift following letters to uppercase / lowercase (invariant); make the next single slot optional |
| `\` | Escapes the next character as a literal (takes precedence over culture literals) |
| `.`, `,`, `:`, `/`, `$` | Culture-sensitive literals expanded from `Culture.NumberFormat` and `Culture.DateTimeFormat` |

## Keyboard Navigation, Accessibility & Styling

### Keyboard & ARIA Behavior

- **`TextBox`**: `Enter` raises `OnSubmit` in single-line mode and inserts a newline when `AcceptsReturn="true"` (and `IsPassword="false"`). `Id`, `Ref`, `AriaLabel`, and unmatched `Attributes` are forwarded onto the focusable `[part="input"]` element, while `Class` and `Style` apply to the outer `.aw-textbox` container. Clipboard, selection, double-click, and IME composition events (`OnCopy`, `OnCut`, `OnPaste`, `OnSelectionChange`, `OnDoubleClick`, `OnCompositionStart`/`Update`/`End`) are exposed on intrinsic `Input`/`TextArea` (`ElementNode`) rather than as properties on `TextBox`.
- **`MaskedTextBox`**: Typing overwrites the selected formatted range and advances the caret to the next empty editable slot. `Backspace` clears the previous editable slot (skipping literals) and `Delete` clears the next. Emits `aria-valuetext` and `data-mask-complete="true"` when `MaskCompleted` is `true`.
- **`Label`**: Always pair inputs with `<Label Target="...">` (or `AriaLabel`) rather than relying solely on `Watermark`.

### Fluent CSS Classes & Tokens

| Selector / Part | Role | Fluent Tokens |
|---|---|---|
| `.aw-textbox`, `.aw-masked-textbox` | Outer border & `:focus-within` shell | `--aw-control`, `--aw-control-hover`, `--aw-control-edge`, `--aw-input-edge`, `--aw-focus`, `--aw-danger`, `--aw-radius` |
| `.aw-textbox > [part="input"]` | Inner editable text / `TextArea` | `--aw-control-height`, `--aw-textarea-height` (`80px`, compact `64px`), `--aw-control-padding-x`, `--aw-control-padding-y`, `--aw-text-muted` |
| `[part="leading"]`, `[part="trailing"]` | `InnerLeftContent` / `InnerRightContent` slots | `--aw-control-gap` |
| `[data-invalid="true"]`, `.aw-validation-message` | Error border and linked error message | `--aw-danger` |
| `[aria-disabled="true"]` | Disabled field styling | `--aw-disabled-surface`, `--aw-disabled-border`, `--aw-disabled-text` |

## Avalonia Migration Notes

- Avalonia's `TextBox.Text` + `TextChanged` map directly to `Text` + `TextChanged` (or `@bind-Text`). Multi-line editing uses `AcceptsReturn`; there is no separate `AcceptsTab` property.
- `PasswordChar` is replaced by the boolean `IsPassword`. Setting both `IsPassword="true"` and `AcceptsReturn="true"` stays single-line by design.
- `MaskedTextBox` uses the same Windows Forms / Avalonia `MaskedTextProvider` token grammar (`0`, `9`, `L`, `A`, `&`, `>`, `<`, `|`, `\`).

## Common Pitfalls & Best Practices

> [!WARNING]
> **Do not set `PromptChar` to a mask token character.** Choosing `'0'`, `'9'`, `'#'`, `'L'`, `'?'`, `'A'`, `'a'`, `'&'`, `'C'`, `'\\'`, `'<'`, `'>'`, `'|'`, or `'\0'` throws `ArgumentException` inside `MaskedTextProvider`. Stick to neutral characters such as `'_'`, `' '`, or `'•'`.

> [!TIP]
> **`Class` and `Style` target `.aw-textbox`, while `Id` and `@ref` target `[part="input"]`.** This lets `<Label Target="my-id">` focus the inner input directly while utility classes like `w-72` size the entire adorned shell.

## Related Controls

- [NumericUpDown & Slider](numeric-up-down.md)
- [ComboBox & AutoCompleteBox](combobox-autocomplete.md)
- [Inputs & Pickers Overview](inputs-pickers.md)
- [Shadcn Input](../shadcn/input.md)
- [Shadcn Textarea](../shadcn/textarea.md)
- [Shadcn Form Validation](../shadcn/form-validation.md)
- [Migrating from Avalonia](../../migrating-from-avalonia.md)
- [Fluent Desktop Controls Guide](../../fluent-controls.md)

---
# NumericUpDown & Slider
Slug: `controls/fluent/numeric-up-down` | Section: `fluent-controls-ref` | Raw: `https://awaui.com/docs/controls/fluent/numeric-up-down.md`

# NumericUpDown & Slider

`AwAUI.Controls.NumericUpDown` is a culture-aware numeric text editor with integrated increment/decrement spinner buttons for exact entry; `AwAUI.Controls.Slider` is a horizontal track-and-thumb control for rapid adjustments across a bounded range. Both integrate with `Form` / `FormContext` validation and expose controlled/uncontrolled state pairs.

## Visual Preview

![AwAUI Fluent NumericUpDown & Slider showcase: integer port spinner, formatted decimal spinner, and continuous horizontal sliders](/images/controls/fluent/numeric-up-down.png)

## Overview & When to Use

- Use `NumericUpDown` when exact numeric values or direct keyboard entry matter: ports, timeouts, worker counts, currency/decimal parameters.
- Use `Slider` for forgiving, visual adjustments along a known finite scale: volume, opacity, playback speed, zoom.
- Need a multi-thumb range slider or vertical orientation? Use [Shadcn Slider](../shadcn/slider.md). For patterned non-numeric strings, use [TextBox & MaskedTextBox](textbox.md).

## Complete `.awaui` Examples

### NumericUpDown with Ranges, Formatting & Validation

```razor
@using System.Globalization
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<Form Context="_form" class="flex flex-col gap-3 max-w-md">
    <Label Target="port-input">Listen port</Label>
    <NumericUpDown Id="port-input"
                   Name="port"
                   @bind-Value="_port"
                   Minimum="1024"
                   Maximum="65535"
                   Increment="1"
                   ClipValueToMinMax="true"
                   Watermark="1024–65535"
                   Required="true" />

    <Label Target="opacity-input">Layer opacity</Label>
    <NumericUpDown Id="opacity-input"
                   Name="opacity"
                   @bind-Value="_opacity"
                   Minimum="0"
                   Maximum="1"
                   Increment="0.05"
                   FormatString="0.00"
                   Culture="CultureInfo.InvariantCulture"
                   ClipValueToMinMax="true"
                   ShowButtonSpinner="true"
                   IncreaseButtonAriaLabel="Increase opacity"
                   DecreaseButtonAriaLabel="Decrease opacity" />

    <Button IsAccent="true" @onclick="@(() => _form.Submit())">Apply</Button>
</Form>

@code {
    readonly FormContext _form = new();
    readonly State<double?> _port = new(8080);
    readonly State<double?> _opacity = new(0.85);
}
```

### Slider with Dynamic `FormatValueText` & Uncontrolled Mode

```razor
@using AwAUI.Controls

<div class="flex flex-col gap-4 max-w-md">
    <div class="flex items-center justify-between">
        <TextBlock Text="Master volume" />
        <TextBlock Text="@($"{_volume.Value:0}%")" />
    </div>
    <Slider Minimum="0"
            Maximum="100"
            SmallChange="5"
            @bind-Value="_volume"
            AriaLabel="Master volume"
            FormatValueText="@(v => $"{v:0}% volume")" />

    <Slider Minimum="0.5"
            Maximum="2.0"
            SmallChange="0.1"
            DefaultValue="1.0"
            AriaLabel="Playback rate"
            FormatValueText="@(v => $"{v:0.0}x")" />
</div>

@code {
    readonly State<double?> _volume = new(40);
}
```

### Pure C# / MVVM Value Sync Example

```csharp
using AwAUI.Controls;
using AwAUI.UI;

Node BuildConcurrencyControl(State<double?> maxJobs) => new NumericUpDown
{
    Value = maxJobs.Value,
    ValueChanged = next => maxJobs.Value = next,
    Minimum = 1,
    Maximum = Environment.ProcessorCount * 2,
    Increment = 1,
    ClipValueToMinMax = true,
    FormatString = "N0",
};
```

## API Reference

### `NumericUpDown`

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Value` | `double?` | `null` | Controlled numeric value; `null` leaves state uncontrolled |
| `DefaultValue` | `double?` | `null` | Initial uncontrolled value (falls back to `0` when omitted) |
| `ValueChanged` | `Action<double?>?` | `null` | Reports value changes; supports `@bind-Value` |
| `Minimum` / `Maximum` | `double` | `double.NegativeInfinity` / `double.PositiveInfinity` | Inclusive numeric bounds |
| `Increment` | `double` | `1` | Step applied by spinner buttons and `ArrowUp` / `ArrowDown` |
| `FormatString` | `string?` | `null` | .NET standard or custom numeric format applied when not editing |
| `Culture` | `CultureInfo` | `CultureInfo.CurrentCulture` | Culture for formatting & parsing typed text (assigning `null` restores current culture; ARIA attributes stay invariant) |
| `ShowButtonSpinner` | `bool` | `true` | Shows integrated up/down spinner buttons (`[part="spinner"]`) |
| `ClipValueToMinMax` | `bool` | `false` | Clamps typed values into `[Minimum, Maximum]` (stepping always clamps) |
| `Watermark` | `string?` | `null` | Placeholder text when empty |
| `IncreaseButtonAriaLabel` / `DecreaseButtonAriaLabel` | `string?` | `"Increase"` / `"Decrease"` | Localized accessible names for `[part="up"]` and `[part="down"]` |
| `IsReadOnly` / `ReadOnly` | `bool` | `false` | Additive read-only flags |
| `IsEnabled` / `Disabled` | `bool` | `true` / `false` | Additive disabled flags |
| `Name`, `Required`, `RequiredMessage`, `Validators`, `AsyncValidators`, `Invalid`, `ValidationMessage` | Form contract | — | Registers with nearest `FormContext` and renders `.aw-validation-message` |

### `Slider`

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Value` | `double?` | `null` | Controlled numeric value; `null` uses internal state |
| `DefaultValue` | `double?` | `null` | Initial uncontrolled value (defaults to `Minimum`) |
| `ValueChanged` | `Action<double>?` | `null` | Reports committed `double` changes; supports `@bind-Value` |
| `Minimum` / `Maximum` | `double` | `0` / `100` | Finite track bounds (`Maximum >= Minimum`) |
| `SmallChange` | `double` | `1` | Positive finite step for arrow keys and pointer snapping (rounds decimal ticks cleanly) |
| `ValueText` | `string?` | `null` | Static `aria-valuetext` for assistive technology |
| `FormatValueText` | `Func<double, string?>?` | `null` | Dynamic `aria-valuetext` formatter (works in uncontrolled mode; takes precedence over `ValueText`) |
| `IsEnabled` / `Disabled` | `bool` | `true` / `false` | Additive disabled flags |
| `ReadOnly` | `bool` | `false` | Prevents interaction while keeping the slider focusable (`aria-readonly="true"`) |
| `Name`, `Required`, `RequiredMessage`, `Validators`, `AsyncValidators`, `Invalid`, `ValidationMessage` | Form contract | — | Registers with nearest `FormContext` and renders `.aw-validation-message` |

## Keyboard Navigation, Accessibility & Styling

### Keyboard & Pointer Interaction

- **`NumericUpDown`**:
  - `ArrowUp` / `ArrowDown` step by `±1 × Increment`; `PageUp` / `PageDown` step by `±10 × Increment`.
  - `Home` / `End` jump to `Minimum` / `Maximum` when finite.
  - `Enter` and `Tab` (or focus loss) commit typed text; invalid typed text reverts on commit.
  - The inner input carries `role="spinbutton"`, `inputmode="decimal"`, and invariant `aria-valuemin`/`aria-valuemax`/`aria-valuenow`. Spinner buttons use `tabindex="-1"` so the input remains the single tab stop.
- **`Slider`**:
  - `ArrowLeft` / `ArrowDown` decrement and `ArrowRight` / `ArrowUp` increment by `SmallChange`; `Home` / `End` jump to `Minimum` / `Maximum`. `Enter` and `Space` are suppressed so the underlying button does not trigger a click.
  - Dragging `[part="thumb"]` preserves the initial grab offset; clicking `[part="track"]` jumps immediately and captures the pointer.

### Fluent CSS Classes & Tokens

| Selector / Part | Role | Key Fluent Tokens |
|---|---|---|
| `.aw-numeric-updown`, `[part="container"]`, `[part="input"]` | Field shell & right-aligned (`text-align: end`) input | `--aw-control`, `--aw-control-edge`, `--aw-accent`, `--aw-control-height`, `--aw-control-padding-x`, `--aw-radius` |
| `.aw-numeric-updown-button`, `[part="spinner"]`, `[part="up"]`, `[part="down"]` | Integrated vertical spinner buttons (`44px` min target on coarse pointers) | `--aw-text`, `--aw-control-hover`, `--aw-disabled-text` |
| `.aw-slider`, `[part="track"]`, `[part="range"]`, `[part="thumb"]` | Horizontal slider root (`data-state="idle"\|"dragging"\|"disabled"`), rail, active fill, and thumb | `--aw-input-edge`, `--aw-accent`, `--aw-surface`, `--aw-focus`, `--aw-disabled-border`, `--aw-disabled-surface` |

## Avalonia Migration Notes

- Avalonia's `NumericUpDown.Value` (`decimal?`) is `double?` in AwAUI; `Increment`, `Minimum`, and `Maximum` are `double`.
- `NumericUpDown.Culture` replaces `NumberFormat` for parsing/formatting (`NumberStyles.Float | NumberStyles.AllowThousands`), while ARIA attributes remain `CultureInfo.InvariantCulture`.
- `Slider` does not expose `LargeChange`, `TickFrequency`, or `Orientation` on the Fluent control; single-axis keyboard stepping uses `SmallChange`. For vertical or multi-thumb range sliders, use [Shadcn Slider](../shadcn/slider.md).
- Spinner buttons are built directly into `NumericUpDown` when `ShowButtonSpinner="true"` rather than a separate `ButtonSpinner` control.

## Common Pitfalls & Best Practices

> [!WARNING]
> **`Slider` requires finite `Minimum`/`Maximum` and strictly positive `SmallChange`.** Passing `double.NaN`, `double.PositiveInfinity`, `Maximum < Minimum`, or `SmallChange <= 0` throws `ArgumentOutOfRangeException` inside `SliderScale`.

> [!TIP]
> **Prefer `FormatValueText` over `ValueText` for uncontrolled `Slider` instances.** `FormatValueText` formats the live internal value automatically without needing controlled state, and `SliderScale` rounds decimal increments (such as `SmallChange="0.1"`) cleanly to prevent `0.30000000000000004` drift.

## Related Controls

- [TextBox & MaskedTextBox](textbox.md)
- [ComboBox & AutoCompleteBox](combobox-autocomplete.md)
- [Inputs & Pickers Overview](inputs-pickers.md)
- [Shadcn Slider](../shadcn/slider.md)
- [Migrating from Avalonia](../../migrating-from-avalonia.md)
- [Fluent Desktop Controls Guide](../../fluent-controls.md)

---
# ComboBox & AutoCompleteBox
Slug: `controls/fluent/combobox-autocomplete` | Section: `fluent-controls-ref` | Raw: `https://awaui.com/docs/controls/fluent/combobox-autocomplete.md`

# ComboBox & AutoCompleteBox

`AwAUI.Controls.ComboBox` is a select-only single-selection dropdown with keyboard typeahead and `Form` validation integration. `AwAUI.Controls.AutoCompleteBox` is an editable text field paired with a suggestion popup that supports local predicate filtering and debounced asynchronous providers. Both inherit from `ItemsControl` and share its `ItemsSource`, `ItemTemplate`, `ItemsPanel`, and `Children` pipeline.

## Visual Preview

![AwAUI Fluent ComboBox and AutoCompleteBox desktop rendering showing a select dropdown trigger, open option list, and editable autocomplete field with filtered suggestions](/images/controls/fluent/combobox-autocomplete.png)

## Overview & When to Use

| Control | Interaction Model | Best Used For |
|---|---|---|
| `ComboBox` | Select-only trigger + `listbox` popup (becomes a swipeable bottom sheet on coarse-pointer touch devices) | Choosing one value from a fixed, known set: renderers, themes, cultures, or enum-backed form fields |
| `AutoCompleteBox` | Free-text `input` + suggestion `listbox` popup with optional toggle button | Search-first entry over large local datasets or remote APIs: symbols, hosts, cities, or user lookup |
| [ListBox & TreeView](listbox-treeview.md) | Inline visible list with single or multiple selection | Multi-select lists or scenarios where all choices should remain visible without opening a popup |
| [Shadcn Select](../shadcn/select.md) / [Shadcn Combobox](../shadcn/combobox.md) | Compositional string-value primitives (`SelectRoot`, `Popover` + `Command`) | Web-style Tailwind UIs where options are declared inline as markup slots rather than data-bound via `ItemsSource` |

Choose `ComboBox` when invalid/arbitrary text must not be entered and you want built-in `Form` field registration (`Name`, `Required`, `Validators`, `AsyncValidators`). Choose `AutoCompleteBox` when users type to narrow candidates or when suggestions arrive asynchronously via `ItemsSourceProvider`.

## Complete Examples

### Controlled ComboBox with custom objects, disabled options, and Form validation

```razor
@using AwAUI.Controls

<div class="flex flex-col gap-3 max-w-sm">
    <Label For="renderer-picker">Graphics Renderer</Label>
    <ComboBox Id="renderer-picker"
              Name="renderer"
              Required="true"
              RequiredMessage="Select a rendering backend."
              ItemsSource="@_renderers"
              SelectedIndex="@_selectedIndex.Value"
              SelectedIndexChanged="@(i => _selectedIndex.Value = i)"
              Placeholder="Choose a renderer..."
              ItemText="@(item => item is RendererOption r ? r.DisplayName : null)"
              IsItemEnabled="@(item => item is RendererOption { Available: true })"
              ItemTemplate="@(item => RenderOption((RendererOption)item!))" />

    <TextBlock Class="text-sm opacity-75">
        Active index: @_selectedIndex.Value (@(_renderers[_selectedIndex.Value].Id))
    </TextBlock>
</div>

@code {
    readonly State<int> _selectedIndex = new(0);

    static readonly RendererOption[] _renderers =
    {
        new("vello", "GPU (Vello)", true),
        new("skia", "GPU (Skia)", true),
        new("cpu", "Software Rasterizer", true),
        new("vulkan-exp", "Vulkan Experimental (Unavailable)", false),
    };

    static Node RenderOption(RendererOption option) => new Div
    {
        Class = "flex items-center justify-between gap-2 w-full",
        Children =
        [
            new Text(option.DisplayName),
            new Text(option.Available ? option.Id : "disabled") { Class = "text-xs opacity-60" },
        ],
    };

    sealed record RendererOption(string Id, string DisplayName, bool Available);
}
```

### AutoCompleteBox with local substring filter and async debounced provider

```razor
@using AwAUI.Controls

<div class="flex flex-col gap-4 max-w-md">
    <div class="flex flex-col gap-1">
        <Label For="city-search">Local Filter (Contains)</Label>
        <AutoCompleteBox Id="city-search"
                         @bind-Text="_city"
                         ItemsSource="@_cities"
                         Watermark="Type any part of a city..."
                         MinimumPrefixLength="1"
                         ItemFilter="@((item, text) => item?.ToString()?.Contains(text, StringComparison.OrdinalIgnoreCase) == true)" />
    </div>

    <div class="flex flex-col gap-1">
        <Label For="pkg-search">Async Remote Suggestions</Label>
        <AutoCompleteBox Id="pkg-search"
                         Ref="@_asyncBox"
                         @bind-Text="_packageQuery"
                         Watermark="Search NuGet packages (min 2 chars)..."
                         MinimumPrefixLength="2"
                         MaxDropDownHeight="260"
                         ItemsSourceProvider="SearchPackagesAsync"
                         ItemsSourceProviderDebounce="@TimeSpan.FromMilliseconds(250)"
                         ItemsSourceError="@(ex => _lastError.Value = ex.Message)" />

        @if (_lastError.Value is { Length: > 0 } err)
        {
            <TextBlock Class="text-xs text-red-600">Lookup failed: @err</TextBlock>
        }
    </div>
</div>

@code {
    readonly State<string> _city = new("");
    readonly State<string> _packageQuery = new("");
    readonly State<string?> _lastError = new(null);
    readonly Ref<Element> _asyncBox = new();

    static readonly string[] _cities =
    {
        "Seattle", "San Francisco", "Shanghai", "Shenzhen", "Singapore", "Stockholm",
    };

    async Task<IEnumerable<object?>?> SearchPackagesAsync(string prefix, CancellationToken ct)
    {
        _lastError.Value = null;
        await Task.Delay(120, ct); // Replace with HttpClient lookup using ct.
        string[] catalog = { "AwAUI", "AwAUI.Controls", "AwAUI.Themes.Fluent", "AwAUI.Icons", "AwAUI.Charts" };
        return catalog.Where(p => p.Contains(prefix, StringComparison.OrdinalIgnoreCase)).Cast<object?>();
    }
}
```

### Pure C# / MVVM construction

```csharp
using AwAUI.Controls;
using AwAUI.UI;

Node BuildLocaleCombo(State<int> localeIndex, IReadOnlyList<string> locales) => new ComboBox
{
    ItemsSource = locales,
    SelectedIndex = localeIndex.Value,
    SelectedIndexChanged = next => localeIndex.Value = next,
    Placeholder = "Select locale",
    AriaLabel = "Application locale",
};
```

## API Reference

### ComboBox Properties & Events

`ComboBox` inherits `ItemsSource`, `ItemTemplate`, `ItemsPanel`, and `Children` from `ItemsControl`, plus `Id`, `Class`, `Style`, `Ref`, `AriaLabel`, and `Attributes` from `Control`.

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `SelectedIndex` | `int?` | `null` | Controlled selected index (`-1` clears selection; `null` uses internal state). |
| `DefaultSelectedIndex` | `int` | `-1` | Initial uncontrolled selected index when `SelectedIndex` is `null`. |
| `SelectedIndexChanged` | `Action<int>?` | `null` | Fires when selection changes or is requested in controlled mode (`@bind-SelectedIndex`). |
| `CurrentSelectedIndex` | `int` | `-1` (read-only) | Effective currently selected index. |
| `SelectedItem` | `object?` | `null` (read-only) | Currently selected item from the resolved item source, or `null`. |
| `IsDropDownOpen` | `bool?` | `null` | Controlled popup open state (`null` uses internal state). |
| `DefaultDropDownOpen` | `bool` | `false` | Initial uncontrolled open state. |
| `DropDownOpenChanged` | `Action<bool>?` | `null` | Fires when the popup opens or closes. |
| `IsOpen` | `bool` | `false` (read-only) | Effective open state (always `false` when disabled). |
| `Placeholder` | `string?` | `null` | Text displayed in `[part="value"]` when `CurrentSelectedIndex < 0`. |
| `ItemText` | `Func<object?, string?>?` | `null` | Extracts trigger label and typeahead string for each item; falls back to node text or `ToString()`. |
| `IsItemEnabled` | `Func<object?, bool>?` | `null` | Returns `false` to skip and disable an individual option (`aria-disabled="true"`). |
| `IsEnabled` | `bool` | `true` | Enables or disables user interaction. |
| `Disabled` | `bool` | `false` | Additive disable flag (`!IsEnabled \|\| Disabled`). |
| `ReadOnly` | `bool` | `false` | Keeps the trigger focusable (`aria-readonly="true"`) while blocking popup opening and selection edits. |
| `Name` | `string?` | `null` | Registers the control with the nearest `FormContext`; field value is `SelectedItem`. |
| `Required` / `RequiredMessage` | `bool` / `string?` | `false` / `null` | Built-in required validation rule and custom error text. |
| `Validators` / `AsyncValidators` | `IReadOnlyList<FormValidator>?` / `IReadOnlyList<AsyncFormValidator>?` | `null` | Synchronous and asynchronous `Form` validation delegates receiving `SelectedItem`. |
| `Invalid` / `ValidationMessage` | `bool` / `string?` | `false` / `null` | Manual invalid state (`data-invalid`) and inline message outside a `Form`. |

### AutoCompleteBox Properties, Events & Methods

`AutoCompleteBox` also inherits `ItemsSource`, `ItemTemplate`, `ItemsPanel`, and `Children` from `ItemsControl`, plus `Control` base properties.

| Member | Type | Default | Description |
|---|---|---|---|
| `Text` / `DefaultText` | `string?` / `string?` | `null` / `null` (`""`) | Controlled text value (`@bind-Text`) or initial uncontrolled text. |
| `TextChanged` | `Action<string>?` | `null` | Reports text edits and suggestion commits. |
| `SelectedIndex` / `DefaultSelectedIndex` | `int?` / `int` | `null` / `-1` | Controlled or initial index within the full item source (`-1` when none). |
| `SelectedIndexChanged` | `Action<int>?` | `null` | Reports selection changes (`@bind-SelectedIndex`). |
| `SelectedItem` | `object?` | `null` (read-only) | Currently selected item in the active source, or `null`. |
| `IsDropDownOpen` / `DefaultDropDownOpen` | `bool?` / `bool` | `null` / `false` | Controlled or initial popup open state. |
| `IsDropDownOpenChanged` | `Action<bool>?` | `null` | Reports open-state changes (`@bind-IsDropDownOpen`). |
| `MinimumPrefixLength` | `int` | `0` | Minimum typed character count before suggestions open automatically (`0` opens even for empty text). |
| `ShowButton` | `bool` | `true` | Renders the trailing dropdown toggle button (`.aw-autocomplete-box-button`). |
| `Watermark` | `string?` | `null` | Placeholder text rendered on the inner text input. |
| `MaxDropDownHeight` | `double` | `320` | Maximum popup height in logical pixels. |
| `IsEnabled` / `IsReadOnly` | `bool` / `bool` | `true` / `false` | Disables the control or prevents text edits while allowing focus. |
| `ItemText` | `Func<object?, string?>?` | `null` | Text used for default prefix matching and written to `Text` on selection. |
| `ItemFilter` | `Func<object?, string, bool>?` | `null` | Custom local predicate `(item, text) => bool`. Defaults to case-insensitive `StartsWith`. Ignored when `ItemsSourceProvider` is set. |
| `IsItemEnabled` | `Func<object?, bool>?` | `null` | Excludes disabled items from the suggestion list in both local and async modes. |
| `ItemsSourceProvider` | `Func<string, CancellationToken, Task<IEnumerable<object?>?>>?` | `null` | Async suggestion loader; replaces static `ItemsSource`, cancels superseded tokens, and marshals results to the UI dispatcher. |
| `ItemsSourceProviderDebounce` | `TimeSpan` | `TimeSpan.Zero` | Wait period before invoking `ItemsSourceProvider` (uses `Root.Clock`). |
| `ItemsSourceError` | `Action<Exception>?` | `null` | Invoked on the UI thread when `ItemsSourceProvider` throws or cancels as the active request. |
| `IsBusy` / `Error` | `bool` / `Exception?` | `false` / `null` (read-only) | Provider pipeline state; `IsBusy` also toggles `aria-busy="true"` on input and popup. |
| `Refresh()` | `void` method | — | Clears cached query status and immediately re-runs `ItemsSourceProvider`, bypassing debounce. |

## Keyboard Navigation, Accessibility & Theme Styling

### Keyboard Shortcuts

| Key | `ComboBox` | `AutoCompleteBox` |
|---|---|---|
| `ArrowDown` / `ArrowUp` | Opens popup when closed; moves highlight skipping disabled items when open | `ArrowDown` opens popup when closed; moves highlight with wrap-around when open |
| `PageDown` / `PageUp` | Jumps highlight by 10 items (or opens popup with page intent) | Jumps highlight by 10 items |
| `Home` / `End` | Jumps to first / last enabled item | Moves text caret inside the input |
| `Alt+ArrowDown` / `Alt+ArrowUp` | Opens popup / commits highlight and closes | Toggles suggestion dropdown open or closed |
| `Enter` | Opens when closed; commits highlighted item and closes when open | Commits highlighted suggestion into `Text` and closes |
| `Space` | Opens or commits (unless mid-typeahead) | Inserts a space character into the input |
| `Tab` | Commits highlighted item, closes popup, and continues normal tab order | Closes popup **without** committing and moves focus normally |
| `Escape` | Dismisses popup without committing and restores focus to trigger | Dismisses popup without committing |
| Printable keys | Typeahead search against `ItemText` (opens popup if closed) | Edits `Text` and filters or triggers `ItemsSourceProvider` |

### Accessibility & CSS Parts / Fluent Tokens

- **ARIA roles**: `ComboBox` sets `role="combobox"`, `aria-haspopup="listbox"`, `aria-expanded`, `aria-controls`, and `aria-activedescendant` on `.aw-combobox`, with `role="listbox"` on `.aw-combobox-popup` and `role="option"` on `.aw-combobox-item`. `AutoCompleteBox` puts `role="combobox"`, `aria-autocomplete="list"`, `aria-busy`, `aria-controls`, and `aria-activedescendant` on `[part="input"]`, and `aria-busy` on `.aw-autocomplete-box-popup`.
- **CSS classes & parts**:
  - `ComboBox`: `.aw-combobox` (`part="trigger"`), `.aw-combobox-value` (`part="value"`), `.aw-combobox-indicator` (`part="indicator"`), `.aw-combobox-popup` (`part="popup"`), `.aw-combobox-item` (`part="item"`), plus touch-mode `.aw-combobox-sheet-overlay` (`part="overlay"`) and `.aw-combobox-sheet-handle` (`part="sheet-handle"`).
  - `AutoCompleteBox`: `.aw-autocomplete-box`, `[part="container"]`, `[part="input"]`, `.aw-autocomplete-box-button` (`part="toggle"`), `[part="indicator"]`, `.aw-autocomplete-box-popup` (`part="popup"`), `.aw-autocomplete-box-item` (`part="item"`).
- **Theme tokens**: Styled with `--aw-control`, `--aw-control-hover`, `--aw-control-edge`, `--aw-control-height`, `--aw-control-padding-x`, `--aw-control-padding-y`, `--aw-control-gap`, `--aw-border`, `--aw-radius`, `--aw-text`, `--aw-text-muted`, `--aw-accent`, `--aw-focus`, and `--aw-disabled-text`. Override `--aw-combobox-max-height` on a `ComboBox` popup to change its default `min(20rem, var(--aw-popper-available-height, 20rem))` cap.
- **Responsive & motion support**: Under `@media (pointer: coarse)`, `ComboBox` switches from a popper menu to a draggable bottom sheet and expands triggers/items to at least `44px`. Under `@media (prefers-reduced-motion: reduce)`, popup open/close animations are disabled.

### NativeAOT & Avalonia Migration Notes

- **NativeAOT safe**: Neither control uses reflection to read display properties. Always provide `ItemText` (and `ItemTemplate` when rendering structured rows) as typed delegates rather than string property paths (`DisplayMemberBinding`).
- **Avalonia differences**:
  - Avalonia's `ComboBox.SelectedItem` two-way binding maps to index-driven `SelectedIndex` + `SelectedIndexChanged`; inspect the chosen object via `SelectedItem`.
  - `AutoCompleteBox.FilterMode` is replaced by the `ItemFilter` delegate `(item, text) => bool`.
  - `AutoCompleteBox.AsyncPopulator` maps to `ItemsSourceProvider` with built-in `ItemsSourceProviderDebounce`, automatic cancellation of stale requests, and `IsBusy` / `Error` state.

## Common Pitfalls & Best Practices

> [!WARNING]
> **Watch the subtle property name differences between the two controls:** `ComboBox` exposes `DropDownOpenChanged` and `ReadOnly` (plus `Disabled` and `Placeholder`), whereas `AutoCompleteBox` exposes `IsDropDownOpenChanged`, `IsReadOnly`, and `Watermark`.

> [!WARNING]
> **`ItemFilter` is ignored when `ItemsSourceProvider` is set.** In async mode `AutoCompleteBox` assumes your provider already filtered results for the query string; only `IsItemEnabled` is applied locally to filter the returned sequence.

> [!TIP]
> **Always provide `ItemText` for custom `ItemTemplate` items.** Without `ItemText`, `ComboBox` falls back to `item.ToString()` for the trigger display and keyboard typeahead, and `AutoCompleteBox` writes `item.ToString()` into `Text` when a suggestion is selected.

> [!TIP]
> **Honor the `CancellationToken` in `ItemsSourceProvider`.** Pass `ct` directly into `HttpClient.GetAsync` or database calls and pair it with `ItemsSourceProviderDebounce` (for example `200–300ms`) so rapid keystrokes avoid redundant network traffic.

## Related Controls

- [TextBox & MaskedTextBox](textbox.md)
- [ListBox & TreeView](listbox-treeview.md)
- [Menus, Flyouts & Popup](menus-flyouts.md)
- [Inputs & Pickers Overview](inputs-pickers.md)
- [Shadcn Select](../shadcn/select.md)
- [Shadcn Combobox](../shadcn/combobox.md)
- [Fluent Desktop Controls Guide](../../fluent-controls.md)
- [Themes & Design Tokens](../../themes-tokens.md)
- [Migrating from Avalonia](../../migrating-from-avalonia.md)

---
# ColorPicker & ColorView
Slug: `controls/fluent/color-picker` | Section: `fluent-controls-ref` | Raw: `https://awaui.com/docs/controls/fluent/color-picker.md`

# ColorPicker & ColorView

`AwAUI.Controls.ColorView` is an inline HSV color editor combining a 2D saturation–value spectrum, live preview swatch, hue and optional alpha sliders, a live hex `TextBox`, and preset swatch buttons. `AwAUI.Controls.ColorPicker` wraps `ColorView` inside a `Popover` anchored to a compact swatch-and-hex trigger button. Both operate on the `AwAUI.Color` value type and share the public `AwAUI.Controls.ColorMath` conversion helpers.

## Visual Preview

![AwAUI Fluent ColorPicker and ColorView desktop rendering showing a swatch dropdown trigger, 2D saturation-value spectrum, hue and alpha sliders, hex field, and preset palette swatches](/images/controls/fluent/color-picker.png)

## Overview & When to Use

| Control | Layout Footprint | Best Used For |
|---|---|---|
| `ColorPicker` | Compact swatch + hex button that opens a `Popover` on demand | Settings panels, inspector rows, toolbars, and forms where color selection is occasional |
| `ColorView` | Always-visible `240px`-wide inline surface | Theme editors, vector/canvas tools, material inspectors, and dialogs dedicated to color authoring |
| `ColorMath` | Pure static helper class (`AwAUI.Controls.ColorMath`) | Converting between sRGB `AwAUI.Color`, HSVA tuples, and `#RRGGBB` / `#AARRGGBB` hex strings in ViewModels or custom UI |

If you only need a small set of discrete branded tokens with no custom hue picking, consider a [ComboBox](combobox-autocomplete.md) with custom swatch `ItemTemplate` rows instead of a full HSV editor.

## Complete Examples

### Controlled ColorPicker with Popover Placement and Alpha Support

```razor
@using AwAUI
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<div class="flex flex-col gap-3 max-w-sm">
    <div class="flex items-center gap-3">
        <Label For="accent-picker">Accent Color</Label>
        <ColorPicker Id="accent-picker"
                     AriaLabel="Accent color"
                     Color="@_accent.Value"
                     ColorChanged="@(c => _accent.Value = c)"
                     IsOpen="@_pickerOpen.Value"
                     IsOpenChanged="@(open => _pickerOpen.Value = open)"
                     IsAlphaEnabled="true"
                     IsHexInputVisible="true"
                     Placement="@Placement.BottomStart"
                     SideOffset="6" />
    </div>

    <TextBlock Class="text-xs opacity-75">
        Hex (AARRGGBB): @ColorMath.FormatHex(_accent.Value, includeAlpha: true)
    </TextBlock>
</div>

@code {
    readonly State<Color> _accent = new(Color.FromRgba(37, 99, 235, 220));
    readonly State<bool> _pickerOpen = new(false);
}
```

### Inline ColorView with Custom Brand Palette and Opaque Mode

```razor
@using AwAUI
@using AwAUI.Controls

<div class="flex flex-wrap items-start gap-6">
    <ColorView @bind-Color="_surface"
               AriaLabel="Surface tint"
               IsAlphaEnabled="false"
               IsHexInputVisible="true"
               PaletteColors="@_brandPalette" />

    <div class="flex flex-col gap-2">
        <TextBlock Class="font-semibold">Live Readout</TextBlock>
        <TextBlock Class="text-sm">Hex: @ColorMath.FormatHex(_surface.Value ?? Color.Black)</TextBlock>
        <TextBlock Class="text-sm">@FormatHsv(_surface.Value ?? Color.Black)</TextBlock>
        <Button OnClick="@(_ => _surface.Value = _brandPalette[1])">Reset to Primary</Button>
    </div>
</div>

@code {
    readonly State<Color?> _surface = new(Color.Parse("#2563eb"));

    static readonly Color[] _brandPalette =
    {
        Color.Parse("#0f172a"),
        Color.Parse("#2563eb"),
        Color.Parse("#0d9488"),
        Color.Parse("#16a34a"),
        Color.Parse("#d97706"),
        Color.Parse("#dc2626"),
        Color.Parse("#9333ea"),
        Color.Parse("#ec4899"),
    };

    static string FormatHsv(Color c)
    {
        var (h, s, v, _) = ColorMath.ColorToHsv(c);
        return $"HSV: {h:0}°, {s * 100:0}%, {v * 100:0}%";
    }
}
```

### Pure C# / Hiding Swatches & Using ColorMath

```csharp
using AwAUI;
using AwAUI.Controls;
using AwAUI.UI;

// Pass an empty array to hide the preset swatch strip completely (null uses the 12-color default palette).
Node BuildCompactColorView(State<Color> color) => new ColorView
{
    Color = color.Value,
    ColorChanged = next => color.Value = next,
    IsAlphaEnabled = false,
    PaletteColors = Array.Empty<Color>(),
};

// Pure HSV/Hex conversions in a ViewModel.
var (h, s, v, a) = ColorMath.ColorToHsv(Color.FromRgb(0, 95, 184));
Color lighter = ColorMath.HsvToColor(h, s * 0.8, Math.Min(1.0, v + 0.15), a);
bool ok = ColorMath.TryParseHex("#CC005FB8", allowAlpha: true, out Color parsed);
```

## API Reference

Both controls inherit `Id`, `Class`, `Style`, `Ref`, `AriaLabel`, and `Attributes` from `Control`.

### ColorView Properties & Events

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Color` | `Color?` | `null` | Controlled selected color (`@bind-Color`). When `null`, internal state is used. |
| `DefaultColor` | `Color` | `AwAUI.Color.Black` | Initial uncontrolled color. |
| `ColorChanged` | `Action<Color>?` | `null` | Fires whenever the color changes via spectrum, sliders, hex input, or swatches. |
| `IsAlphaEnabled` | `bool` | `true` | Shows the alpha slider (`0–100`), switches the hex input watermark/format to `#AARRGGBB`, and preserves alpha when picking swatches. When `false`, alpha is clamped to `1.0`. |
| `IsHexInputVisible` | `bool` | `true` | Shows or hides the `[part="hex-row"]` / `.aw-color-hex-input` `TextBox`. |
| `PaletteColors` | `IReadOnlyList<Color>?` | `null` | Preset swatch colors. `null` renders the built-in 12-color palette; an empty collection hides the swatch grid. |
| `IsEnabled` | `bool` | `true` | Enables or disables pointer and keyboard editing across all inner parts. |

### ColorPicker Properties & Events

`ColorPicker` forwards `Color`, `DefaultColor`, `ColorChanged`, `IsAlphaEnabled`, `IsHexInputVisible`, `PaletteColors`, and `IsEnabled` to its inner `ColorView` and adds popover controls:

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `IsOpen` | `bool?` | `null` | Controlled popover open state (`@bind-IsOpen`). |
| `DefaultIsOpen` | `bool` | `false` | Initial uncontrolled popover open state. |
| `IsOpenChanged` | `Action<bool>?` | `null` | Reports popup open/close transitions. |
| `Placement` | `Placement` | `Placement.BottomStart` | Anchor side and alignment (`Top`, `TopStart`, `TopEnd`, `Right`, `RightStart`, `RightEnd`, `Bottom`, `BottomStart`, `BottomEnd`, `Left`, `LeftStart`, `LeftEnd`, or `new Placement(Side, PopperAlign)`). |
| `SideOffset` | `float` | `4` | Distance in logical pixels between the trigger button and `.aw-color-picker-content` (collision padding is `8`). |

### ColorMath Static Helpers (`AwAUI.Controls.ColorMath`)

| Method | Signature | Behavior |
|---|---|---|
| `ColorToHsv` | `(double H, double S, double V, double A) ColorToHsv(Color color)` | Converts sRGB `Color` to HSVA (`H` in `[0, 360)`, `S`/`V`/`A` in `[0, 1]`). |
| `HsvToColor` | `Color HsvToColor(double h, double s, double v, double a = 1.0)` | Wraps hue into `[0, 360)`, clamps `S`/`V`/`A` to `[0, 1]`, and returns an sRGB `Color`. |
| `FormatHex` | `string FormatHex(Color color, bool includeAlpha = false)` | Formats uppercase `#RRGGBB`, or `#AARRGGBB` when `includeAlpha` is `true`. |
| `TryParseHex` | `bool TryParseHex(string? text, bool allowAlpha, out Color color)` | Parses `#RGB`, `#RRGGBB`, or (when `allowAlpha` is `true`) `#AARRGGBB`, with or without a leading `#`. |

## Keyboard Navigation, Accessibility & Theme Styling

### Keyboard Shortcuts & Editing Behavior

- **2D Spectrum (`[part="spectrum"]`)**: Focusable (`tabindex="0"`, `role="group"`, `aria-label="Color spectrum"`). `ArrowLeft`/`ArrowRight` adjust Saturation and `ArrowUp`/`ArrowDown` adjust Value in steps of `0.02` (`0.1` while holding `Shift`). Pointer dragging uses pointer capture so movement remains smooth outside the spectrum bounds.
- **Hue & Alpha Sliders**: Implemented with AwAUI `Slider` (`0..360` for Hue, `0..100` for Alpha, `SmallChange = 1`), supporting standard slider keyboard controls (`Arrow` keys, `Home`, `End`).
- **Live Hex Input**: Parses on every `TextChanged` via `ColorMath.TryParseHex`. Valid strings immediately update the color; invalid intermediate drafts mark the input `IsInvalid = true` without overwriting the last valid color. Dragging the spectrum or sliders clears any invalid draft.
- **Popover Dismissal (`ColorPicker`)**: Clicking outside or pressing `Escape` dismisses the `Popover` and returns focus to `.aw-color-picker-trigger`.

### CSS Classes, Parts & Fluent Tokens

- **`ColorView` anatomy**: Root `.aw-color-view` (`width: 240px`) containing `[part="spectrum"]`, `[part="spectrum-thumb"]`, `[part="controls"]`, `[part="preview"]`, `[part="sliders"]`, `.aw-color-hue-slider` (`part="hue-slider"`), `.aw-color-alpha-slider` (`part="alpha-slider"`), `[part="hex-row"]`, `.aw-color-hex-input` (`part="hex-input"`), `[part="swatches"]`, and `.aw-color-swatch` (`part="swatch"`, `data-color="#RRGGBB"`, `data-selected="true"`).
- **`ColorPicker` anatomy**: Root `.aw-color-picker`, trigger `.aw-button.aw-color-picker-trigger` (`part="trigger"`) containing `[part="swatch"]`, `[part="label"]`, and `[part="indicator"]`, plus popup `.aw-color-picker-content` (`part="content"`).
- **Theme tokens**: Uses `--aw-text`, `--aw-border`, `--aw-radius`, `--aw-focus`, `--aw-control-edge`, `--aw-content-padding`, and `--aw-surface`. `ColorView` also sets the local custom property `--aw-color-opaque` on `.aw-color-alpha-slider` so its track gradient transitions from `transparent` to the active RGB color.

### NativeAOT & Avalonia Migration Notes

- **NativeAOT safe**: Uses value types (`AwAUI.Color`, `Placement`) and static helpers (`ColorMath`) with no reflection or dynamic converters.
- **Avalonia migration**:
  - AwAUI keeps the same `ColorPicker` (dropdown) vs `ColorView` (inline) split as Avalonia.
  - Instead of Avalonia's `HsvColor` struct, AwAUI binds `AwAUI.Color` directly and exposes `ColorMath.ColorToHsv` / `ColorMath.HsvToColor`.
  - Granular tab/part toggles (`IsColorSpectrumVisible`, `IsColorComponentsVisible`, `IsColorModelVisible`) are not exposed; customize visibility via `IsAlphaEnabled`, `IsHexInputVisible`, and `PaletteColors` (`Array.Empty<Color>()` to hide swatches).
  - `Placement` uses AwAUI's Popper `Placement` (`Side` + `PopperAlign`) rather than Avalonia's `PlacementMode`.

## Common Pitfalls & Best Practices

> [!WARNING]
> **Watch the alpha hex byte order difference between `AwAUI.Color.Parse` and `ColorMath.TryParseHex`!** `AwAUI.Color.Parse("#RRGGBBAA")` uses CSS `#RRGGBBAA` order (and requires a leading `#`), whereas `ColorView`'s hex input and `ColorMath.FormatHex` / `ColorMath.TryParseHex` use XAML/Avalonia `#AARRGGBB` order when alpha is enabled.

> [!TIP]
> **Pass `Array.Empty<Color>()`—not `null`—to hide the swatch row.** Leaving `PaletteColors` as `null` activates the built-in 12-color default palette.

> [!TIP]
> **Always provide a descriptive `AriaLabel` or paired `<Label>`.** The `ColorPicker` trigger defaults to `"Color #RRGGBB"`, which announces the hex value but not which UI property (background, border, series stroke) the picker edits.

## Related Controls

- [NumericUpDown & Slider](numeric-up-down.md)
- [Calendar & Date/Time Pickers](date-time-pickers.md)
- [Menus, Flyouts & Popup](menus-flyouts.md)
- [ComboBox & AutoCompleteBox](combobox-autocomplete.md)
- [Inputs & Pickers Overview](inputs-pickers.md)
- [Fluent Desktop Controls Guide](../../fluent-controls.md)
- [Themes & Design Tokens](../../themes-tokens.md)
- [Migrating from Avalonia](../../migrating-from-avalonia.md)

---
# Calendar & Date/Time Pickers
Slug: `controls/fluent/date-time-pickers` | Section: `fluent-controls-ref` | Raw: `https://awaui.com/docs/controls/fluent/date-time-pickers.md`

# Calendar & Date/Time Pickers

`AwAUI.Controls` provides four temporal controls built on shared culture-aware primitives (`CalendarMath`, `DateText`, and `TimeMath`): the inline six-week `Calendar` month grid, the column-based `DatePicker`, the editable `CalendarDatePicker` with a calendar popup, and the discrete-column `TimePicker`.

## Visual Preview

![AwAUI Fluent Calendar, DatePicker, CalendarDatePicker, and TimePicker desktop rendering showing month grid selection, column pickers, formatted date field, and 12/24-hour time lists](/images/controls/fluent/date-time-pickers.png)

## Overview & When to Use

| Control | Visual Shape | Best Used For |
|---|---|---|
| `Calendar` | Always-visible 6×7 month grid (42 cells) with year/month navigation | Inline scheduling panels, booking dashboards, or multi-date and contiguous date-range selection |
| `DatePicker` | Independent scrollable Year / Month / Day `listbox` columns | Compact column-based date picking (birthdays, expiry month/year with `DayVisible="false"`) |
| `CalendarDatePicker` | Editable text field + button opening a `Popup` with `Calendar` | Forms where users want to either type a date string or pick from a calendar dropdown |
| `TimePicker` | Scrollable Hour / Minute / optional Second / optional AM-PM `listbox` columns | Discrete time-of-day entry (`TimeSpan`) with 12-hour or 24-hour clocks and configurable step increments |
| [Shadcn Calendar & DatePicker](../shadcn/calendar-datepicker.md) | Tailwind-styled compositional date components | Web-style layouts built on the Shadcn stack rather than the Fluent desktop control theme |

## Complete Examples

### Inline Calendar with Range and Multiple Selection Modes

```razor
@using AwAUI.Controls

<div class="flex flex-wrap gap-6">
    <div class="flex flex-col gap-2">
        <TextBlock Class="font-semibold">Booking Range</TextBlock>
        <Calendar SelectionMode="CalendarSelectionMode.Range"
                  IsRangeControlled="true"
                  RangeStart="@_rangeStart.Value"
                  RangeEnd="@_rangeEnd.Value"
                  RangeChanged="@(range => OnRangeChanged(range))"
                  DisplayDateStart="@DateTime.Today"
                  FirstDayOfWeek="DayOfWeek.Monday"
                  IsTodayHighlighted="true" />
        <TextBlock Class="text-xs opacity-75">@FormatRange()</TextBlock>
    </div>

    <div class="flex flex-col gap-2">
        <TextBlock Class="font-semibold">Multiple Dates</TextBlock>
        <Calendar SelectionMode="CalendarSelectionMode.Multiple"
                  IsSelectedDatesControlled="true"
                  SelectedDates="@_dates.Value"
                  SelectedDatesChanged="@(next => _dates.Value = next)" />
        <TextBlock Class="text-xs opacity-75">Selected: @_dates.Value.Count day(s)</TextBlock>
    </div>
</div>

@code {
    readonly State<DateTime?> _rangeStart = new(DateTime.Today);
    readonly State<DateTime?> _rangeEnd = new(DateTime.Today.AddDays(4));
    readonly State<IReadOnlyList<DateTime>> _dates = new(Array.Empty<DateTime>());

    void OnRangeChanged(CalendarRange? range)
    {
        if (range is null)
        {
            _rangeStart.Value = null;
            _rangeEnd.Value = null;
            return;
        }
        var ordered = range.Value.Order();
        _rangeStart.Value = ordered.Start;
        _rangeEnd.Value = ordered.End;
    }

    string FormatRange() => _rangeStart.Value is { } s
        ? new CalendarRange(s, _rangeEnd.Value).ToString()
        : "No range selected";
}
```

### DatePicker, CalendarDatePicker, and TimePicker in a Form Layout

```razor
@using System.Globalization
@using AwAUI.Controls

<div class="flex flex-col gap-4 max-w-md">
    <div class="flex flex-col gap-1">
        <Label>Card Expiry (Year &amp; Month Only)</Label>
        <DatePicker @bind-SelectedDate="_expiry"
                    MinYear="@DateTime.Today.Year"
                    MaxYear="@(DateTime.Today.Year + 15)"
                    DayVisible="false" />
    </div>

    <div class="flex flex-col gap-1">
        <Label>Release Date (Custom ISO Format)</Label>
        <CalendarDatePicker @bind-SelectedDate="_releaseDate"
                            Watermark="YYYY-MM-DD"
                            DateFormat="CalendarDatePickerFormat.Custom"
                            CustomDateFormatString="yyyy-MM-dd"
                            Culture="@CultureInfo.InvariantCulture"
                            DisplayDateStart="@DateTime.Today" />
    </div>

    <div class="flex flex-col gap-1">
        <Label>Daily Backup Window (12-Hour, 5-Min Step, Seconds)</Label>
        <TimePicker @bind-SelectedTime="_backupTime"
                    ClockIdentifier="@ClockIdentifiers.TwelveHourClock"
                    MinuteIncrement="5"
                    SecondIncrement="15"
                    ShowSeconds="true" />
    </div>
</div>

@code {
    readonly State<DateTime?> _expiry = new(new DateTime(DateTime.Today.Year + 2, 6, 1));
    readonly State<DateTime?> _releaseDate = new(DateTime.Today.AddDays(7));
    readonly State<TimeSpan?> _backupTime = new(new TimeSpan(22, 30, 0));
}
```

### Pure C# / Primitive Helpers

```csharp
using System.Globalization;
using AwAUI.Controls;
using AwAUI.Controls.Primitives;

// Snap an arbitrary timestamp to a 15-minute TimePicker boundary before binding.
TimeSpan normalized = TimeMath.SnapMinutes(DateTime.Now.TimeOfDay, increment: 15);
string label = TimeMath.Format(normalized, CultureInfo.InvariantCulture, ClockFormat.TwentyFourHour, showSeconds: false);

// Inspect the fixed 42-day grid for a given month in pure C# tests.
CalendarMonthLayout month = CalendarMath.LayoutMonth(new DateTime(2026, 12, 1), DayOfWeek.Monday);
```

## API Reference

All four controls inherit `Id`, `Class`, `Style`, `Ref`, `AriaLabel`, and `Attributes` from `Control`.

### Calendar Properties & Events

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `SelectionMode` | `CalendarSelectionMode` | `Single` | Controls click selection behavior: `Single`, `Multiple`, or `Range`. |
| `SelectedDate` / `DefaultSelectedDate` | `DateTime?` | `null` | Controlled or initial single-mode date. |
| `IsSelectedDateControlled` / `SelectedDateChanged` | `bool` / `Action<DateTime?>?` | `false` / `null` | Forces `null` to be treated as controlled empty selection; `@bind-SelectedDate` callback. |
| `SelectedDates` / `DefaultSelectedDates` | `IReadOnlyList<DateTime>?` | `null` | Controlled or initial multi-selection dates. |
| `IsSelectedDatesControlled` / `SelectedDatesChanged` | `bool` / `Action<IReadOnlyList<DateTime>>?` | `false` / `null` | Controlled-empty flag and callback delivering a newly sorted list. |
| `RangeStart` / `RangeEnd` | `DateTime?` | `null` | Controlled range endpoints (`RangeEnd` is `null` while selecting the second endpoint). |
| `DefaultRangeStart` / `DefaultRangeEnd` | `DateTime?` | `null` | Initial uncontrolled range endpoints. |
| `IsRangeControlled` / `RangeChanged` | `bool` / `Action<CalendarRange?>?` | `false` / `null` | Controlled-empty flag and range change callback. |
| `DisplayDate` / `DefaultDisplayDate` / `DisplayDateChanged` | `DateTime?` / `DateTime?` / `Action<DateTime>?` | `null` | Controlled or initial displayed month (falls back to selection or `DateTime.Today`). |
| `DisplayDateStart` / `DisplayDateEnd` | `DateTime?` | `null` | Inclusive earliest and latest selectable dates; outside days get `aria-disabled="true"`. |
| `MinYear` / `MaxYear` | `int` | `1900` / `2100` | Fallback year bounds applied when `DisplayDateStart`/`DisplayDateEnd` are absent. |
| `IsTodayHighlighted` | `bool` | `true` | Marks `DateTime.Today` with `data-today` and `aria-current="date"`. |
| `FirstDayOfWeek` | `DayOfWeek?` | `null` | Overrides `Culture.DateTimeFormat.FirstDayOfWeek`. |
| `Culture` | `CultureInfo` | `CultureInfo.CurrentCulture` | Formats month captions, weekday names, and day numbers (`null` restores `CurrentCulture`). |
| `IsEnabled` | `bool` | `true` | Enables or disables day activation and navigation buttons. |

### DatePicker Properties & Events

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `SelectedDate` / `DefaultSelectedDate` | `DateTime?` | `null` | Controlled or initial date (starts display at `DateTime.Today` when both are `null`). |
| `IsSelectedDateControlled` / `SelectedDateChanged` | `bool` / `Action<DateTime?>?` | `false` / `null` | Controlled-empty flag and `@bind-SelectedDate` callback. |
| `MinYear` / `MaxYear` | `int` | `1900` / `2100` | Inclusive year range (clamped to `1..9999`). |
| `YearVisible` / `MonthVisible` / `DayVisible` | `bool` | `true` | Shows or hides each individual column (rendered in Year → Month → Day order). |
| `Culture` | `CultureInfo` | `CultureInfo.CurrentCulture` | Provides localized month names and numeric formatting. |
| `IsEnabled` | `bool` | `true` | Enables or disables all columns (`data-disabled`). |

### CalendarDatePicker Properties & Events

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `SelectedDate` / `DefaultSelectedDate` / `IsSelectedDateControlled` / `SelectedDateChanged` | Same as `Calendar` | `null` / `false` | Single-date selection contract (`@bind-SelectedDate`). |
| `Text` / `DefaultText` / `TextChanged` | `string?` / `string?` / `Action<string>?` | `null` | Controlled text override, initial empty-state text, and live typing callback. |
| `IsDropDownOpen` / `DefaultIsDropDownOpen` / `DropDownOpenChanged` | `bool?` / `bool` / `Action<bool>?` | `null` / `false` / `null` | Controlled or initial calendar popup state. |
| `DateFormat` | `CalendarDatePickerFormat` | `Short` | `Short`, `Long`, or `Custom`. |
| `Format` | `string?` | `null` | Explicit format string; **takes precedence over `DateFormat` and `CustomDateFormatString`** when non-empty. |
| `CustomDateFormatString` | `string?` | `null` | Format pattern used when `DateFormat` is `CalendarDatePickerFormat.Custom` and `Format` is unset. |
| `Watermark` / `IsReadOnly` / `IsEnabled` | `string?` / `bool` / `bool` | `null` / `false` / `true` | Placeholder text, read-only input lock, and enabled state. |
| `DisplayDateStart` / `DisplayDateEnd` / `MinYear` / `MaxYear` / `FirstDayOfWeek` / `IsTodayHighlighted` / `Culture` | Same as `Calendar` | `1900` / `2100` / `true` | Forwarded directly to the dropdown `Calendar` and `DateText` parser/formatter. |

### TimePicker Properties & Events

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `SelectedTime` / `DefaultSelectedTime` | `TimeSpan?` | `null` | Controlled or initial time of day (normalized to `[00:00, 24:00)`; defaults display to `00:00`). |
| `IsSelectedTimeControlled` / `SelectedTimeChanged` | `bool` / `Action<TimeSpan?>?` | `false` / `null` | Controlled-empty flag and `@bind-SelectedTime` callback. |
| `ClockIdentifier` | `string` | `ClockIdentifiers.TwentyFourHourClock` | `"24HourClock"` (hours `0–23`) or `ClockIdentifiers.TwelveHourClock` (`"12HourClock"`, hours `1–12` + AM/PM column). |
| `MinuteIncrement` / `SecondIncrement` | `int` | `1` / `1` | Step intervals (`1..60`); the currently active minute/second is always injected even if off-step. |
| `ShowSeconds` | `bool` | `false` | Displays the `[part="second"]` column. |
| `Culture` | `CultureInfo` | `CultureInfo.CurrentCulture` | Formats numeric labels and localized `AMDesignator` / `PMDesignator`. |
| `IsEnabled` | `bool` | `true` | Enables or disables all time columns. |

### Supporting Enums, Structs & Constants

| Type | Namespace | Members |
|---|---|---|
| `CalendarSelectionMode` | `AwAUI.Controls` | `Single`, `Multiple`, `Range` |
| `CalendarRange` (`readonly struct`) | `AwAUI.Controls` | `Start`, `End`, `IsComplete`, `Order()`, `Contains(DateTime)`, `ToString()` |
| `CalendarDatePickerFormat` | `AwAUI.Controls` | `Short`, `Long`, `Custom` |
| `ClockIdentifiers` | `AwAUI.Controls` | `TwelveHourClock` (`"12HourClock"`), `TwentyFourHourClock` (`"24HourClock"`) |
| `ClockFormat` | `AwAUI.Controls.Primitives` | `TwelveHour`, `TwentyFourHour` (used by `TimeMath.Format` / `TimeMath.TryParse`) |

## Keyboard Navigation, Accessibility & Theme Styling

### Keyboard Shortcuts

- **`Calendar`** (single roving `tabindex="0"` inside `role="grid"`): `ArrowLeft`/`ArrowRight` (±1 day), `ArrowUp`/`ArrowDown` (±7 days), `Home`/`End` (week edges), `PageUp`/`PageDown` (±1 month), `Shift+PageUp`/`Shift+PageDown` (±1 year), and `Enter`/`Space` to select the focused day. Navigation automatically skips disabled dates and switches months when crossing boundaries.
- **`DatePicker` & `TimePicker`** (`role="listbox"` columns with `role="option"` buttons): `ArrowUp`/`ArrowDown` step within a column, `Home`/`End` jump to the first/last option, and `ArrowLeft`/`ArrowRight` shift focus to the neighboring column.
- **`CalendarDatePicker`**: `Alt+ArrowDown` opens the calendar popup, `Enter` (or blur) commits valid typed text or reverts invalid text to the last valid date, and `Escape` closes the popup (or cancels the current edit draft).

### CSS Classes, Parts & Fluent Tokens

- **`.aw-calendar`**: `[part="header"]`, `[part="caption"]` (`aria-live="polite"`), `[part="previous-year"]`, `[part="previous-month"]`, `[part="next-month"]`, `[part="next-year"]`, `[part="grid"]`, `[part="week"]`, `[part="weekday"]`, `[part="day"]` (`data-date`, `data-day`, `data-selected`, `data-today`, `data-outside`, `data-disabled`, `aria-current="date"`). Root sets `data-selection-mode="single"|"multiple"|"range"`.
- **`.aw-calendar-date-picker`**: `[part="field"]`, `[part="input"]` (sets `aria-invalid="true"` during invalid drafts), `[part="button"]`. When hosted in a `Popup`, Fluent removes duplicate border/padding via `.aw-popup[part="content"]:has(.aw-calendar)`.
- **`.aw-date-picker` & `.aw-time-picker`**: columns `[part="year"]`, `[part="month"]`, `[part="day"]`, `[part="hour"]`, `[part="minute"]`, `[part="second"]`, `[part="period"]`, options `[part="option"]` (`data-column`, `data-value`, `data-selected`). `TimePicker` also sets `data-clock="12"|"24"`.
- **Tokens & densities**: Styled via `--aw-surface`, `--aw-control`, `--aw-control-hover`, `--aw-control-edge`, `--aw-input-edge`, `--aw-border`, `--aw-radius`, `--aw-text`, `--aw-text-muted`, `--aw-accent`, `--aw-accent-text`, `--aw-accent-hover`, `--aw-focus`, `--aw-danger`, `--aw-disabled-surface`, and `--aw-disabled-text`. Under `:root[data-aw-fluent][data-aw-compact]`, calendar day cells shrink from `32px` to `26px` and column `max-height` drops from `220px` to `180px`. Under `@media (pointer: coarse)`, picker options and the `CalendarDatePicker` button expand to `44px`; high-contrast mode adds an explicit `1px solid var(--aw-border)` outline on selected items.

### NativeAOT & Avalonia Migration Notes

- All formatting and parsing use standard `CultureInfo` + `DateTime` / `TimeSpan` APIs with zero reflection, making all four controls fully NativeAOT-ready.
- Avalonia's single `Calendar.SelectedDates` collection is split into explicit per-mode state (`SelectedDate`, `SelectedDates`, `RangeStart`/`RangeEnd`) paired with `Is*Controlled` flags.
- `CalendarDatePicker.SelectedDateFormat` is named `DateFormat` in AwAUI; `CustomDateFormatString` keeps the same name, and `Format` offers a direct shorthand.
- `DisplayDateStart`/`DisplayDateEnd` clamp selectable dates without a `BlackoutDates` collection.

## Common Pitfalls & Best Practices

> [!WARNING]
> **Set `IsSelectedDateControlled` / `IsRangeControlled` / `IsSelectedTimeControlled` when your controlled state starts as `null`.** Otherwise a `null` value tells `ControllableState` to run in uncontrolled mode until a non-null value is passed.

> [!TIP]
> **Changing months in `DatePicker` automatically clamps shorter months.** Moving from March 31 to April safely clamps to April 30 via `CalendarMath.ClampDay`, so you do not need custom guard logic in `SelectedDateChanged`.

> [!TIP]
> **Keep `CalendarDatePicker.Format` unset when toggling `DateFormat`.** Because `Format` takes precedence over `DateFormat`, leaving a non-empty `Format` string will ignore `CalendarDatePickerFormat.Long` or `Short`.

## Related Controls

- [ColorPicker & ColorView](color-picker.md)
- [TextBox & MaskedTextBox](textbox.md)
- [NumericUpDown & Slider](numeric-up-down.md)
- [Menus, Flyouts & Popup](menus-flyouts.md)
- [Inputs & Pickers Overview](inputs-pickers.md)
- [Shadcn Calendar & DatePicker](../shadcn/calendar-datepicker.md)
- [Fluent Desktop Controls Guide](../../fluent-controls.md)
- [Themes & Design Tokens](../../themes-tokens.md)
- [Migrating from Avalonia](../../migrating-from-avalonia.md)

---
# ListBox & TreeView
Slug: `controls/fluent/listbox-treeview` | Section: `fluent-controls-ref` | Raw: `https://awaui.com/docs/controls/fluent/listbox-treeview.md`

# ListBox & TreeView

`AwAUI.Controls.ListBox` is a selectable flat list built on `ItemsControl` and `SelectionModel<T>`; `AwAUI.Controls.TreeView` renders hierarchical `TreeViewItem` snapshots with centralized expansion keys, async lazy child loading, item activation, and optional virtualization.

## Visual Preview

![AwAUI Fluent ListBox multi-selection and lazy-loading TreeView rendered in the desktop catalog](/images/controls/fluent/listbox-treeview.png)

## Overview & When to Use

| Control | Best For | Alternatives |
|---|---|---|
| `ListBox` | Single, multi-select, toggle, or always-selected flat option lists with a single roving Tab stop. | Use [ComboBox & AutoCompleteBox](combobox-autocomplete.md) for compact dropdown selection, or [ItemsControl & ItemsRepeater](items-repeater.md) when selection is not needed. |
| `TreeView` | Hierarchical explorers (files, project solutions, categories) with expand/collapse, async lazy loading, and activation. | Use [TreeDataGrid](treedatagrid.md) for multi-column hierarchical tables, or [DataGrid](datagrid.md) for flat tabular data. |
| `SelectionModel<T>` | Headless range-compressed selection state (O(1) memory for millions of items) shared with custom lists or MVVM view models. | Prefer `ListBox` directly unless you are building a custom selectable container. |

## `.awaui` & C# Examples

### Multi-select virtualized ListBox with observable collection

```razor
@using System.Collections.ObjectModel
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<div class="flex flex-col gap-2">
    <ListBox @ref="_listBox"
             ItemsSource="@_services"
             SelectionMode="SelectionMode.Multiple | SelectionMode.AlwaysSelected"
             DefaultSelectedIndex="0"
             IsVirtualized="true"
             ItemHeight="32"
             SelectionChanged="OnSelectionChanged"
             class="h-64" />
    <text>Selected: @_summary.Value</text>
</div>

@code {
    readonly ObservableCollection<string> _services =
    [
        "api-gateway", "auth-service", "job-scheduler", "worker-pool", "metrics-sink",
    ];
    readonly State<string> _summary = new("api-gateway");
    ListBox? _listBox;

    void OnSelectionChanged(SelectionModelSelectionChangedEventArgs<object?> args)
    {
        var selected = _listBox?.SelectedItems.OfType<string>() ?? Array.Empty<string>();
        _summary.Value = string.Join(", ", selected);
    }
}
```

### Lazy-loading virtualized TreeView with custom template and refresh

```razor
@using AwAUI.Controls

<div class="flex flex-col gap-2">
    <div class="flex gap-2">
        <Button OnClick="_ => _tree?.RefreshChildren()">Reload expanded folders</Button>
        <text>Selected key: @(_selectedKey.Value ?? "(none)")</text>
    </div>

    <TreeView @ref="_tree"
              Items="@_roots"
              ItemTemplate="RenderNode"
              LoadChildren="LoadChildrenAsync"
              ChildLoadFailed="@((item, ex) => _error.Value = $"{item.Header}: {ex.Message}")"
              SelectedKey="@_selectedKey.Value"
              IsSelectionControlled="true"
              SelectedKeyChanged="k => _selectedKey.Value = k"
              ExpandedKeys="@_expanded.Value"
              ExpandedKeysChanged="keys => _expanded.Value = keys"
              ItemActivated="OpenItem"
              IsVirtualized="true"
              ItemHeight="32"
              AriaLabel="Workspace explorer"
              class="h-80" />
</div>

@code {
    readonly State<object?> _selectedKey = new((object?)"src");
    readonly State<IReadOnlyCollection<object>> _expanded = new(Array.Empty<object>());
    readonly State<string?> _error = new();
    TreeView? _tree;

    static readonly IReadOnlyList<TreeViewItem> _roots =
    [
        new("src", "src", Children: null),
        new("docs", "docs", Children: null),
        new("README.md", "README.md", Children: null, HasChildren: false),
    ];

    static Node RenderNode(TreeViewItem item) =>
        new Div { Children = [new Text(item.HasChildren == false ? $"📄 {item.Header}" : $"📁 {item.Header}")] };

    static async Task<IReadOnlyList<TreeViewItem>> LoadChildrenAsync(TreeViewItem parent)
    {
        await Task.Delay(80);
        return parent.Key switch
        {
            "src" => [new("src/controls", "Controls", HasChildren: false), new("src/themes", "Themes", HasChildren: false)],
            "docs" => [new("docs/fluent", "Fluent", HasChildren: false)],
            _ => Array.Empty<TreeViewItem>(),
        };
    }

    void OpenItem(TreeViewItem item) { /* Invoked on Enter or synthetic activation. */ }
}
```

### Driving `SelectionModel<T>` directly in C#

`ListBox` builds on `AwAUI.Controls.Primitives.SelectionModel<T>`, which stores selected indexes as sorted disjoint `IndexRange` segments and automatically tracks `INotifyCollectionChanged` mutations (`Add`, `Remove`, `Replace`, `Move`, `Reset`):

```csharp
using System.Collections.ObjectModel;
using AwAUI.Controls.Primitives;

var items = new ObservableCollection<string> { "Alpha", "Beta", "Gamma", "Delta" };
var selection = new SelectionModel<string>(items) { SingleSelect = false };

selection.SelectionChanged += (_, e) =>
    Console.WriteLine($"Added: {e.SelectedItems.Count}, Removed: {e.DeselectedItems.Count}");

using (selection.BatchUpdate())
{
    selection.SelectRange(0, 2); // Selects Alpha..Gamma in one SelectionChanged event
    selection.Deselect(1);       // Removes Beta
}

items.Move(0, 3); // Selection follows moved items (unlike Reset)
```

## API Reference

### ListBox

Inherits `ItemsControl` (`ItemsSource`, `ItemTemplate`, `ItemsPanel`, `Children`, `IsVirtualized`, `ItemHeight`, `EstimatedItemHeight`, `Overscan`) and `Control`.

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `SelectedIndex` | `int?` | `null` | Controlled primary index (`-1` clears); `null` uses uncontrolled state. Forces single-select when non-null. |
| `DefaultSelectedIndex` | `int` | `-1` | Initial primary index when `SelectedIndex` is `null`. |
| `SelectedIndexChanged` | `Action<int>?` | `null` | Fired when the primary index changes or is requested in controlled mode. |
| `SelectionChanged` | `Action<SelectionModelSelectionChangedEventArgs<object?>>?` | `null` | Detailed selection delta (`SelectedIndexes`, `DeselectedIndexes`, `SelectedItems`, `DeselectedItems`) in uncontrolled mode. |
| `SelectionMode` | `SelectionMode` | `SelectionMode.Single` | `[Flags]` enum controlling selection gestures. |
| `IsEnabled` | `bool` | `true` | Disables pointer and keyboard interaction and sets `aria-disabled="true"`. |
| `CurrentSelectedIndex` | `int` | read-only | Current primary selected index (`-1` if none). |
| `SelectedItem` | `object?` | read-only | Current primary selected item (`null` if none). |
| `SelectedIndexes` | `IReadOnlyList<int>` | read-only | Ascending snapshot of all selected indexes. |
| `SelectedItems` | `IReadOnlyList<object?>` | read-only | Snapshot array of all selected items. |

#### `SelectionMode` Flags Enum (`AwAUI.Controls.Primitives`)

| Value | Bit | Behavior |
|---|---|---|
| `Single` | `0` | Single-item selection (default). |
| `Multiple` | `1` | Enables `Shift` range selection, `Ctrl/Cmd` toggle, and `Ctrl/Cmd+A` select-all. |
| `Toggle` | `2` | Plain click or `Space` toggles an item's selection without holding a modifier key. |
| `AlwaysSelected` | `4` | Keeps at least one item selected whenever the list is non-empty; prevents deselecting the last item. |

### TreeView & `TreeViewItem`

`TreeViewItem` record signature:
`TreeViewItem(object Key, string Header, IReadOnlyList<TreeViewItem>? Children = null, bool IsEnabled = true, bool? HasChildren = null)`

| Property / Event / Method | Type | Default | Description |
|---|---|---|---|
| `Items` | `IReadOnlyList<TreeViewItem>?` | `null` | Root tree snapshot; replace when structure changes. Every `Key` must be non-null and unique. |
| `ItemTemplate` | `Func<TreeViewItem, Node>?` | `null` | Custom non-interactive row label content (`Header` remains the accessible name). |
| `LoadChildren` | `Func<TreeViewItem, Task<IReadOnlyList<TreeViewItem>>>?` | `null` | Async lazy loader invoked when expanding an item whose `Children` is `null` and `HasChildren != false`. |
| `ChildLoadFailed` | `Action<TreeViewItem, Exception>?` | `null` | Called after a failed `LoadChildren` collapses the item (retried on next expand). |
| `IsEnabled` | `bool` | `true` | Disables the entire tree when `false`. |
| `SelectedKey` | `object?` | `null` | Controlled selection key (use `IsSelectionControlled="true"` to control an empty `null` selection). |
| `IsSelectionControlled` | `bool` | `false` | Forces controlled mode even when `SelectedKey` is `null`. |
| `DefaultSelectedKey` | `object?` | `null` | Initial key in uncontrolled mode. |
| `SelectedKeyChanged` | `Action<object?>?` | `null` | Fired when selection changes or is requested. |
| `CurrentSelectedKey` / `SelectedItem` | `object?` / `TreeViewItem?` | read-only | Current selection key and matching item (still resolves collapsed descendants). |
| `ExpandedKeys` / `DefaultExpandedKeys` / `ExpandedKeysChanged` | `IReadOnlyCollection<object>?` / `Action<...>?` | `null` | Controlled/uncontrolled set of expanded node keys. |
| `ItemActivated` | `Action<TreeViewItem>?` | `null` | Fired on `Enter` or synthetic click activation of an enabled item, even if already selected. |
| `IsVirtualized` | `bool` | `false` | Mounts only visible + overscan rows; flattens rows with `(Level - 1) * 18px` indentation. |
| `ItemHeight` / `EstimatedItemHeight` | `double?` / `double` | `32` / `32` | Fixed row height or `null` for variable-height post-layout measurement. |
| `Overscan` | `int` | `2` | Extra rows mounted outside each viewport edge. |
| `RefreshChildren(object? key = null)` | method | — | Clears cached lazy children for one key (or all keys when `null`) and reloads expanded branches. |

## Keyboard Navigation, Accessibility & Theme Tokens

- **`ListBox` Keyboard & Pointer Gestures** (powered by `RovingFocus` and `SelectionGestures`):
  - Single Tab stop (`tabindex="0"` on active item, `-1` on others).
  - `ArrowUp`/`ArrowDown`, `Home`, `End`, `PageUp`/`PageDown`: move focus and select (scrolling off-screen rows into view when virtualized).
  - `Shift + Navigation` / `Shift + Click`: select range from `AnchorIndex` (`Multiple` mode).
  - `Ctrl/Cmd + Arrow`: move focus without changing selection; `Ctrl/Cmd + Space` or `Ctrl/Cmd + Click`: toggle item; `Ctrl/Cmd + A`: select all (`Multiple` mode).
  - `Space` / `Enter`: select focused item; right-click selects an unselected row without clearing an existing multi-selection (ready for context menus).
- **`TreeView` Keyboard & Accessibility**:
  - `ArrowUp`/`ArrowDown`, `Home`, `End`: move focus without changing selection, skipping disabled items.
  - `ArrowRight`: expand a collapsed branch, or move focus into its first enabled child when already open.
  - `ArrowLeft`: collapse an expanded branch, or move focus to its parent when collapsed/leaf.
  - `Space`: select focused item; `Enter`: select and invoke `ItemActivated`.
  - Disabling a parent cascades `IsEnabled = false` to its entire subtree; collapsing a branch containing focus restores focus to the nearest visible enabled ancestor.
  - Rows expose `Role.TreeItem`, `aria-level`, `aria-posinset`, `aria-setsize`, `aria-selected`, `aria-expanded`, and `aria-busy`/`data-loading="true"` while lazy loading.
- **CSS Classes, Parts & Fluent Tokens** (`fluent.css`):
  - `.aw-listbox`, `.aw-listbox-item` (`[part="item"]`, `data-state="selected"|"unselected"`), and `.aw-tree-view` (`[part="item"]`, `[part="row"]`, `[part="indicator"]`, `[part="label"]`, `[part="group"]`, `[part="extent"]`).
  - Styled via `--aw-control`, `--aw-control-hover`, `--aw-border`, `--aw-radius`, `--aw-accent`, `--aw-focus`, `--aw-disabled-text`, `--aw-control-height`, and `--aw-control-padding-x`. Under `@media (pointer: coarse)`, row `min-height` expands to `44px` for touch ergonomics.

## Common Pitfalls & Best Practices

> [!WARNING]
> Setting a non-null `SelectedIndex` on `ListBox` puts it in controlled single-index mode, which automatically masks out `SelectionMode.Multiple`. When you need multi-selection, leave `SelectedIndex` unset (`null`), use `DefaultSelectedIndex` if needed, and observe `SelectionChanged` or `SelectedIndexes`/`SelectedItems`.

> [!TIP]
> When using `TreeView.LoadChildren`, set `HasChildren: false` on known leaf records (like files) so no misleading expand chevron is shown before clicking. Both `ListBox` and `TreeView` require a constrained CSS `height` or `max-height` (e.g., `class="h-80"`) when `IsVirtualized="true"`.

- **Avalonia Migration Notes**: Avalonia's `HierarchicalDataTemplate` and per-item two-way `IsExpanded` bindings simplify to immutable `TreeViewItem` records, an optional `ItemTemplate` delegate, and a centralized `ExpandedKeys` collection. Unlike Avalonia's `SelectionModel` (which treats `Move` as remove + insert), AwAUI's `SelectionModel<T>` preserves selection across `NotifyCollectionChangedAction.Move`.

## Related Controls

- [ItemsControl & ItemsRepeater](items-repeater.md)
- [ComboBox & AutoCompleteBox](combobox-autocomplete.md)
- [DataGrid Control Reference](datagrid.md)
- [TreeDataGrid Control Reference](treedatagrid.md)
- [Virtualizer Primitive](../primitives/virtualizer.md)
- [Lists, TreeView & Virtualized Collections](../../fluent-collections.md)
- [Themes & Design Tokens](../../themes-tokens.md)

---
# ItemsControl & ItemsRepeater
Slug: `controls/fluent/items-repeater` | Section: `fluent-controls-ref` | Raw: `https://awaui.com/docs/controls/fluent/items-repeater.md`

# ItemsControl & ItemsRepeater

`AwAUI.Controls.ItemsControl` is the general-purpose item collection presenter (and the base class of `ListBox`, `ComboBox`, and `AutoCompleteBox`); `AwAUI.Controls.ItemsRepeater` is a dedicated, always-virtualized, index-addressed repeater built for massive lists and multi-lane grids with zero offscreen enumeration.

## Visual Preview

![AwAUI Fluent ItemsRepeater virtualized 10,000-row stream and 4-column grid with lanes and gaps rendered in the desktop catalog](/images/controls/fluent/items-repeater.png)

## Overview & When to Use

| Control | Best For | Alternatives |
|---|---|---|
| `ItemsControl` | Plain repeating regions, static `Children`, custom `ItemsPanel` wrappers (`StackPanel`, `WrapPanel`), or optional single-lane virtualization on any `IEnumerable`. | Use `ItemsRepeater` for multi-lane grids, external `ScrollController`, or very large `IList` sources. |
| `ItemsRepeater` | High-throughput scrolling lists and grids (`10,000+` items) with `IList` O(1) indexing, `Lanes`, `RowGap`/`ColumnGap`, `ItemKey` reuse, and external `ScrollController`. | Need built-in single/multi selection or keyboard roving focus? Use [ListBox & TreeView](listbox-treeview.md) or [DataGrid](datagrid.md). |
| `Virtualizer` / `ItemCollection<TKey>` | Building custom headless virtualized surfaces (with `StickyIndices` or `VirtualizerRecyclingMode.ReuseElements`) or ordered keyboard/typeahead item registries. | Prefer `ItemsRepeater` for standard lists and grids. |

## `.awaui` & C# Examples

### ItemsControl with `ObservableCollection<T>` and custom `ItemsPanel`

```razor
@using System.Collections.ObjectModel
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<div class="flex flex-col gap-3">
    <div class="flex gap-2">
        <Button OnClick="_ => AddMetric()">Add metric</Button>
        <Button OnClick="_ => RotateFirst()">Rotate first to end</Button>
    </div>

    <ItemsControl ItemsSource="@_metrics"
                  ItemTemplate="@(item => RenderMetric((NodeMetric)item!))"
                  ItemsPanel="@(children => new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = children })" />
</div>

@code {
    readonly ObservableCollection<NodeMetric> _metrics =
    [
        new("api", 42), new("gateway", 7), new("worker", 128),
    ];

    void AddMetric() => _metrics.Add(new($"node-{_metrics.Count + 1}", Random.Shared.Next(1, 99)));
    void RotateFirst() { if (_metrics.Count > 1) _metrics.Move(0, _metrics.Count - 1); }

    static Node RenderMetric(NodeMetric m) =>
        new Border { Children = [new Text($"{m.Name}: {m.Pending} pending")] };

    sealed record NodeMetric(string Name, int Pending);
}
```

### Virtualized ItemsRepeater grid with `ScrollController` and `ItemKey`

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives
@using AwAUI.UI

<div class="flex flex-col gap-2">
    <div class="flex gap-2">
        <Button OnClick="_ => _scroll.JumpTo(AwAUI.Point.Zero)">Top</Button>
        <Button OnClick="_ => _ = _scroll.ScrollTo(0, 60 * 500)">Smooth to #2,000</Button>
        <Button OnClick="_ => _scroll.JumpTo(_scroll.MaxOffset)">Bottom</Button>
    </div>

    <ItemsRepeater ItemsSource="@_tiles"
                   ItemTemplate="@(item => RenderTile((Tile)item!))"
                   ItemKey="@(item => ((Tile)item!).Id)"
                   ScrollController="@_scroll"
                   Orientation="Orientation.Vertical"
                   ItemHeight="52"
                   Lanes="4"
                   RowGap="8"
                   ColumnGap="8"
                   Overscan="3"
                   Style="height: 320px;" />
</div>

@code {
    readonly ScrollController _scroll = new();
    static readonly Tile[] _tiles = Enumerable.Range(1, 10_000)
        .Select(i => new Tile(i, $"Tile #{i:D5}"))
        .ToArray();

    static Node RenderTile(Tile tile) =>
        new Div { Class = "p-2", Children = [new Text(tile.Title)] };

    sealed record Tile(int Id, string Title);
}
```

### Zero-allocation virtual `IList` and `VirtualizerScrolling` in C#

Because `ItemsRepeater` indexes `IList` directly without copying or enumerating offscreen rows, you can back millions of records with a lightweight virtual `IList` (or drive `Virtualizer` + `VirtualizerScrolling` directly in custom components):

```csharp
using AwAUI.Controls.Primitives;
using AwAUI.UI;

var virtualizer = new Virtualizer(count: 100_000, new VirtualizerOptions
{
    ItemSize = 32,          // O(1) math, zero per-item size array allocation
    Overscan = 2,
    Lanes = 1,
    Gap = 4,
    RecyclingMode = VirtualizerRecyclingMode.ReuseElements,
});

var scroll = new ScrollController();
await VirtualizerScrolling.ScrollToIndex(virtualizer, scroll, index: 5_000, ScrollAlignment.Center);
```

## API Reference

### ItemsControl

Inherits `Control` (`Id`, `Class`, `Style`, `Ref`, `AriaLabel`, `Attributes`). Non-sealed base class of `ListBox`, `ComboBox`, and `AutoCompleteBox`.

| Property | Type | Default | Description |
|---|---|---|---|
| `ItemsSource` | `IEnumerable?` | `null` | Data sequence; `INotifyCollectionChanged` sources apply incremental `Add`, `Remove`, `Replace`, `Move`, and `Reset` updates on the UI thread. |
| `ItemTemplate` | `Func<object?, Node>?` | `null` | Renders each item; defaults to passing `Node` through or wrapping other values in `AwAUI.UI.Text`. |
| `ItemsPanel` | `Func<NodeList, Node>?` | `null` | Wraps rendered items in a custom layout container (ignored while `IsVirtualized` is `true`). |
| `Children` | `NodeList?` | `null` | Static child nodes rendered when `ItemsSource` is `null`. |
| `IsVirtualized` | `bool` | `false` | Mounts only rows inside and near the viewport; requires a constrained CSS height (vertical) or width (horizontal). |
| `ItemHeight` | `double?` | `32` | Fixed logical row height when virtualized vertically, or `null` for post-layout variable-height measurement. |
| `EstimatedItemHeight` | `double` | `32` | Initial height guess for unmeasured rows in variable-height mode. |
| `ItemWidth` | `double?` | `32` | Fixed logical item width when virtualized horizontally, or `null` for variable-width measurement. |
| `EstimatedItemWidth` | `double` | `32` | Initial width guess for unmeasured items in horizontal variable-width mode. |
| `Orientation` | `Orientation` | `Orientation.Vertical` | Main virtualization axis (`Vertical` or `Horizontal` from `AwAUI.Controls.Primitives`). |
| `Overscan` | `int` | `2` | Extra realized items mounted beyond each viewport edge. |

### ItemsRepeater

Inherits `Control`. Always virtualized (`Role.List` container, `Role.ListItem` items).

| Property | Type | Default | Description |
|---|---|---|---|
| `ItemsSource` | `IList?` | `null` | Index-addressed data source (read only for realized indexes; subscribes to `INotifyCollectionChanged` if implemented). |
| `ItemTemplate` | `Func<object?, Node>?` | `null` | Builds the content node for each realized item; defaults to `Node.From(value)`. |
| `ItemKey` | `Func<object?, object>?` | `null` | Stable identity key across collection changes; defaults to boxed row index (`Node.BoxKey(index)`). |
| `ItemHeight` / `EstimatedItemHeight` | `double?` / `double` | `32` / `32` | Fixed vertical row height or `null` for variable-height measurement. |
| `ItemWidth` / `EstimatedItemWidth` | `double?` / `double` | `32` / `32` | Fixed horizontal item width or `null` for variable-width measurement. |
| `Orientation` | `Orientation` | `Orientation.Vertical` | Main scroll axis (`Vertical` stacks rows; `Horizontal` stacks columns with RTL-aware `inset-inline-start`). |
| `Overscan` | `int` | `2` | Extra rows/columns realized outside each viewport edge. |
| `Lanes` | `int` | `1` | Parallel cross-axis columns (vertical) or rows (horizontal); values `< 1` clamp to `1`. Index `i` maps to row `i / Lanes`, lane `i % Lanes`. |
| `RowGap` | `double` | `0` | Vertical spacing in logical pixels (between rows in vertical mode; between lanes in horizontal mode). |
| `ColumnGap` | `double` | `0` | Horizontal spacing in logical pixels (between columns when `Lanes > 1` vertically; between items horizontally). |
| `ScrollController` | `ScrollController?` | `null` | External `AwAUI.UI.ScrollController` (`JumpTo`, `ScrollTo`, `Offset`, `MaxOffset`, `Scrolled`, `ScrollEnd`, `ReactiveOffsetX`/`Y`). |

### Virtualization Primitives Summary (`AwAUI.Controls.Primitives`)

| Type | Role | Key Members |
|---|---|---|
| `Virtualizer` | Pure layout/range engine (fixed O(1) or variable-size Fenwick tree O(log n)) | `GetVirtualItems()`, `GetRange()`, `Measure(index, size)`, `GetOffsetForIndex(index, alignment)`, `TotalSize`, `InsertItems`/`RemoveItems`/`MoveItems` |
| `VirtualizerOptions` | Configuration passed to `Virtualizer` | `ItemSize`, `EstimatedItemSize`, `EstimateSize`, `Overscan`, `Lanes`, `Gap`, `Horizontal`, `StickyIndices`, `MaxRenderedItems` (`10_000`), `AdjustScrollOnMeasure` (`true`), `RecyclingMode` |
| `VirtualizerRecyclingMode` | Slot recycling enum | `Default` (key by index), `ReuseElements` (fixed-size slot pool avoiding mount/unmount churn) |
| `ItemCollection<TKey>` | Ordered headless item registry for composite controls | `Register`, `Unregister`, `Reorder`, `Sort`, `FindNextMatch` (typeahead) |

## Keyboard, Accessibility, Performance & Theme Tokens

- **Accessibility Semantics**:
  - `ItemsRepeater` renders `Role.List` with `TabIndex = 0` (so keyboard users can focus and scroll the container with arrow/page keys) and wraps each realized item in `Role.ListItem` with `aria-posinset` and `aria-setsize`.
  - Virtualized `ItemsControl` sets `data-index`, `aria-posinset`, and `aria-setsize` on `[part="item"]`.
  - Neither control manages selection; keep interactive controls inside `ItemTemplate` properly labelled and focusable.
- **Scroll-Frame Optimization & NativeAOT**:
  - In fixed-size mode (`ItemHeight != null` vertically, `ItemWidth != null` horizontally), `ItemsRepeater` skips `Ref<Element>` measurement tracking and reuses unchanged realized `Div` nodes across scroll frames without re-invoking `ItemTemplate`.
  - In variable-size mode (`ItemHeight = null`), `Virtualizer` uses a `PrefixSumTree` (Fenwick tree) for O(log n) measurement updates and enables `AdjustScrollOnMeasure` scroll anchoring so measuring an item above the viewport never jumps visible content.
  - Both controls are 100% reflection-free and NativeAOT-ready.
- **CSS Classes, Parts & Fluent Tokens** (`fluent.css`):
  - `.aw-items-control`, `.aw-items-repeater` (`isolation: isolate`), `[part="extent"]`, `[part="item"]`.
  - `.aw-items-repeater` uses `--aw-border`, `--aw-radius`, `--aw-text`, `--aw-control`, `--aw-focus`, and `--aw-control-padding-x`.

## Common Pitfalls & Best Practices

> [!WARNING]
> When neither `Class` nor `Style` is passed to `ItemsRepeater`, it applies a safety fallback of `max-height: 240px` (vertical) or `max-width: 240px` (horizontal). As soon as you add **any** `Class` or `Style`, that fallback is removed—always supply an explicit constrained height (vertical) or width (horizontal), or virtualization will expand unboundedly.

> [!TIP]
> Prefer fixed `ItemHeight`/`ItemWidth` whenever row sizes are uniform: fixed mode executes in O(1) with zero per-item measurement allocations and unlocks `ItemsRepeater`'s scroll-frame node reuse cache. Raise `INotifyCollectionChanged` mutations strictly on the UI thread, and provide a stable `ItemKey` whenever items can be inserted, moved, or removed.

- **Avalonia Migration Notes**: Avalonia's `ItemsPanel` template part maps to the `ItemsPanel` function delegate on `ItemsControl`. There is no separate `VirtualizingStackPanel` to configure—set `IsVirtualized="true"` on `ItemsControl` or use `ItemsRepeater` directly with `Orientation`, `Lanes`, `RowGap`, and `ColumnGap` instead of Avalonia's `StackLayout`/`UniformGridLayout`.

## Related Controls

- [ListBox & TreeView](listbox-treeview.md)
- [ComboBox & AutoCompleteBox](combobox-autocomplete.md)
- [DataGrid Control Reference](datagrid.md)
- [Panels (Classic Desktop Layout)](panels.md)
- [Virtualizer Primitive](../primitives/virtualizer.md)
- [Lists, TreeView & Virtualized Collections](../../fluent-collections.md)
- [Fluent Desktop Controls Guide](../../fluent-controls.md)
- [Themes & Design Tokens](../../themes-tokens.md)

---
# SplitView, TabControl & TabStrip
Slug: `controls/fluent/splitview-tabcontrol` | Section: `fluent-controls-ref` | Raw: `https://awaui.com/docs/controls/fluent/splitview-tabcontrol.md`

# SplitView, TabControl & TabStrip

`AwAUI.Controls.SplitView` implements the classic Fluent navigation shell with an inline or overlaid side pane; `TabControl` renders a single active panel from declarative `TabItem` records; `TabStrip` renders the standalone tab header list when your application owns the panels separately.

## Visual Preview

![AwAUI Fluent SplitView, TabControl, and TabStrip showing a CompactOverlay navigation rail, horizontal TabControl panels, and standalone TabStrip](/images/controls/fluent/splitview-tabcontrol.png)

## Overview & When to Use

| Control | Purpose | When to Choose an Alternative |
|---|---|---|
| `SplitView` | App shell with collapsible left/right navigation pane (`Inline`, `Overlay`, `CompactInline`, `CompactOverlay`) | Use [Shadcn Sidebar](../shadcn/sidebar.md) for Tailwind-styled SaaS sidebars, or `GridSplitter` in [Panels](panels.md) when the user needs drag-to-resize panes |
| `TabControl` | Self-contained tabbed view where each `TabItem` carries its own `Header` and `Node? Content` | Use [Shadcn Tabs](../shadcn/tabs.md) in Shadcn stacks, or `TabStrip` when tabs sit in a window title bar or drive a shared filtered list |
| `TabStrip` | Decoupled `role="tablist"` header strip whose panels you mount yourself | Pair with `TransitioningContentControl` or `Carousel` (see [Navigation, Menus & Feedback](navigation-menus.md)) for animated view switches |

For command menus and anchored popups, see [Menu, ContextMenu, MenuFlyout & Popup](menus-flyouts.md).

## `.awaui` & C# Examples

### SplitView App Shell with Built-in Trigger & Compact Rail

```razor
@using AwAUI.Controls

<SplitView Class="h-96 w-full"
           DisplayMode="SplitViewDisplayMode.CompactOverlay"
           PanePlacement="SplitViewPanePlacement.Left"
           OpenPaneLength="260"
           CompactPaneLength="48"
           @bind-IsPaneOpen="_navOpen"
           Trigger="☰ Navigation"
           TriggerAriaLabel="Toggle primary navigation"
           PaneAriaLabel="Primary navigation"
           IsLightDismissEnabled="true">
    <Pane>
        <StackPanel Spacing="4">
            <text class="font-semibold">Workspace</text>
            <Button OnClick="@(_ => SelectSection("Dashboard"))">Dashboard</Button>
            <Button OnClick="@(_ => SelectSection("Telemetry"))">Telemetry</Button>
            <Button OnClick="@(_ => SelectSection("Settings"))">Settings</Button>
        </StackPanel>
    </Pane>
    <CompactPane>
        <StackPanel Spacing="6" Class="items-center">
            <text>🏠</text>
            <text>📊</text>
            <text>⚙</text>
        </StackPanel>
    </CompactPane>
    <div class="p-4">
        <text class="font-semibold">Active section: @_section.Value</text>
    </div>
</SplitView>

@code {
    readonly State<bool> _navOpen = new(false);
    readonly State<string> _section = new("Dashboard");

    void SelectSection(string name)
    {
        _section.Value = name;
        _navOpen.Value = false;
    }
}
```

### TabControl with Declarative `TabItem` Records & Orientation

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<TabControl Items="@_tabs"
            @bind-SelectedIndex="_selectedTab"
            Orientation="Orientation.Horizontal"
            TabListLabel="Project settings" />

@code {
    readonly State<int> _selectedTab = new(0);

    static readonly IReadOnlyList<TabItem> _tabs =
    [
        new TabItem("General", new Div { Children = [new Text("Project name, SDK target, and output path.")] }, Key: "general"),
        new TabItem("Security", new Div { Children = [new Text("Signing keys and NativeAOT trimming policy.")] }, Key: "security"),
        new TabItem("Legacy", null, IsEnabled: false, Key: "legacy"),
    ];
}
```

### TabStrip Driving an Application-Owned Panel (with ARIA Wiring)

Use `TabStripItem.Id` and `ControlsId` to wire each tab header to your own `role="tabpanel"` region, optionally wrapped in `TransitioningContentControl` for animated transitions:

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<StackPanel Spacing="8">
    <TabStrip Items="@_filters"
              @bind-SelectedIndex="_filterIndex"
              Orientation="Orientation.Horizontal"
              AriaLabel="Diagnostic severity filter" />

    <div Id="@($"filter-panel-{_filterIndex.Value}")"
         role="tabpanel"
         aria-labelledby="@($"filter-tab-{_filterIndex.Value}")"
         class="p-3 border rounded">
        <TransitioningContentControl ContentKey="@_filterIndex.Value">
            <text>Showing @_filters[_filterIndex.Value].Header diagnostics.</text>
        </TransitioningContentControl>
    </div>
</StackPanel>

@code {
    readonly State<int> _filterIndex = new(0);

    static readonly IReadOnlyList<TabStripItem> _filters =
    [
        new TabStripItem("All", Key: "all") { Id = "filter-tab-0", ControlsId = "filter-panel-0" },
        new TabStripItem("Errors", Key: "errors") { Id = "filter-tab-1", ControlsId = "filter-panel-1" },
        new TabStripItem("Warnings", Key: "warnings") { Id = "filter-tab-2", ControlsId = "filter-panel-2" },
    ];
}
```

## API Reference

### SplitView

`SplitView` inherits `ContentControl` (`Content`, `ContentTemplate`, `Children` populate `[part="content"]`).

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `DisplayMode` | `SplitViewDisplayMode` | `Inline` | How the expanded pane and collapsed rail occupy width |
| `PanePlacement` | `SplitViewPanePlacement` | `Left` | Physical edge (`Left` or `Right`) where the pane appears |
| `OpenPaneLength` | `double` | `320` | Expanded pane width in logical pixels (must be `> 0`) |
| `CompactPaneLength` | `double` | `48` | Collapsed rail width in logical pixels (`>= 0`, capped at `OpenPaneLength`) |
| `Pane` | `NodeList?` | `null` | Content mounted while `IsPaneOpen` is `true` |
| `CompactPane` | `NodeList?` | `null` | Content mounted while closed in `CompactInline` / `CompactOverlay` modes |
| `PaneAriaLabel` | `string?` | `null` | Accessible name of `[part="pane"]` (`role="group"`) |
| `Trigger` | `object?` | `null` | Optional text or non-interactive content for the built-in toggle button above `[part="body"]` |
| `TriggerAriaLabel` | `string?` | `null` | Accessible name override for the built-in trigger button |
| `IsPaneOpen` | `bool?` | `null` | Controlled open state (`null` uses internal state) |
| `DefaultIsPaneOpen` | `bool` | `false` | Initial open state when uncontrolled |
| `IsPaneOpenChanged` | `Action<bool>?` | `null` | Fires on toggle or light dismiss; supports `@bind-IsPaneOpen` |
| `IsLightDismissEnabled` | `bool` | `true` | Closes overlay panes on outside primary pointer press or keyboard focus leaving the pane |

### TabControl

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Items` | `IReadOnlyList<TabItem>?` | `null` | Declarative tabs; each `TabItem(string Header, Node? Content, bool IsEnabled = true, object? Key = null)` |
| `SelectedIndex` | `int?` | `null` | Controlled active tab index (`null` uses internal state) |
| `DefaultSelectedIndex` | `int` | `0` | Initial active tab index when uncontrolled |
| `SelectedIndexChanged` | `Action<int>?` | `null` | Fires when selection changes; supports `@bind-SelectedIndex` |
| `Orientation` | `Orientation` | `Horizontal` | `Horizontal` (tabs above panel) or `Vertical` (tabs beside panel) |
| `TabListLabel` | `string?` | `null` | Accessible name for `role="tablist"` (falls back to `Control.AriaLabel`) |

### TabStrip

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Items` | `IReadOnlyList<TabStripItem>?` | `null` | Declarative headers; `TabStripItem(string Header, bool IsEnabled = true, object? Key = null)` with optional `Id` and `ControlsId` |
| `SelectedIndex` | `int?` | `null` | Controlled active tab index (`null` uses internal state) |
| `DefaultSelectedIndex` | `int` | `0` | Initial active tab index when uncontrolled |
| `SelectedIndexChanged` | `Action<int>?` | `null` | Fires when selection changes; supports `@bind-SelectedIndex` |
| `Orientation` | `Orientation` | `Horizontal` | `Horizontal` or `Vertical` tab header flow |

### Enums & Records

- **`SplitViewDisplayMode`** (`AwAUI.Controls`): `Inline`, `Overlay`, `CompactInline`, `CompactOverlay`
- **`SplitViewPanePlacement`** (`AwAUI.Controls`): `Left`, `Right`
- **`Orientation`** (`AwAUI.Controls.Primitives`): `Horizontal`, `Vertical`
- **`TabItem`**: `public sealed record TabItem(string Header, Node? Content, bool IsEnabled = true, object? Key = null)`
- **`TabStripItem`**: `public sealed record TabStripItem(string Header, bool IsEnabled = true, object? Key = null)` + init properties `Id` (`string?`) and `ControlsId` (`string?`)

## Keyboard Navigation, Accessibility & Fluent Styling

- **Tabs roving focus**: Both `TabControl` and `TabStrip` use `RovingFocus` with `Loop = true` and automatic RTL direction detection (`dir="rtl"`). `ArrowLeft`/`ArrowRight` (horizontal) or `ArrowUp`/`ArrowDown` (vertical), plus `Home`/`End`/`PageUp`/`PageDown`, move focus and immediately activate the next enabled tab; disabled tabs are skipped.
- **Invalid/disabled index recovery**: If `SelectedIndex` points out of range or to a disabled tab, the active tab falls back to the first enabled item automatically.
- **SplitView overlay focus**: Overlay panes are **non-modal** (focus is never trapped). Opening an overlay pane moves focus to the first tabbable descendant (or the pane itself) after layout; closing restores focus to the previous element, the built-in `Trigger`, or `[part="content"]`. Light dismiss uses [DismissableLayer](../primitives/dismissable-layer.md) and ignores portalled popups owned by descendants inside the pane.
- **Fluent CSS classes, parts & tokens** (`fluent.css`):
  - `.aw-split-view`: parts `[part="trigger"]`, `[part="body"]`, `[part="pane"]`, `[part="pane-track"]`, `[part="content"]`; state attributes `data-state="open"|"closed"`, `data-display-mode`, `data-pane-placement="left"|"right"`, and `[part="pane"][data-overlay="true"]`. Uses `--aw-control-gap`, `--aw-border`, `--aw-radius`, `--aw-surface`, `--aw-bg`, `--aw-text`, `--aw-content-padding`.
  - `.aw-tab-control` & `.aw-tab-strip`: parts `[part="tab-list"]`, `[part="tab"]`, `[part="tab-panel"]`; attribute `data-orientation="horizontal"|"vertical"`. Selected tabs highlight with `--aw-accent`, panels frame with `--aw-border` and `--aw-content-padding`, and `:focus-visible` uses `--aw-focus`.

## Common Pitfalls & Best Practices

> [!WARNING]
> **`SplitView`'s `Pane` and `CompactPane` have separate lifetimes.** When toggling between expanded and compact states, the inactive slot is completely unmounted—along with any local component state or `Portal` overlays it owns. Store persistent navigation state in the parent component or a `State<T>`.

> [!WARNING]
> **Give `SplitView` (or its main content) an explicit height when using `Overlay` or `CompactOverlay`.** The overlay pane is positioned `absolute; top: 0; bottom: 0` inside `[part="body"]`. If the main content is shorter than the overlay pane, set a height on `SplitView` (e.g., `Class="h-full"` or `h-96`).

> [!TIP]
> **Migrating from Avalonia:** `SplitView.IsPaneOpen` maps directly to `@bind-IsPaneOpen`; Avalonia's `TabControl` + `DataTemplates` becomes declarative `TabItem` records carrying `Node` content directly (no reflection or template lookup, 100% NativeAOT-safe). AwAUI `SplitView` ships with no built-in slide motion—add CSS transitions on `[part="pane"]` if desired.

## Related Controls

- [Navigation, Menus & Feedback Overview](navigation-menus.md)
- [Menu, ContextMenu, MenuFlyout & Popup](menus-flyouts.md)
- [Panels (Classic Desktop Layout)](panels.md)
- [Fluent Desktop Controls Guide](../../fluent-controls.md)
- [Shadcn Sidebar](../shadcn/sidebar.md) & [Shadcn Tabs](../shadcn/tabs.md)
- [DismissableLayer Primitive](../primitives/dismissable-layer.md)

---
# Menu, ContextMenu, MenuFlyout & Popup
Slug: `controls/fluent/menus-flyouts` | Section: `fluent-controls-ref` | Raw: `https://awaui.com/docs/controls/fluent/menus-flyouts.md`

# Menu, ContextMenu, MenuFlyout & Popup

`AwAUI.Controls` covers the complete desktop menu and anchored overlay stack: the horizontal `Menu` bar with nested `MenuItem` submenus, the right-click/long-press `ContextMenu`, the trigger-backed `MenuFlyout` action list, and the low-level `Popup` positioning surface powered by `PopperEngine`, `FocusScope`, and `DismissableLayer`.

## Visual Preview

![AwAUI Fluent Menu bar with nested submenus, ContextMenu, MenuFlyout action list, and anchored Popup surface](/images/controls/fluent/menus-flyouts.png)

## Overview & When to Use

| Control | Trigger Mechanism | Supports Submenus | Best For |
|---|---|---|---|
| `Menu` + `MenuItem` | Top horizontal `role="menubar"` | Yes (multi-level, RTL-aware) | Classic desktop window menu bars (File / Edit / View / Help) |
| `ContextMenu` + `MenuItem` | Right-click, `Ctrl+Left-click`, touch long press, `ContextMenu` key, `Shift+F10` | Yes (multi-level) | Contextual commands on canvas nodes, list rows, or cards |
| `MenuFlyout` + `MenuFlyoutItem` | Built-in trigger button (`Trigger`) | No (flat action list) | Toolbar dropdown actions and compact command lists |
| `Popup` | Caller-managed `Ref<Element>` `Anchor` + `IsOpen` | Custom content | Pickers, property inspectors, custom non-modal overlays |

> [!TIP]
> Need a built-in trigger button that opens **arbitrary non-menu content** (forms, cards, filters)? Use `Flyout` in `AwAUI.Controls`. Building a Tailwind/Shadcn app? See [Shadcn Dropdown & Context Menu](../shadcn/dropdown-context-menu.md).

## `.awaui` Examples

### Desktop Menu Bar with Check, Radio, Submenus & `Separator`

```razor
@using AwAUI.Controls

<Menu>
    <MenuItem Header="File">
        <MenuItem Header="Open…" InputGesture="Ctrl+O" OnClick="@(_ => OpenFile())" />
        <MenuItem Header="Save" InputGesture="Ctrl+S" Command="@_saveCommand" />
        <Separator />
        <MenuItem Header="Exit" OnClick="@(_ => Quit())" />
    </MenuItem>
    <MenuItem Header="View">
        <MenuItem Header="Word wrap"
                  IsChecked="@_wordWrap.Value"
                  OnClick="@(e => { e.PreventDefault(); _wordWrap.Value = !_wordWrap.Value; })" />
        <MenuItem Header="Theme">
            <MenuItem Header="Light" IsRadio="true" IsChecked="@(_theme.Value == "light")" OnClick="@(_ => _theme.Value = "light")" />
            <MenuItem Header="Dark" IsRadio="true" IsChecked="@(_theme.Value == "dark")" OnClick="@(_ => _theme.Value = "dark")" />
            <MenuItem Header="System" IsRadio="true" IsChecked="@(_theme.Value == "system")" OnClick="@(_ => _theme.Value = "system")" />
        </MenuItem>
    </MenuItem>
</Menu>

@code {
    readonly State<bool> _wordWrap = new(true);
    readonly State<string> _theme = new("dark");
    readonly System.Windows.Input.ICommand? _saveCommand = null;

    void OpenFile() { }
    void Quit() { }
}
```

Calling `e.PreventDefault()` inside `MenuItem.OnClick` keeps the menu chain open and skips `Command`—handy for toggle items when users may flip multiple options in one visit.

### ContextMenu & MenuFlyout

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<StackPanel Orientation="Orientation.Horizontal" Spacing="12">
    <ContextMenu LongPressDelay="500" LongPressTolerance="8" AriaLabel="Card actions">
        <div tabindex="0" class="p-4 border rounded">
            <text>Right-click, Ctrl+click, long-press, or press Shift+F10</text>
        </div>
        <Items>
            <MenuItem Header="Rename" InputGesture="F2" OnClick="@(_ => Rename())" />
            <MenuItem Header="Export">
                <MenuItem Header="PNG" OnClick="@(_ => Export("png"))" />
                <MenuItem Header="SVG" OnClick="@(_ => Export("svg"))" />
            </MenuItem>
            <Separator />
            <MenuItem Header="Delete" IsEnabled="@_canDelete.Value" OnClick="@(_ => Delete())" />
        </Items>
    </ContextMenu>

    <MenuFlyout Trigger="Build Actions ▾"
                MenuAriaLabel="Build actions"
                Placement="Placement.BottomStart"
                SideOffset="4">
        <MenuFlyoutItem Command="@_buildCommand" CommandParameter="debug" TextValue="Build Debug">
            <text>Build Debug</text>
        </MenuFlyoutItem>
        <MenuFlyoutItem OnClick="@(_ => BuildRelease())" TextValue="Build Release">
            <text>Build Release</text>
        </MenuFlyoutItem>
    </MenuFlyout>
</StackPanel>

@code {
    readonly State<bool> _canDelete = new(true);
    readonly System.Windows.Input.ICommand? _buildCommand = null;

    void Rename() { }
    void Delete() { }
    void Export(string format) { }
    void BuildRelease() { }
}
```

### Low-Level `Popup` Anchored to a `Ref<Element>`

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<button @ref="_anchor"
        class="aw-button"
        aria-expanded="@(_open.Value ? "true" : "false")"
        aria-controls="inspector-popup"
        @onclick="@(_ => _open.Value = !_open.Value)">
    Toggle Inspector
</button>

<Popup Id="inspector-popup"
       Anchor="_anchor"
       IsOpen="@_open.Value"
       IsOpenChanged="@(v => _open.Value = v)"
       AriaLabel="Quick inspector"
       Side="Side.Bottom"
       Align="PopperAlign.Start"
       SideOffset="6"
       AvoidCollisions="true"
       CollisionPadding="8"
       DismissOnEscape="true"
       DismissOnPointerDownOutside="true">
    <StackPanel Spacing="6">
        <text class="font-semibold">Frame Telemetry</text>
        <text>120fps · 0 dropped frames</text>
    </StackPanel>
</Popup>

@code {
    readonly Ref<Element> _anchor = new();
    readonly State<bool> _open = new(false);
}
```

## API Reference

### Menu & MenuItem

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Menu.Children` | `NodeList?` | `null` | Top-level `MenuItem` entries |
| `MenuItem.Header` / `HeaderTemplate` | `object?` / `Func<object, Node>?` | `null` | Item label and optional template |
| `MenuItem.Children` | `NodeList?` | `null` | Non-empty children turn the item into a submenu trigger |
| `MenuItem.IsEnabled` | `bool` | `true` | Disabled automatically when `Command?.CanExecute` returns `false` |
| `MenuItem.IsChecked` / `IsCheckedChanged` | `bool?` / `Action<bool>?` | `null` | Non-null switches role to `menuitemcheckbox` (or `menuitemradio`) and renders `[data-indicator="check"]`; update state via `OnClick` or `Command` |
| `MenuItem.IsRadio` | `bool` | `false` | Uses `role="menuitemradio"` when `IsChecked` is non-null |
| `MenuItem.OnClick` | `Action<PointerEvent>?` | `null` | Runs before `Command`; `e.PreventDefault()` keeps menu open and skips `Command` |
| `MenuItem.Command` / `CommandParameter` | `ICommand?` / `object?` | `null` | Executes on activation; subscribes to `CanExecuteChanged` (raise on UI thread) |
| `MenuItem.InputGesture` | `string?` | `null` | Presentational trailing shortcut label (`aria-hidden="true"`) |
| `MenuItem.IsSubMenuOpen` / `DefaultIsSubMenuOpen` / `IsSubMenuOpenChanged` | `bool?` / `bool` / `Action<bool>?` | `null` / `false` / `null` | Controlled/uncontrolled submenu open state |
| `MenuItem.TextValue` | `string?` | `null` | Explicit typeahead text (falls back to `aria-label`, then rendered text) |

### ContextMenu

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Children` | `NodeList?` | `null` | **Exactly one** built-in `button`, `input`, `div`, `span`, `text`, or `img` (merged via `Slot`) |
| `Items` | `NodeList?` | `null` | Menu surface entries (`MenuItem`, `Separator`, etc.) |
| `IsOpen` / `DefaultIsOpen` / `IsOpenChanged` | `bool?` / `bool` / `Action<bool>?` | `null` / `false` / `null` | Visibility state pair |
| `LongPressTolerance` | `float` | `8` | Touch movement slack in logical pixels before long press cancels |
| `LongPressDelay` | `int` | `500` | Touch long-press duration in milliseconds (values `< 1` clamp to `1`) |
| `ZOrder` | `int` | `OverlayZOrder.Default` (`0`) | Portal overlay stacking layer |

### MenuFlyout & MenuFlyoutItem

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `MenuFlyout.Trigger` / `TriggerClass` / `TriggerAriaLabel` | `object?` / `ClassValue` / `string?` | `"Open menu"` / empty / `null` | Built-in trigger button content, class, and accessible name |
| `MenuFlyout.MenuAriaLabel` | `string?` | `null` | Menu accessible name (defaults to `aria-labelledby` pointing to trigger) |
| `MenuFlyout.IsEnabled` | `bool` | `true` | Disables trigger and auto-closes menu when set to `false` |
| `MenuFlyout.IsOpen` / `DefaultIsOpen` / `IsOpenChanged` | `bool?` / `bool` / `Action<bool>?` | `null` / `false` / `null` | Visibility state pair |
| `MenuFlyout.Placement` / `SideOffset` | `Placement` / `float` | `Placement.BottomStart` / `4` | Anchor side + alignment and gap in logical pixels |
| `MenuFlyoutItem.IsEnabled` / `Command` / `CommandParameter` / `OnClick` / `TextValue` | — | `true` / `null` | Same activation, `PreventDefault()`, and typeahead contract as `MenuItem` |

### Popup

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Anchor` | `Ref<Element>?` | `null` | Laid-out, visible element in the same window; popup stays hidden while anchor is unavailable/clipped |
| `AnchorRect` | `Rect?` | `null` | Explicit window-coordinate anchor rectangle (used when `VirtualAnchor` is null). Zero-width and zero-height rects (`0×0`, `0×H` caret, `W×0`) stay visible inside clip bounds (0.3.1+) |
| `VirtualAnchor` | `Func<Rect>?` | `null` | Dynamic window-coordinate anchor callback (precedence: `VirtualAnchor` > `AnchorRect` > `Anchor`, 0.3.1+) |
| `IsOpen` / `IsOpenChanged` | `bool` / `Action<bool>?` | `false` / `null` | Controlled visibility (`IsOpen` is non-nullable) |
| `Side` / `Align` | `Side` / `PopperAlign` | `Side.Bottom` / `PopperAlign.Center` | Preferred placement side (supports `InlineStart`/`InlineEnd`) and alignment |
| `SideOffset` / `AlignOffset` | `float` | `4` / `0` | Main-axis and cross-axis offsets in logical pixels |
| `AvoidCollisions` / `CollisionPadding` | `bool` / `float` | `true` / `8` | Viewport flip/shift collision handling via [PopperEngine](../primitives/popper-engine.md) |
| `ZOrder` | `int` | `OverlayZOrder.Default` (`0`) | Stacking layer (`Default = 0`, `Toast = 1000`, `Tooltip = 2000`) |
| `AutoFocus` | `bool` | `true` | Moves focus into the dialog surface after layout; focus is never trapped |
| `DismissOnEscape` / `DismissOnPointerDownOutside` / `DismissOnFocusOutside` | `bool` | `true` / `true` / `false` | Dismissal channels wired to [DismissableLayer](../primitives/dismissable-layer.md) |

### Enums & Value Types

- **`Side`** (`AwAUI.Controls.Primitives`): `Top`, `Right`, `Bottom`, `Left`, `InlineStart`, `InlineEnd`
- **`PopperAlign`** (`AwAUI.Controls.Primitives`): `Center`, `Start`, `End`
- **`Placement`** (`AwAUI.Controls.Primitives`): `Top`, `TopStart`, `TopEnd`, `Right`, `RightStart`, `RightEnd`, `Bottom`, `BottomStart`, `BottomEnd`, `Left`, `LeftStart`, `LeftEnd`
- **`OverlayZOrder`** (`AwAUI.UI`): `Default` (`0`), `Toast` (`1000`), `Tooltip` (`2000`)

## Keyboard Navigation, Accessibility & Fluent Styling

- **Menu bar & submenus**: `Menu` occupies a single Tab stop (`RovingFocus` with RTL support). `ArrowLeft`/`ArrowRight` move across top-level triggers and automatically open the neighbor's submenu if one is already open. `ArrowDown` opens at the first item; `ArrowUp` opens at the last item. Inside menus, `ArrowUp`/`ArrowDown`/`Home`/`End` and incremental typeahead move focus; `ArrowRight` (or `ArrowLeft` in RTL) opens a nested submenu, `ArrowLeft` closes it back to its trigger, `Escape` closes the topmost menu, and `Tab` closes the entire menu chain.
- **Safe-triangle pointer grace**: Nested submenus open after a **100 ms** hover delay and construct a `SubmenuGraceArea` polygon (`GraceDuration = 300 ms`, `Bleed = 5 px`) when the pointer leaves a submenu trigger, preventing accidental highlight jumps while moving diagonally into the submenu.
- **MenuFlyout Tab progression**: Pressing `Tab` or `Shift+Tab` inside `MenuFlyout` closes the menu and advances focus to the next/previous tabbable element relative to the trigger button.
- **Fluent CSS classes, parts & tokens**:
  - `.aw-menu`, `.aw-menu-item`, `.aw-menu-content`, `.aw-context-menu-target`, `.aw-menu-flyout`, `.aw-menu-flyout-trigger`, `.aw-menu-flyout-content`, `.aw-menu-flyout-item`, `.aw-popup[part="content"]`.
  - Tokens: `--aw-surface`, `--aw-border`, `--aw-radius`, `--aw-text`, `--aw-text-muted`, `--aw-control-hover`, `--aw-control-height`, `--aw-content-padding`, `--aw-focus`, `--aw-disabled-text`, `--aw-z-popup` (`50`), plus Popper CSS variables `--aw-popper-available-width` and `--aw-popper-available-height`. Under `@media (pointer: coarse)`, `.aw-menu-item` expands to `min-height: 44px`.

## Common Pitfalls & Best Practices

> [!WARNING]
> **`ContextMenu` must wrap exactly one built-in element (`button`, `input`, `div`, `span`, `text`, or `img`).** Passing multiple children or a custom `Component` directly throws `InvalidOperationException` because `ContextMenu` uses `Slot.Merge` to avoid inserting extra layout wrappers. Wrap composite content in a single `<div>`.

> [!WARNING]
> **`MenuItem.InputGesture` is purely presentational.** It renders trailing shortcut text (`[part="gesture"]`) and does not register a window-wide hotkey—handle global keyboard shortcuts on your root or window input layer.

> [!TIP]
> **Migrating from Avalonia:** `MenuItem.Click` maps to `OnClick` (or `Command`); `ContextMenu` changes from an attached property to a wrapper control with an `Items` slot; `Popup.PlacementTarget` + `PlacementMode` become `Anchor` (`Ref<Element>`) + `Side` / `PopperAlign` matching Floating UI semantics.

## Related Controls

- [SplitView, TabControl & TabStrip](splitview-tabcontrol.md)
- [Navigation, Menus & Feedback Overview](navigation-menus.md)
- [InfoBar, ProgressBar, ProgressRing, Expander & ToolTip](infobar-progress.md)
- [PopperEngine Primitive](../primitives/popper-engine.md)
- [DismissableLayer Primitive](../primitives/dismissable-layer.md)
- [FocusScope Primitive](../primitives/focus-scope.md)
- [Shadcn Dropdown & Context Menu](../shadcn/dropdown-context-menu.md)

---
# InfoBar, ProgressBar, ProgressRing, Expander & ToolTip
Slug: `controls/fluent/infobar-progress` | Section: `fluent-controls-ref` | Raw: `https://awaui.com/docs/controls/fluent/infobar-progress.md`

# InfoBar, ProgressBar, ProgressRing, Expander & ToolTip

The Fluent feedback and disclosure controls in `AwAUI.Controls`: inline status banners (`InfoBar`), linear and circular progress indicators (`ProgressBar`, `ProgressRing`), collapsible disclosure panels (`Expander`), anchored hover/focus hints (`ToolTip`), and read-only copyable diagnostics (`SelectableTextBlock`).

## Visual Preview

![AwAUI Fluent InfoBar severities, ProgressBar, ProgressRing, Expander, and ToolTip rendered in the desktop catalog](/images/controls/fluent/infobar-progress.png)

## Overview & When to Use

| Control | Best For | Alternatives |
|---|---|---|
| `InfoBar` | Persistent inline status (saved, degraded mode, warnings, validation errors) with severity-driven ARIA live regions. | Transient notifications belong in Shadcn `Sonner`; blocking confirmations belong in `DialogHost`. |
| `ProgressBar` | Determinate or indeterminate linear task progress across wide regions (downloads, builds, uploads). | For Shadcn-styled web/SaaS cards use [Progress & Skeleton](../shadcn/progress-skeleton.md). |
| `ProgressRing` | Compact circular progress rendered via inline `AwAUI.UI.Svg` when horizontal space is tight. | Use `ProgressBar` when a full-width track and percentage readout fit naturally. |
| `Expander` | Collapsing secondary settings or diagnostic details; unmounts hidden body children until expanded. | For multi-item exclusive disclosures use [Accordion & Carousel](../shadcn/accordion-carousel.md). |
| `ToolTip` | Brief, non-interactive descriptive hints anchored to a single built-in element without adding a wrapper. | Interactive popovers belong in `Flyout` or `Popup`; for Shadcn styling use [Popover & Tooltip](../shadcn/popover-tooltip.md). |
| `SelectableTextBlock` | Plain text users need to highlight and copy (stack traces, commit hashes, endpoints) via read-only `TextArea`. | Use `TextBlock` for ordinary non-selectable labels. |

## `.awaui` & C# Examples

### InfoBar with severity, inline action, and close interception

```razor
@using AwAUI.Controls

<div class="flex flex-col gap-3">
    <InfoBar Severity="InfoBarSeverity.Warning"
             Title="Renderer fallback"
             Message="GPU initialization failed; running with the software renderer."
             IsOpen="@_showWarning.Value"
             IsOpenChanged="open => _showWarning.Value = open"
             IsClosable="true"
             CloseButtonAriaLabel="Dismiss warning"
             CloseButtonClick="@(e => { if (_requireAck.Value) e.PreventDefault(); })"
             ActionButton="@(new Button { Children = ["Retry GPU"], OnClick = _ => RetryGpu() })" />

    <InfoBar Severity="InfoBarSeverity.Error"
             Title="Snapshot load failed"
             Message="Check permissions on the content directory."
             IsIconVisible="true"
             IsClosable="false" />
</div>

@code {
    readonly State<bool> _showWarning = new(true);
    readonly State<bool> _requireAck = new(false);

    void RetryGpu() => _showWarning.Value = false;
}
```

### ProgressBar, ProgressRing, and `ProgressMath`

```razor
@using AwAUI.Controls

<div class="flex flex-col gap-3">
    <ProgressBar Value="@_progress.Value"
                 Minimum="0"
                 Maximum="100"
                 IsIndeterminate="@_busy.Value"
                 ShowProgressText="true"
                 ProgressTextFormat="{0:0}%"
                 AriaLabel="Package compilation progress" />

    <div class="flex items-center gap-3">
        <ProgressRing Value="@_progress.Value"
                      IsIndeterminate="@_busy.Value"
                      ShowProgressText="true"
                      Diameter="44"
                      Thickness="4"
                      AriaLabel="Background indexing" />
        <Button OnClick="_ => _progress.Value = Math.Min(100, _progress.Value + 15)">Advance +15%</Button>
        <Button OnClick="_ => _busy.Value = !_busy.Value">Toggle Indeterminate</Button>
    </div>
</div>

@code {
    readonly State<double> _progress = new(42);
    readonly State<bool> _busy = new(false);
}
```

Both `ProgressBar` and `ProgressRing` share the static `ProgressMath` helper for pure range calculations:

```csharp
using AwAUI.Controls;

ProgressMath.NormalizeRange(minimum: 100, maximum: 0, out double min, out double max); // min=0, max=100
double clamped = ProgressMath.ClampValue(120, min, max);                               // 100
double fraction = ProgressMath.Fraction(42, min, max);                                 // 0.42
double percent = ProgressMath.Percentage(42, min, max);                                // 42.0
string label = ProgressMath.FormatText("{0:0.0}%", 42.5, min, max);                    // "42.5%"
```

### Expander, SelectableTextBlock, and ToolTip

```razor
@using AwAUI.Controls
@using AwAUI.Controls.Primitives

<div class="flex flex-col gap-3">
    <Expander Header="Diagnostics &amp; Renderer Info"
              HeaderAriaLabel="Toggle diagnostics details"
              IsExpanded="@_expanded.Value"
              IsExpandedChanged="v => _expanded.Value = v">
        <div class="flex flex-col gap-2">
            <text>Copy the active diagnostic fingerprint below:</text>
            <SelectableTextBlock Text="RHI=Metal | SwapChain=BGRA8 | DPI=2.0" />
        </div>
    </Expander>

    <ToolTip Content="Recompiles only changed .awaui components"
             ShowDelay="400"
             CloseDelay="150"
             Side="Side.Top"
             Align="PopperAlign.Center">
        <AwAUI.UI.Button class="aw-button">Hot Reload</AwAUI.UI.Button>
    </ToolTip>
</div>

@code {
    readonly State<bool> _expanded = new(false);
}
```

## API Reference

### InfoBar

Inherits `Control` (`Id`, `Class`, `Style`, `Ref`, `AriaLabel`, `Attributes`).

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Severity` | `InfoBarSeverity` | `Informational` | Visual tone, icon glyph, ARIA role, and live-region politeness. |
| `Title` | `string?` | `null` | Bold heading rendered inside `[part="title"]`. |
| `Message` | `string?` | `null` | Body text rendered inside `[part="message"]`. |
| `IsOpen` | `bool?` | `null` | Controlled visibility; `null` uses uncontrolled `DefaultIsOpen`. |
| `DefaultIsOpen` | `bool` | `true` | Initial visibility when `IsOpen` is `null`. |
| `IsOpenChanged` | `Action<bool>?` | `null` | Fired when visibility changes or close is requested. |
| `IsClosable` | `bool` | `true` | Renders the `[part="close"]` dismiss button. |
| `ActionButton` | `Node?` | `null` | Optional inline action node rendered inside `[part="action"]`. |
| `CloseButtonClick` | `Action<PointerEvent>?` | `null` | Fired before closing; call `e.PreventDefault()` to cancel dismissal. |
| `CloseButtonAriaLabel` | `string?` | `"Close"` | Accessible name of the close button. |
| `IsIconVisible` | `bool` | `true` | Toggles the `[part="icon"]` severity glyph. |

#### `InfoBarSeverity` Enum

| Value | `data-severity` | Glyph | ARIA Role & Live Region |
|---|---|---|---|
| `Informational` | `informational` | `i` | `Role.Status`, `aria-live="polite"`, `aria-atomic="true"` |
| `Success` | `success` | `✓` | `Role.Status`, `aria-live="polite"`, `aria-atomic="true"` |
| `Warning` | `warning` | `!` | `Role.Status`, `aria-live="polite"`, `aria-atomic="true"` |
| `Error` | `error` | `✕` | `Role.Alert`, `aria-live="assertive"`, `aria-atomic="true"` |

### ProgressBar & ProgressRing

Both inherit `Control` and expose `Role.ProgressBar`.

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Value` | `double?` | `null` | Controlled progress value; `null` falls back to `DefaultValue`. |
| `DefaultValue` | `double` | `0` | Initial value in uncontrolled mode. |
| `ValueChanged` | `Action<double>?` | `null` | Reports value updates; supports `@bind-Value`. |
| `Minimum` / `Maximum` | `double` | `0` / `100` | Range bounds; inverted bounds are swapped and non-finite values reset to `0`/`100`. |
| `IsIndeterminate` | `bool` | `false` | Animated unknown-duration mode; omits `aria-valuenow` and sets `aria-busy="true"`. |
| `ShowProgressText` | `bool` | `false` | Displays formatted percentage text and populates `aria-valuetext` (determinate only). |
| `ProgressTextFormat` | `string?` | `"{0:0}%"` | Composite format string receiving percentage (`0`–`100`) as `{0}`. |
| `Diameter` (`ProgressRing`) | `double` | `40` | Outer SVG ring diameter in logical pixels. |
| `Thickness` (`ProgressRing`) | `double` | `4` | Ring stroke width in logical pixels. |

### Expander

Inherits `ContentControl` (`Content`, `ContentTemplate`, `Children`, `Template`, plus `Control` properties).

| Property / Event | Type | Default | Description |
|---|---|---|---|
| `Header` | `object?` | `null` | Header content; defaults to `"Details"` when `null`. |
| `HeaderTemplate` | `Func<object, Node>?` | `null` | Custom template for rendering non-`Node` `Header` objects. |
| `HeaderAriaLabel` | `string?` | `null` | Overrides the accessible name of the header toggle button. |
| `IsExpanded` | `bool?` | `null` | Controlled expansion state; `null` delegates state to the control. |
| `DefaultIsExpanded` | `bool` | `false` | Initial state when uncontrolled. |
| `IsExpandedChanged` | `Action<bool>?` | `null` | Callback fired when toggled. |
| `IsEnabled` | `bool` | `true` | Disables the header toggle button when `false`. |

### ToolTip & SelectableTextBlock

| Control | Property | Type | Default | Description |
|---|---|---|---|---|
| `ToolTip` | `Children` | `NodeList?` | `null` | Exactly one built-in target (`button`, `input`, `div`, `span`, `text`, or `img`). |
| `ToolTip` | `Content` | `object?` | `null` | Hint text or `Node`; `null` disables the tooltip. |
| `ToolTip` | `ShowDelay` / `CloseDelay` | `int` | `500` / `150` | Pointer hover open/close delays in ms; keyboard/programmatic focus opens in `0` ms. |
| `ToolTip` | `Side` / `Align` | `Side` / `PopperAlign` | `Side.Top` / `PopperAlign.Center` | Preferred placement (`Top`, `Right`, `Bottom`, `Left`, `InlineStart`, `InlineEnd`; `Center`, `Start`, `End`). |
| `ToolTip` | `SideOffset` / `AlignOffset` | `float` | `6` / `0` | Offsets in logical pixels along main/cross axes. |
| `ToolTip` | `AvoidCollisions` / `CollisionPadding` | `bool` / `float` | `true` / `8` | Viewport collision flipping/shifting and margin in logical pixels. |
| `ToolTip` | `ZOrder` | `int` | `OverlayZOrder.Tooltip` (`2000`) | Portal overlay z-order above popups (`0`) and toasts (`1000`). |
| `SelectableTextBlock` | `Text` | `string?` | `null` | Plain selectable text rendered inside a read-only `TextArea` (`Role.TextBox`). |

## Keyboard, Accessibility & Theme Tokens

- **ARIA & Focus**:
  - `InfoBar` uses `aria-live="polite"` for Informational/Success/Warning and `aria-live="assertive"` for `Error`.
  - `Expander` renders a native button (`[part="header"]`) with `aria-expanded` and `aria-controls`; `Enter`/`Space` toggles expansion. When collapsed programmatically while focus is inside the body (or a portal owned by the expander), focus is automatically restored to the header button after layout.
  - `ToolTip` merges handlers onto its single child without adding a Tab stop, wires `aria-describedby` while open, opens immediately on keyboard focus (ignoring `ShowDelay`), ignores touch pointers (`PointerType.Touch`), stays open when the pointer moves onto the tip surface, and closes on `Escape`, `PointerDown`, or blur.
  - `SelectableTextBlock` sets `aria-readonly="true"` and supports standard pointer drag selection and `Ctrl/Cmd+C` copy.
- **CSS Classes, Parts & Fluent Tokens** (`AwAUI.Themes.Fluent/Styles/fluent.css`):
  - `.aw-infobar` (`[part="icon"]`, `[part="content"]`, `[part="title"]`, `[part="message"]`, `[part="action"]`, `[part="close"]`): styled by `--aw-accent`, `--aw-success`, `--aw-warning`, `--aw-danger`, `--aw-surface`, `--aw-border`, `--aw-text`, `--aw-text-muted`, `--aw-content-padding`, `--aw-focus`. Compact density (`data-aw-compact`) reduces vertical padding to `6px`.
  - `.aw-progressbar` (`[part="track"]`, `[part="indicator"]`, `[part="progress-text"]`) and `.aw-progress-ring` (`[part="svg"]`, `[part="progress-text"]`): use `--aw-accent`, `--aw-border`, `--aw-text-muted`. Under `@media (prefers-reduced-motion: reduce)`, indeterminate `ProgressRing` stops spinning and indeterminate `ProgressBar` renders a static diagonal stripe instead of sliding.
  - `.aw-expander` (`[part="header"]`, `[part="indicator"]`, `[part="content"]`), `.aw-tooltip-target`, `.aw-tooltip[part="content"]`, and `.aw-selectable-textblock` (`::selection` tinted with `--aw-accent`).
- **NativeAOT & Performance**: All feedback controls avoid reflection; `ProgressRing` constructs lightweight inline SVG markup without allocating gradients, and `Expander` unmounts collapsed children so hidden subtrees incur zero layout cost.

## Common Pitfalls & Best Practices

> [!WARNING]
> `ToolTip` requires **exactly one built-in element** (`<button>` / `<AwAUI.UI.Button>`, `<input>`, `<div>`, `<span>`, `<text>`, or `<img>`) as its direct child. Wrapping a composite control like `<Button>` (`AwAUI.Controls.Button`) or multiple children throws `InvalidOperationException` at runtime. For non-interactive targets such as `<span>` or `<div>`, add `tabindex="0"` if keyboard users should also see the tip.

> [!TIP]
> Reserve `InfoBarSeverity.Error` for genuine failures—its `alert` role and `aria-live="assertive"` immediately interrupt screen readers. For routine status changes or save confirmations, use `Informational` or `Success`.

- **Avalonia Migration Notes**: Avalonia's attached `ToolTip.Tip` becomes the wrapping `<ToolTip Content="...">` element (via slot merging with zero extra DOM wrapper). `Expander` always expands downward in flow without `ExpandDirection`, and collapsed children are unmounted rather than merely hidden. `ProgressRing` replaces template-driven geometry with explicit `Diameter` and `Thickness` properties.

## Related Controls

- [Menus, Flyouts & Popup](menus-flyouts.md)
- [SplitView, TabControl & TabStrip](splitview-tabcontrol.md)
- [Navigation & Menus Overview](navigation-menus.md)
- [Popper Engine Primitive](../primitives/popper-engine.md)
- [Progress & Skeleton (Shadcn)](../shadcn/progress-skeleton.md)
- [Popover & Tooltip (Shadcn)](../shadcn/popover-tooltip.md)
- [Fluent Desktop Controls Guide](../../fluent-controls.md)
- [Themes & Design Tokens](../../themes-tokens.md)


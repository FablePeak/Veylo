# Veylo agent guide

A dense desktop view of vault entries, written in **C# 15 / .NET 11** on **AwAUI 0.3.24** (Fluent theme, DataGrid, MVVM), published as one **Native AOT** program.

| Folder | Contents |
| --- | --- |
| `src/Veylo` | Page, view model, grid columns, models and data source. Knows no desktop backend. |
| `src/Veylo.Desktop` | The executable. Starts AwAUI and the main window. |
| `tests/Veylo.Tests` | xUnit tests: view model tests, and UI tests on AwAUI's headless platform. |

## Commands

`global.json` asks for the .NET 11 SDK. If `dotnet --version` shows an older one, set `DOTNET_ROOT` to the folder of the .NET 11 install and run the `dotnet` in it.

```powershell
dotnet tool restore
```

```powershell
dotnet build
```

```powershell
dotnet test
```

```powershell
dotnet awaui check src/Veylo
```

```powershell
dotnet publish src/Veylo.Desktop -c Release -r win-x64
```

The AwAUI command line tool is a local tool of this repository: where a skill says `awaui`, run `dotnet awaui`.

## Native AOT and trimming (mandatory)

`src/` stays free of `IL2026`, `IL3050` and `IL2070`–`IL2095`. The analyzers run in every build, and warnings are errors.

- No member discovery by reflection, `Activator.CreateInstance`, `Type.GetType`, `Expression.Compile`, `Reflection.Emit` or `dynamic`.
- Build grid columns from typed delegates (`DataGridTextColumn.Create`, `DataGridCheckBoxColumn.Create`, `DataGridTemplateColumn`), as `VaultColumns` does. No `Binding` or `SortMemberPath` strings, and no `AutoGenerateColumns`.
- JSON, if it is ever needed, goes through a source-generated context.
- Never hide a warning with a pragma or a suppression attribute.
- One warning is expected when publishing: `IL2104` for `AwAUI.Controls.DataGrid`, whose string-binding code Veylo does not call. After changing the grid or the AwAUI version, list the single warnings and check that all of them still come from that code:
  `dotnet publish src/Veylo.Desktop -c Release -r win-x64 -p:TrimmerSingleWarn=false -p:TreatWarningsAsErrors=false`
- Before finishing a larger change, publish and run the program. A problem of trimming does not show in `dotnet test`.

## C# 15

Follow [.agents/skills/csharp-15/SKILL.md](.agents/skills/csharp-15/SKILL.md) for new code:

- a `closed record` with `sealed` leaves, or a `union`, where a value is one of a few known shapes; then switch without a discard arm, so that a new case is noticed;
- `[with(capacity: n)]` and `[with(comparer)]` for collections; `FrozenSet` and `FrozenDictionary` for fixed tables;
- labeled `break` and `continue` instead of flags or `goto` in nested loops.

## AwAUI in this project

`.agents/awaui` holds AwAUI's rules and its `quickstart` and `fluent` documentation packs; `CLAUDE.md` says when to read them. They describe an older release: where they and the installed package disagree, the package is right.

- The first render of a component runs **before** `OnMount`. State that the markup reads is created on first use (`PageBindings`).
- Do not add `@using AwAUI.UI` to `.awaui` files: `<Button>` then means the HTML button, without `Command` and `IsAccent`.
- Bind the page to the view model through `ObservableStateAdapter.For`, and dispose the adapters in `OnUnmount`.
- To replace all rows, use `BulkObservableCollection.ReplaceAll`. Adding rows one by one makes the grid read the source once per row.
- Every change of a filter goes through `VaultViewModel.ApplyFilter`, so that a hidden row does not stay selected.

## Window and data

- Look at the running window, not only at the code. Use [.agents/skills/awaui-debug/SKILL.md](.agents/skills/awaui-debug/SKILL.md) with `--project src/Veylo.Desktop`, and stop only an app that you started.
- Every function has a visible control with a name. A shortcut alone is not enough.
- Texts are in English.
- The entries are made-up sample data in memory. Veylo stores no password or other secret. Do not add one, saving to disk, or a network call without a request.

## Tests and commits

- Zero warnings, zero errors, no program left running after the tests.
- A change of behaviour comes with a test. Tests use `FixedTimeProvider` and `FakeVaultSource`: no real clock, no sleeps.
- UI tests select a row by clicking one of its cells, not the row element.
- Do not commit, push or publish a release without a request.

<!-- awaui-debug -->
For AwAUI desktop UI changes, use the awaui-debug skill (.agents/skills/awaui-debug/SKILL.md). Reuse a live session, snapshot before editing and verify the hot-reloaded UI before finishing.

<!-- awaui-rules -->
## AwAUI Coding & Performance Guardrails
- **Intrinsics & casing**: Only 7 runtime-supported intrinsic tags exist (`div`, `text`, `span`, `img`, `input`, `textarea`, `svg`; `<path>` inside `<svg>` only; `<canvas>` reports `AW4012`) using lowercase `class="..."`; C#/`.awaui` components use PascalCase `Class="..."`.
- **State & `PropsEqual` stability**: Prefer `[State]` / `[Computed]` / `[Motion]` in `.awaui` `@code` over eager field initializers. Never pass loop-capturing lambdas (`() => Select(item)`) or fresh `.ToList()` collections as child props in `@foreach`; pass data props + stable method groups. Use `{ get; set; }` for mutable props (`init` changes remount subtrees). Read `.Peek()` / `Reactive.Untrack(...)` outside `Build()`, and wrap multi-state writes in `Reactive.Batch(...)`.
- **Zero-rebuild 60–120fps updates**: Never mutate `State<T>.Value` inside `UIClock.Schedule`, `OnPointerMove`, or `OnScroll`, and never read `ScrollController.ReactiveOffset*` in `Build()`. Drive transforms, opacity, and scroll-linked effects with `[Motion]` + `BindVisual` / `Element.SetVisualOverride(in VisualProps)` (use `SetStyleOverride` only for layout-dimension springs). Call `SetPointerCapture` during pointer drags and dispose timers in `OnUnmount()`.
- **Lists & virtualization**: Always put stable `@key` on `@foreach` items. Virtualize collections over ~100 items with `ItemsRepeater` with an explicit constrained viewport (`height`/`max-height` or `flex: 1; min-height: 0`), fixed `ItemHeight`, and cached `ItemTemplate`/`ItemKey` delegates. Keep list rows free of per-row `style="..."`, `id`, `position: relative`, `opacity < 1`, or `transform` to preserve O(1) StyleSharing and O(log N) culling/hit-testing.
- **Styling, text, images & MVVM**: Prefer static CSS classes (`ClassValue.Cx`) over interpolated `style="..."`; avoid universal selectors like `.list :nth-child(odd)` (write `.list > .row:nth-child(odd)`), heavy `backdrop-filter`, and unnecessary `position: sticky` on scroll views; use `rgba(...)` instead of `opacity < 1` on non-leaf containers. Use `Text.BindFormatted` + `contain: layout size` for fast-changing numbers, set `<Image Width Height />` + stable `key` on `ImageSource.FromBytes`/`FromStream`, and use compiled `ObservableStateAdapter.For(...)` disposed in `OnUnmount()` instead of reflection string-path `Binding` or `ToState`/`ToComputed`.
- **More documentation**: before UI work, read `.agents/awaui/quickstart.txt` and `.agents/awaui/fluent.txt`, as `CLAUDE.md` says.

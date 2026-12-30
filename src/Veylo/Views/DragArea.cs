using AwAUI.UI;

namespace Veylo.Views;

/// <summary>
/// The box around the item list. It hears a press and the Tab key before the list does. Markup has no capture events, so
/// this one is in C#.
/// </summary>
public sealed partial class DragArea : Component
{
    public NodeList? Children { get; set; }

    public Action<PointerEvent> Press { get; set; } = null!;

    public Action<PointerEvent> Move { get; set; } = null!;

    public Action<PointerEvent> Release { get; set; } = null!;

    /// <summary>The system took the pointer away.</summary>
    public Action<PointerEvent> Cancel { get; set; } = null!;

    protected override Node Build() => new Div
    {
        Class = "grid-area",
        OnPointerDownCapture = Press,
        OnKeyDownCapture = KeepTabFromList,
        OnPointerMove = Move,
        OnPointerUp = Release,
        OnPointerCancel = Cancel,
        Children = Children ?? [],
    };

    // The grid takes Tab to go from cell to cell and lets it out only after the last one. Without the grid's answer the
    // list is a single stop, as everywhere else, in both directions.
    static void KeepTabFromList(KeyEvent e)
    {
        if (e.Key == "Tab") e.StopPropagation();
    }
}

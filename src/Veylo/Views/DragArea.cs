using AwAUI.UI;

namespace Veylo.Views;

/// <summary>
/// A box that hears a press before what is inside it does. Markup has no capture events, so this one is in C#.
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
        OnPointerMove = Move,
        OnPointerUp = Release,
        OnPointerCancel = Cancel,
        Children = Children ?? [],
    };
}

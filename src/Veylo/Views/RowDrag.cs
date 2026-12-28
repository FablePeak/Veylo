using AwAUI;
using AwAUI.UI;
using Veylo.Vault;

namespace Veylo.Views;

/// <summary>Rows of the list that are being dragged, and where the pointer holds them.</summary>
public sealed class RowDrag(IReadOnlyList<VaultItem> items, Element source, long pointer, Point at)
{
    public IReadOnlyList<VaultItem> Items { get; } = items;

    /// <summary>The element that hears the pointer until the rows are let go.</summary>
    public Element Source { get; } = source;

    public long Pointer { get; } = pointer;

    public Point At { get; private set; } = at;

    public event Action? Moved;

    public void MoveTo(Point at)
    {
        At = at;
        Moved?.Invoke();
    }
}

/// <summary>
/// The folders of the sidebar that dragged rows can be dropped on. The list keeps the pointer during a drag, so the
/// folders do not hear it themselves.
/// </summary>
public sealed class DropTargets
{
    readonly List<DropRow> _rows = [];
    DropRow? _held;

    public void Add(DropRow row) => _rows.Add(row);

    public void Remove(DropRow row)
    {
        _rows.Remove(row);
        if (_held == row) _held = null;
    }

    /// <summary>Marks the folder under the pointer, and only that one.</summary>
    /// <param name="visible">The part of the sidebar that is not scrolled away.</param>
    public void Hold(Point at, Rect visible)
    {
        var over = visible.Contains(at) ? _rows.FirstOrDefault(row => row.Covers(at)) : null;
        if (over == _held) return;
        _held?.Mark(false);
        _held = over;
        over?.Mark(true);
    }

    /// <summary>Ends the drag. Returns the folder that was marked, if any.</summary>
    public DropRow? Release()
    {
        var held = _held;
        _held = null;
        held?.Mark(false);
        return held;
    }
}

using AwAUI.Css.Values;
using AwAUI.Platform;
using AwAUI.UI;

namespace Veylo.Views;

/// <summary>
/// Lets lists and forms glide to where the wheel sends them. AwAUI ends a fine turn of the wheel within 16 to 50 ms,
/// which is up to the whole way in one frame, and has no setting for it (AwAUI issue 273). The way itself stays the
/// same, and so do the scroll bars, touch pads, turns with Shift or Ctrl held and the setting for less motion.
/// </summary>
public sealed class SmoothWheel(Func<bool> still) : IDisposable
{
    Element? _element;
    Glide _glide;
    double _shown;
    TimeSpan _at;
    IDisposable? _frame;

    /// <summary>For <c>@onwheel</c> on the outermost element of a page.</summary>
    public void Turn(WheelEvent e)
    {
        if (e.DefaultPrevented || e.DeltaX != 0 || e.DeltaY == 0 || e.Modifiers != KeyModifiers.None || e.DeltaMode == WheelDeltaMode.Page
            || e.ScrollPhase != ScrollPhase.None || e.MomentumPhase != ScrollPhase.None || still())
        {
            return;
        }

        if (Scroller(e.Target as Element, e.DeltaY) is not { } element || element.Root?.Clock is not { } clock) return;
        e.PreventDefault();
        var scroll = element.ScrollController;
        if (Gliding(element)) Step(clock.Now);
        else
        {
            // The one before goes the rest of its way without this.
            if (_element is { } other && Gliding(other)) _ = other.ScrollController.ScrollTo(other.ScrollController.OffsetX, _glide.Target);
            scroll.Stop();
            (_element, _shown, _at) = (element, scroll.OffsetY, clock.Now);
            _glide = new Glide(_shown);
        }

        _glide.Target = Math.Clamp(_glide.Target + e.DeltaY, 0, scroll.MaxOffset.Y);
        _frame ??= clock.ScheduleFrame(OnFrame);
    }

    public void Dispose()
    {
        _frame?.Dispose();
        (_frame, _element) = (null, null);
    }

    void OnFrame()
    {
        _frame = null;
        if (_element is not { } element) return;
        if (Gliding(element) && element.Root?.Clock is { } clock)
        {
            Step(clock.Now);
            if (!_glide.Done)
            {
                _frame = clock.ScheduleFrame(OnFrame);
                return;
            }
        }

        _element = null;
    }

    void Step(TimeSpan now)
    {
        var scroll = _element!.ScrollController;
        // What it shows can have become shorter meanwhile.
        _glide.Target = Math.Min(_glide.Target, scroll.MaxOffset.Y);
        _glide.Advance(now - _at);
        _at = now;
        scroll.JumpTo(scroll.OffsetX, _glide.Position);
        _shown = scroll.OffsetY;
    }

    // Not any more once something else has moved it: its scroll bar, a key, or a field brought into view.
    bool Gliding(Element element) =>
        element == _element && element.IsAttached && !element.ScrollController.IsScrolling && element.ScrollController.OffsetY == _shown;

    // The nearest one around the pointer that can still go that way, as in AwAUI.
    Element? Scroller(Element? from, double down)
    {
        for (var element = from; element is not null; element = element.Parent)
        {
            if (element.ComputedStyle?.OverflowY is not (CssOverflow.Auto or CssOverflow.Scroll)) continue;
            var scroll = element.ScrollController;
            var offset = Gliding(element) ? _glide.Target : scroll.OffsetY;
            if (down < 0 ? offset > 0.01 : offset < scroll.MaxOffset.Y - 0.01) return element;
        }

        return null;
    }
}

/// <summary>A place on its way to a target. It speeds up and slows down softly, also when the target moves on the way.</summary>
public struct Glide(double position)
{
    // Per second. With it, most of the way is done after 0.1 s and all of it after 0.25 s.
    const double Pull = 34;

    double _speed;

    public double Position { get; private set; } = position;

    public double Target { get; set; } = position;

    public readonly bool Done => Position == Target;

    /// <summary>A critically damped spring, worked out exactly, so that the length of a frame does not matter.</summary>
    public void Advance(TimeSpan time)
    {
        var seconds = Math.Max(0, time.TotalSeconds);
        var away = Position - Target;
        var push = _speed + Pull * away;
        var left = Math.Exp(-Pull * seconds);
        (Position, _speed) = (Target + (away + push * seconds) * left, (_speed - push * Pull * seconds) * left);
        if (Math.Abs(Position - Target) < 0.25 && Math.Abs(_speed) < 20) (Position, _speed) = (Target, 0);
    }
}

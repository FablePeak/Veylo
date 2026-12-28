using System.Runtime;
using AwAUI.UI;

namespace Veylo.Views;

/// <summary>Prefer background Gen 2 collections during a sustained scroll of the vault.</summary>
internal sealed class GridScrollLatency : IDisposable
{
    // Longer than a single wheel glide. Use one timer per burst, not one per frame.
    static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(350);
    readonly UIClock _clock;
    IDisposable? _timer;
    TimeSpan _lastMove;
    bool _changed;

    public ScrollController Scroll { get; }

    public GridScrollLatency(ScrollController scroll, UIClock clock)
    {
        Scroll = scroll;
        _clock = clock;
        Scroll.Scrolled += OnScroll;
    }

    void OnScroll(ScrollEvent e)
    {
        _lastMove = _clock.Now;
        _timer ??= _clock.Schedule(Interval, Check);
    }

    void Check()
    {
        _timer = null;
        if (_clock.Now - _lastMove >= TimeSpan.FromMilliseconds(100))
        {
            Restore();
            return;
        }

        _timer = _clock.Schedule(Interval, Check);
        // The mode affects the process. Leave any explicit GC policy alone.
        if (!_changed && GCSettings.LatencyMode == GCLatencyMode.Interactive)
        {
            GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
            _changed = true;
        }
    }

    void Restore()
    {
        if (_changed && GCSettings.LatencyMode == GCLatencyMode.SustainedLowLatency)
            GCSettings.LatencyMode = GCLatencyMode.Interactive;
        _changed = false;
    }

    public void Dispose()
    {
        Scroll.Scrolled -= OnScroll;
        _timer?.Dispose();
        Restore();
    }
}

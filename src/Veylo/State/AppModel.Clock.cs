namespace Veylo.State;

public sealed partial class AppModel
{
    /// <summary>
    /// How far this computer's clock is ahead of the right time (below zero, behind), when that makes codes wrong.
    /// Null while it is right or not known. With several accounts, a server that agrees with this computer clears it:
    /// then the other server's clock is the wrong one.
    /// </summary>
    public TimeSpan? ClockError
    {
        get
        {
            TimeSpan? error = null;
            foreach (var source in _sources)
            {
                if (source.Clock is not { } clock) continue;
                if (!clock.IsOff) return null;
                var offset = clock.Offset;
                if (error is not { } least || offset.Duration() < least.Duration()) error = offset;
            }

            return error;
        }
    }
}

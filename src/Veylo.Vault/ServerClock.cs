namespace Veylo.Vault;

/// <summary>
/// The time at the account's server, from the <c>Date</c> header of an answer. It then runs on with the computer's
/// steady timer, so that a clock set right in the meantime shows at once.
/// </summary>
public sealed class ServerClock
{
    /// <summary>
    /// Codes change every 30 seconds, and not every site takes the one before or after. A clock that is 10 seconds off
    /// gives a wrong code a third of the time; less than that is common and does little harm.
    /// </summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(10);

    /// <summary>A slower answer says too little about the time.</summary>
    private static readonly TimeSpan s_maxRoundTrip = TimeSpan.FromSeconds(5);

    /// <summary>The header leaves out the fraction of the second.</summary>
    private static readonly TimeSpan s_resolution = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _time;
    private readonly DateTimeOffset _date;
    private readonly TimeSpan _since;
    private readonly long _read;

    private ServerClock(TimeProvider time, DateTimeOffset date, TimeSpan roundTrip)
    {
        _time = time;
        _date = date;
        _read = time.GetTimestamp();
        // The server wrote the header at some moment of the round trip: the middle is off by half of it at most.
        Margin = (roundTrip + s_resolution) / 2;
        _since = Margin;
    }

    /// <summary>How far <see cref="Offset"/> can be from the truth.</summary>
    public TimeSpan Margin { get; }

    /// <summary>How far this computer's clock is ahead of the server's; below zero, it is behind.</summary>
    public TimeSpan Offset => _time.GetUtcNow() - _date - _since - _time.GetElapsedTime(_read);

    /// <summary>The clocks differ by <see cref="Tolerance"/> or more, whatever the measurement missed.</summary>
    public bool IsOff => Offset.Duration() - Margin >= Tolerance;

    /// <param name="date">The header of an answer that came just now.</param>
    /// <returns>Null when there is no usable header or the answer took too long.</returns>
    public static ServerClock? Read(DateTimeOffset? date, TimeSpan roundTrip, TimeProvider time) =>
        date is { } value && roundTrip >= TimeSpan.Zero && roundTrip <= s_maxRoundTrip ? new(time, value, roundTrip) : null;
}

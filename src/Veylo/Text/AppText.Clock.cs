namespace Veylo.Text;

/// <summary>The notice that this computer's clock is wrong.</summary>
public abstract partial class AppText
{
    /// <param name="seconds">How far the clock is ahead; below zero, it is behind.</param>
    public abstract string ClockWrong(int seconds);

    public abstract string ClockWrongMessage { get; }

    /// <summary>The same for the small windows.</summary>
    public abstract string ClockWrongShort { get; }
}

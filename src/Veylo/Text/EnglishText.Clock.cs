namespace Veylo.Text;

public sealed partial class EnglishText
{
    public override string ClockWrong(int seconds) =>
        $"This computer's clock is {ClockSpan(Math.Abs((long)seconds))} {(seconds < 0 ? "slow" : "fast")}";

    public override string ClockWrongMessage =>
        "Compared with your account's server. One-time codes may be refused. To set the clock right, open Windows " +
        "Settings › Time & language › Date & time and choose Sync now.";

    public override string ClockWrongShort =>
        "Codes may be refused. Open Windows Settings › Time & language › Date & time and choose Sync now.";

    string ClockSpan(long seconds) => seconds switch
    {
        < 120 => Count(seconds, "second"),
        < 2 * 3600 => Count(seconds / 60, "minute"),
        < 2 * 86400 => Count(seconds / 3600, "hour"),
        _ => Count(seconds / 86400, "day"),
    };

    string Count(long count, string unit) => string.Create(Culture, $"{count:N0} {unit}{(count == 1 ? "" : "s")}");
}

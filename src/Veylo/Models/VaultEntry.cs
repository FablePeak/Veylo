namespace Veylo.Models;

public enum PasswordStrength
{
    Weak,
    Fair,
    Strong,
}

/// <summary>Metadata about one vault item. It deliberately holds no password or other secret.</summary>
public sealed record VaultEntry(
    int Id,
    string Title,
    string UserName,
    string Website,
    string Category,
    PasswordStrength Strength,
    DateOnly ChangedOn,
    bool HasTwoFactor,
    bool IsReused)
{
    public const int StaleAfterDays = 365;

    public int AgeInDays(DateOnly today) => today.DayNumber - ChangedOn.DayNumber;

    public bool IsStale(DateOnly today) => AgeInDays(today) > StaleAfterDays;

    public bool HasIssue(DateOnly today) => Strength == PasswordStrength.Weak || IsReused || IsStale(today);

    public string DescribeIssues(DateOnly today)
    {
        var issues = new List<string>(3);
        if (Strength == PasswordStrength.Weak) issues.Add("Weak");
        if (IsReused) issues.Add("Reused");
        if (IsStale(today)) issues.Add("Stale");
        return string.Join(", ", issues);
    }
}

using Veylo.Models;
using Veylo.Services;

// Headless windows and AwAUI state are tied to the thread that made them.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Veylo.Tests;

sealed class FixedTimeProvider : TimeProvider
{
    public static readonly DateOnly Today = new(2026, 6, 15);

    public override DateTimeOffset GetUtcNow() => new(Today, new TimeOnly(12, 0), TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

sealed class FakeVaultSource : IVaultSource
{
    public List<VaultEntry> Entries { get; } =
    [
        Entry(1, "Mail", "alex", "https://mail.example", "Work", PasswordStrength.Strong, ageDays: 10),
        Entry(2, "Bank", "sam", "https://bank.example", "Finance", PasswordStrength.Weak, ageDays: 20),
        Entry(3, "Payroll", "alex", "https://pay.example", "Finance", PasswordStrength.Strong, ageDays: 500),
        Entry(4, "Forum", "kim", "https://forum.example", "Personal", PasswordStrength.Fair, ageDays: 30, reused: true),
        Entry(5, "VPN", "robin", "https://vpn.example", "Work", PasswordStrength.Strong, ageDays: 40),
    ];

    /// <summary>When set, loading waits until the test completes it.</summary>
    public TaskCompletionSource<IReadOnlyList<VaultEntry>>? PendingLoad { get; set; }

    public Exception? LoadError { get; set; }

    public Exception? SaveError { get; set; }

    public List<VaultEntry> Saved { get; } = [];

    public Task<IReadOnlyList<VaultEntry>> LoadAsync(CancellationToken cancellationToken)
    {
        if (LoadError is not null) return Task.FromException<IReadOnlyList<VaultEntry>>(LoadError);
        return PendingLoad?.Task.WaitAsync(cancellationToken)
            ?? Task.FromResult<IReadOnlyList<VaultEntry>>([.. Entries]);
    }

    public Task SaveAsync(VaultEntry entry, CancellationToken cancellationToken)
    {
        if (SaveError is not null) return Task.FromException(SaveError);
        Saved.Add(entry);
        return Task.CompletedTask;
    }

    static VaultEntry Entry(
        int id, string title, string user, string website, string category,
        PasswordStrength strength, int ageDays, bool reused = false) =>
        new(id, title, user, website, category, strength, FixedTimeProvider.Today.AddDays(-ageDays), true, reused);
}

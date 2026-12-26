using Veylo.Services;
using Veylo.Sessions;
using Veylo.Vault;

// Headless windows and AwAUI state are tied to the thread that made them.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Veylo.Tests;

sealed class FixedTimeProvider : TimeProvider
{
    public static readonly DateOnly Today = new(2026, 6, 15);

    public override DateTimeOffset GetUtcNow() => new(Today, new TimeOnly(12, 0), TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

/// <summary>A vault whose contents a test sets and changes.</summary>
sealed class FakeVaultSource(string id = "one", string email = "alex@example.com") : IVaultSource
{
    public SavedAccount Account { get; } = new()
    {
        Id = id,
        Email = email,
        Environment = ServerEnvironment.Us,
        Kdf = new Veylo.Crypto.KdfConfig.Pbkdf2(600_000),
        ProtectedUserKey = "",
    };

    public List<VaultItem> Entries { get; } = [];

    public IReadOnlyList<VaultItem> Items => Entries;

    public IReadOnlyList<Grouping> Folders { get; init; } = [];

    public IReadOnlyList<Grouping> Organizations => [];

    public int HiddenCount => 0;

    public DateTimeOffset? LastSynced => null;

    public bool IsSyncing => false;

    public SyncProblem Problem { get; set; }

    public int Refreshes { get; private set; }

    /// <summary>What a refresh fails with, or null when it works.</summary>
    public Exception? Failure { get; init; }

    public event Action? Changed;

    public VaultItem Add(string name, string id, string? password = null) =>
        Add(new VaultItem
        {
            Id = id,
            AccountId = Account.Id,
            Name = name,
            Username = name.ToLowerInvariant() + "@example.com",
            Fields = password is null
                ? []
                : [ItemField.Of(FieldLabel.Password, password, secret: true, monospaced: true)],
        });

    public VaultItem Add(VaultItem item)
    {
        Entries.Add(item);
        return item;
    }

    public void Change() => Changed?.Invoke();

    public Task RefreshAsync()
    {
        Refreshes++;
        Change();
        return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

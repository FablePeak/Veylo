using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.Services;

/// <summary>One account's decoded vault: a signed-in session, or the made-up sample data.</summary>
public interface IVaultSource : IAsyncDisposable
{
    SavedAccount Account { get; }

    IReadOnlyList<VaultItem> Items { get; }

    IReadOnlyList<Grouping> Folders { get; }

    IReadOnlyList<Grouping> Organizations { get; }

    int HiddenCount { get; }

    DateTimeOffset? LastSynced { get; }

    bool IsSyncing { get; }

    SyncProblem Problem { get; }

    event Action? Changed;

    Task RefreshAsync();
}

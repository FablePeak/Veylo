using Veylo.Models;

namespace Veylo.Services;

public interface IVaultSource
{
    Task<IReadOnlyList<VaultEntry>> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(VaultEntry entry, CancellationToken cancellationToken);
}

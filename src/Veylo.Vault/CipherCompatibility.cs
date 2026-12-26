namespace Veylo.Vault;

/// <summary>Why a write was refused before any request: making it would lose or weaken data.</summary>
public closed record CompatibilityError
{
    /// <summary>An item type this client does not understand. It is read-only, its metadata too.</summary>
    public sealed record UnsupportedType(int Type) : CompatibilityError;

    /// <summary>An item with neither a name nor a blob this client can read, so none of its fields are known.</summary>
    public sealed record UnavailableFields : CompatibilityError;

    /// <summary>
    /// An attachment without a key of its own: it is encrypted with the item's key and would have to be uploaded again,
    /// so the item cannot be moved to an organization.
    /// </summary>
    public sealed record LegacyAttachment : CompatibilityError;

    /// <summary>
    /// The Send has a restriction this client cannot recreate (email, or a newer one). Saving it would drop the
    /// restriction.
    /// </summary>
    public sealed record ProtectedRestriction(int AuthType) : CompatibilityError;
}

public sealed class CompatibilityException(CompatibilityError error) : Exception($"Refused: {error}")
{
    public CompatibilityError Error { get; } = error;
}

/// <summary>
/// Items that may be written together. Every one is checked before the first request, so a batch with an item this
/// client does not understand changes nothing at all.
/// </summary>
public sealed class CipherBatch
{
    private CipherBatch(IReadOnlyList<string> ids) => Ids = ids;

    public IReadOnlyList<string> Ids { get; }

    /// <exception cref="CompatibilityException">One of the items is read-only.</exception>
    public static CipherBatch Require(IEnumerable<SyncResponse.Cipher> ciphers) =>
        Require(ciphers.Select(cipher => (cipher.Id, cipher.Type, cipher.HasFieldData)));

    /// <summary>The same from the three facts it needs, so that the ciphers need not be kept.</summary>
    /// <exception cref="CompatibilityException">One of the items is read-only.</exception>
    public static CipherBatch Require(IEnumerable<(string Id, int Type, bool HasFieldData)> items)
    {
        var ids = new List<string>();
        foreach (var (id, type, hasFieldData) in items)
        {
            CipherEditor.RequireSupportedType(type, hasFieldData);
            ids.Add(id);
        }

        return new CipherBatch(ids);
    }
}

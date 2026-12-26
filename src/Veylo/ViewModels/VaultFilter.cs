using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>What the sidebar shows in the list.</summary>
public closed record VaultFilter
{
    private VaultFilter()
    {
    }

    public sealed record AllItems : VaultFilter;

    public sealed record Favorites : VaultFilter;

    public sealed record OfKind(ItemKind Kind) : VaultFilter;

    /// <summary>A folder and the folders below it, by its path such as "Work/Servers".</summary>
    public sealed record InFolder(string Path) : VaultFilter;

    public sealed record NoFolder : VaultFilter;

    public sealed record InCollection(string Id) : VaultFilter;

    public sealed record Archive : VaultFilter;

    /// <summary>The items with a one-time code, shown with their codes instead of the list.</summary>
    public sealed record Codes : VaultFilter;

    public sealed record Trash : VaultFilter;

    public bool Matches(VaultItem item)
    {
        if (this is Trash) return item.IsDeleted;
        if (item.IsDeleted) return false;
        if (this is Archive) return item.IsArchived;
        if (item.IsArchived) return false;

        return this switch
        {
            AllItems => true,
            Favorites => item.Favorite,
            OfKind kind => item.Kind == kind.Kind,
            InFolder folder => item.FolderName is { } name
                && (name == folder.Path || name.StartsWith(folder.Path + "/", StringComparison.Ordinal)),
            NoFolder => item.FolderId is null,
            InCollection collection => item.CollectionIds.Contains(collection.Id),
            Codes => item.Totp is not null,
            Archive or Trash => false,
        };
    }
}

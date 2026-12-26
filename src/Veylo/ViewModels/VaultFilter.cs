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

    /// <summary>The Sends page, which shows no items.</summary>
    public sealed record Sends : VaultFilter;

    /// <summary>The generator page, which shows no items.</summary>
    public sealed record Generator : VaultFilter;

    /// <summary>The password health page, showing every issue or only one.</summary>
    public sealed record Watchtower(WatchtowerIssue? Only = null) : VaultFilter;

    public sealed record Trash : VaultFilter;

    /// <summary>A page of its own, without the item list and its search.</summary>
    public bool IsTool => this is Sends or Generator or Watchtower;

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
            Archive or Trash or Sends or Generator or Watchtower => false,
        };
    }
}

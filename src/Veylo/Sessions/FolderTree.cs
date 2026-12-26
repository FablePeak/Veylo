using Veylo.Vault;

namespace Veylo.Sessions;

/// <summary>A folder in the sidebar tree. "Work/Servers" nests under "Work"; a parent without a folder is virtual.</summary>
public sealed record FolderNode(
    string Path,
    string Name,
    /// <summary>The folders with this path: one per account that has it.</summary>
    IReadOnlyList<string> FolderIds,
    IReadOnlyList<FolderNode> Children)
{
    public static IReadOnlyList<FolderNode> Tree(IEnumerable<Grouping> folders)
    {
        var roots = new List<Builder>();
        foreach (var folder in folders)
        {
            var parts = folder.Name.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var level = roots;
            var path = "";
            for (var index = 0; index < parts.Length; index++)
            {
                path = index == 0 ? parts[0] : $"{path}/{parts[index]}";
                var node = level.Find(candidate => candidate.Path == path);
                if (node is null)
                {
                    node = new Builder(path, parts[index]);
                    level.Add(node);
                }

                if (index == parts.Length - 1)
                {
                    node.FolderIds.Add(folder.Id);
                }

                level = node.Children;
            }
        }

        return Sorted(roots);
    }

    private static IReadOnlyList<FolderNode> Sorted(List<Builder> nodes) =>
    [
        .. nodes.OrderBy(node => node.Name, VaultOrder.Names)
            .Select(node => new FolderNode(node.Path, node.Name, node.FolderIds, Sorted(node.Children))),
    ];

    private sealed record Builder(string Path, string Name)
    {
        public List<string> FolderIds { get; } = [];

        public List<Builder> Children { get; } = [];
    }
}

/// <summary>Scoping folders to the focused account, merging same names, and checking open paths.</summary>
public static class FolderScope
{
    public static IReadOnlyList<Grouping> Visible(IReadOnlyList<Grouping> folders, string? focusedAccountId) =>
        focusedAccountId is null ? folders : [.. folders.Where(folder => folder.AccountId == focusedAccountId)];

    public static IReadOnlyList<string> UniqueSortedNames(IEnumerable<Grouping> folders) =>
        [.. folders.Select(folder => folder.Name).Distinct(StringComparer.Ordinal).Order(VaultOrder.Names)];

    public static bool ContainsPath(string path, IEnumerable<Grouping> folders) =>
        folders.Any(folder => folder.Name == path || folder.Name.StartsWith(path + "/", StringComparison.Ordinal));
}

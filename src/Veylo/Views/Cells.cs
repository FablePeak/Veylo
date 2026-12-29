using AwAUI.UI;
using Veylo.Icons;
using Veylo.Search;
using Veylo.Vault;

namespace Veylo.Views;

/// <summary>
/// What the cells of the item list show, as plain elements: a cell of the grid is a component already, and one more in
/// each would be made anew for every row that scrolls into view.
/// </summary>
internal static class Cells
{
    public static Node Name(VaultItem item, IconStore? store, ServerEnvironment? environment, Computed<SearchLook>? look)
    {
        var cell = new Div
        {
            Class = "name-cell",
            Children =
            {
                Tiles.Item(item.Kind, item.Name, false, store, item.Host ?? "", environment),
                Found(item, SearchField.Name, look, item.Favorite ? "name" : "name no-star"),
            },
        };
        if (item.Favorite) cell.Children.Add(new Svg { Document = Icons.Document(IconName.Star, true), Class = "app-icon name-star" });
        return cell;
    }

    /// <summary>
    /// A text of the item, with what the search found in it marked. The look is read while the cell is built, not by the
    /// page: a row that stays in the list while one types changes its marks alone.
    /// </summary>
    public static Node Found(VaultItem? item, SearchField field, Computed<SearchLook>? look, string? style = null) =>
        new AwAUI.UI.Text(item is null ? "" : field.Of(item))
        {
            Class = style,
            HighlightSpans = look?.Value is { For: { } search } shown && item is not null
                ? SearchLook.Spans(search.Marks(item, field), shown.Dark)
                : null,
        };

    /// <summary>Only the folder's own name, as the sidebar shows where it lies.</summary>
    public static Node Folder(string path)
    {
        if (path.Length == 0) return new AwAUI.UI.Text("");
        return new Div
        {
            Class = "folder-cell",
            Children =
            {
                new Svg { Document = Icons.Tinted(IconName.Folder), Class = "app-icon" },
                new AwAUI.UI.Text(path[(path.LastIndexOf('/') + 1)..]),
            },
        };
    }
}

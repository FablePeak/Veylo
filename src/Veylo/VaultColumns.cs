using AwAUI.Controls.DataGrid;
using AwAUI.UI;
using Veylo.Search;
using Veylo.Text;
using Veylo.Views;
using Veylo.Vault;

namespace Veylo;

/// <summary>
/// Grid columns built from typed delegates. No string binding paths, so nothing here needs
/// reflection under NativeAOT. Each grid needs its own list: a column remembers its sort order.
/// </summary>
public static class VaultColumns
{
    public static IList<DataGridColumn> Create(
        AppText text, Func<VaultItem, Node>? cell = null, Computed<SearchLook>? look = null)
    {
        var names = StringComparer.Create(text.Culture, ignoreCase: true);
        return
        [
            Name(text, names, cell),
            Found(text.ColumnUserName, SearchField.Username, DataGridLength.Star(2.3), look, names),
            Found(text.ColumnWebsite, SearchField.Host, DataGridLength.Star(2), look, names),
            Folder(text, names, icon: cell is not null),
            Changed(text),
        ];
    }

    /// <summary>How many of the columns a list of this width has room for: all, all but the folder, or also but the website.</summary>
    public static int CountFor(double width) => width >= 570 ? 5 : width >= 440 ? 4 : 3;

    /// <summary>That many of the columns of <see cref="Create"/>. The same objects, so that each keeps its sort order.</summary>
    public static IList<DataGridColumn> Fit(IList<DataGridColumn> all, int count)
    {
        // Name, user name, website, folder, changed.
        IList<DataGridColumn> shown = count >= 5 ? all : count == 4 ? [all[0], all[1], all[2], all[4]] : [all[0], all[1], all[4]];
        // The list must not stay in an order that no heading shows or changes.
        foreach (var column in all)
        {
            if (!shown.Contains(column)) column.SortDirection = DataGridSortDirection.None;
        }

        return shown;
    }

    static DataGridColumn Name(AppText text, StringComparer names, Func<VaultItem, Node>? cell)
    {
        if (cell is null) return Text(text.ColumnName, item => item.Name, DataGridLength.Star(3.4), 120, names);

        return new DataGridTemplateColumn
        {
            Header = text.ColumnName,
            Width = DataGridLength.Star(3.4),
            MinWidth = 120,
            CellTemplate = row => row is VaultItem item ? cell(item) : new NameCell(),
            // The grid sorts by what this returns, and hands it to the comparer, never the row.
            ValueGetter = row => (row as VaultItem)?.Name,
            Comparer = names,
        };
    }

    /// <summary>A text that searching looks through: the cell marks what was found in it.</summary>
    static DataGridColumn Found(
        string header, SearchField field, DataGridLength width, Computed<SearchLook>? look, StringComparer comparer) =>
        new DataGridTemplateColumn
        {
            Header = header,
            Width = width,
            MinWidth = 80,
            CellTemplate = row => new FoundText { Item = row as VaultItem, Field = field, Look = look },
            ValueGetter = row => row is VaultItem item ? field.Of(item) : "",
            Comparer = comparer,
        };

    static DataGridColumn Folder(AppText text, StringComparer names, bool icon)
    {
        if (!icon) return Text(text.ColumnFolder, item => item.FolderName ?? "", DataGridLength.Star(2), 70, names);

        return new DataGridTemplateColumn
        {
            Header = text.ColumnFolder,
            Width = DataGridLength.Star(2),
            MinWidth = 70,
            CellTemplate = row => new FolderCell { Path = (row as VaultItem)?.FolderName ?? "" },
            // By the whole path, so that a folder stays beside the ones below it.
            ValueGetter = row => (row as VaultItem)?.FolderName ?? "",
            Comparer = names,
        };
    }

    static DataGridTextColumn Text(
        string header, Func<VaultItem, string> getter, DataGridLength width, double minWidth, StringComparer comparer)
    {
        var column = DataGridTextColumn.Create(header, getter);
        column.Width = width;
        column.MinWidth = minWidth;
        // The grid hands it the values of two cells, not their rows. Equal ones keep the order of the list.
        column.Comparer = comparer;
        return column;
    }

    static DataGridTextColumn Changed(AppText text)
    {
        var column = DataGridTextColumn.Create<VaultItem, DateTimeOffset?>(
            text.ColumnChanged,
            item => item.Revised,
            formatter: date => date is { } value ? value.ToLocalTime().ToString("d", text.Culture) : "");
        // The grid sizes its columns without its scroll bar, which lies over the end of the last one: room for both.
        column.Width = DataGridLength.Pixel(104);
        column.MinWidth = 104;
        return column;
    }
}

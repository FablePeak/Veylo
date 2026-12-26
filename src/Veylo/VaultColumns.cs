using AwAUI.Controls.DataGrid;
using AwAUI.UI;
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
    public static IList<DataGridColumn> Create(AppText text, Func<VaultItem, Node>? cell = null)
    {
        var names = StringComparer.Create(text.Culture, ignoreCase: true);
        return
        [
            Name(text, names, cell),
            Text(text.ColumnUserName, item => item.Username ?? "", DataGridLength.Star(2.3), 80, names),
            Text(text.ColumnWebsite, item => item.Host ?? "", DataGridLength.Star(2), 80, names),
            Text(text.ColumnFolder, item => item.FolderName ?? "", DataGridLength.Star(2), 70, names),
            Changed(text),
        ];
    }

    /// <summary>How many of the columns a list of this width has room for: all, all but the folder, or also but the website.</summary>
    public static int CountFor(double width) => width >= 570 ? 5 : width >= 450 ? 4 : 3;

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
        if (cell is null) return Text(text.ColumnName, item => item.Name, DataGridLength.Star(3), 120, names);

        return new DataGridTemplateColumn
        {
            Header = text.ColumnName,
            Width = DataGridLength.Star(3),
            MinWidth = 120,
            CellTemplate = row => row is VaultItem item ? cell(item) : new NameCell(),
            Comparer = Comparer<object?>.Create((a, b) =>
                names.Compare((a as VaultItem)?.Name ?? "", (b as VaultItem)?.Name ?? "")),
        };
    }

    static DataGridTextColumn Text(
        string header, Func<VaultItem, string> getter, DataGridLength width, double minWidth, StringComparer comparer)
    {
        var column = DataGridTextColumn.Create(header, getter);
        column.Width = width;
        column.MinWidth = minWidth;
        column.Comparer = Comparer<object?>.Create((a, b) =>
            comparer.Compare(a is VaultItem x ? getter(x) : "", b is VaultItem y ? getter(y) : ""));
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

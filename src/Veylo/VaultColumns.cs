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
            Text(text.ColumnUserName, item => item.Username ?? "", DataGridLength.Star(2), 100, names),
            Text(text.ColumnWebsite, item => item.Host ?? "", DataGridLength.Star(2), 100, names),
            Text(text.ColumnFolder, item => item.FolderName ?? "", DataGridLength.Star(2), 80, names),
            Changed(text),
        ];
    }

    static DataGridColumn Name(AppText text, StringComparer names, Func<VaultItem, Node>? cell)
    {
        if (cell is null) return Text(text.ColumnName, item => item.Name, DataGridLength.Star(3), 140, names);

        return new DataGridTemplateColumn
        {
            Header = text.ColumnName,
            Width = DataGridLength.Star(3),
            MinWidth = 140,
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
        column.Width = DataGridLength.Pixel(100);
        column.MinWidth = 90;
        return column;
    }
}

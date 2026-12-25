using System.Globalization;
using AwAUI.Controls.DataGrid;
using Veylo.Models;

namespace Veylo;

/// <summary>
/// Grid columns built from typed delegates. No string binding paths, so nothing here needs
/// reflection under NativeAOT. Each grid needs its own list: a column remembers its sort order.
/// </summary>
public static class VaultColumns
{
    public static IList<DataGridColumn> Create(DateOnly today) =>
    [
        Text("Title", e => e.Title, DataGridLength.Star(2), 140),
        Text("User name", e => e.UserName, DataGridLength.Star(2), 140),
        Text("Website", e => e.Website, DataGridLength.Star(3), 180),
        Text("Category", e => e.Category, DataGridLength.Pixel(110), 90),
        Text("Strength", e => e.Strength, DataGridLength.Pixel(90), 70),
        Text("Changed", e => e.ChangedOn, DataGridLength.Pixel(100), 90,
            date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        Text("Age (days)", e => e.AgeInDays(today), DataGridLength.Pixel(90), 70),
        TwoFactor(),
        Text("Issues", e => e.DescribeIssues(today), DataGridLength.Pixel(150), 100),
    ];

    static DataGridTextColumn Text<TValue>(
        string header,
        Func<VaultEntry, TValue> getter,
        DataGridLength width,
        double minWidth,
        Func<TValue, string>? formatter = null)
    {
        var column = DataGridTextColumn.Create(header, getter, formatter: formatter);
        column.Width = width;
        column.MinWidth = minWidth;
        return column;
    }

    static DataGridCheckBoxColumn TwoFactor()
    {
        var column = DataGridCheckBoxColumn.Create<VaultEntry>("2FA", e => e.HasTwoFactor);
        column.Width = DataGridLength.Pixel(56);
        return column;
    }
}

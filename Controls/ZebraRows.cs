using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Controls;

/// <summary>
/// Stripes a table (<see cref="TreeDataGrid"/>) like <c>ListBox.Zebra</c>: every second row gets the <c>ZebraOdd</c> class, set when
/// the row is prepared (rows are reused as the table scrolls, so a style on the row's position would stripe the wrong rows). The view
/// styles <c>TreeDataGridRow.ZebraOdd</c>; a group header row keeps its own bar.
/// </summary>
public static class ZebraRows
{
    public const string OddClass = "ZebraOdd";

    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<TreeDataGrid, bool>("IsEnabled", typeof(ZebraRows));

    static ZebraRows()
    {
        IsEnabledProperty.Changed.AddClassHandler<TreeDataGrid>((grid, e) =>
        {
            grid.RowPrepared -= OnRowPrepared;
            if (e.NewValue is true) grid.RowPrepared += OnRowPrepared;
        });
    }

    public static bool GetIsEnabled(TreeDataGrid grid) => grid.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(TreeDataGrid grid, bool value) => grid.SetValue(IsEnabledProperty, value);

    private static void OnRowPrepared(object? sender, TreeDataGridRowEventArgs e) => e.Row.Classes.Set(OddClass, e.RowIndex % 2 == 1);
}

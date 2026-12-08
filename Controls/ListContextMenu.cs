using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Olympus_2.Controls;

/// <summary>
///     List context menu: the right-click menu on a list's rows runs the commands of the list's toolbar buttons, so the row
///     it acts on must be the selected one. Whether a list selects on a right press depends on the control and its version
///     (TreeDataGrid 12.0.0.7 does, a list in Toggle mode may not), so set <c>controls:ListContextMenu.SelectsRow="True"</c>
///     on every list (TreeDataGrid or ListBox) that has a <c>ContextMenu</c>: a right press on a row selects that row first
///     (a row already selected keeps the selection), and the menu then opens for it. A right press on a header or the
///     empty area under the rows changes nothing.
/// </summary>
public sealed class ListContextMenu : AvaloniaObject
{
    public static readonly AttachedProperty<bool> SelectsRowProperty =
        AvaloniaProperty.RegisterAttached<ListContextMenu, Control, bool>("SelectsRow");

    static ListContextMenu()
    {
        SelectsRowProperty.Changed.AddClassHandler<Control>((owner, e) =>
        {
            // Tunnel: the row is selected before the grid or list sees the press (and before the menu opens on release).
            owner.RemoveHandler(InputElement.PointerPressedEvent, OnPointerPressed);
            if (e.NewValue is true)
                owner.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel, true);
        });
    }

    private ListContextMenu()
    {
    }

    public static bool GetSelectsRow(Control owner) => owner.GetValue(SelectsRowProperty);
    public static void SetSelectsRow(Control owner, bool value) => owner.SetValue(SelectsRowProperty, value);

    private static void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control owner || !e.GetCurrentPoint(owner).Properties.IsRightButtonPressed) return;
        SelectRowAt(owner, e.Source as Visual);
    }

    /// <summary>
    ///     Selects the grid row or list item that <paramref name="source" /> is in, inside <paramref name="owner" />, unless
    ///     it is already selected. True when the source was on a row.
    /// </summary>
    internal static bool SelectRowAt(Control owner, Visual? source)
    {
        for (var visual = source; visual is not null; visual = visual.GetVisualParent())
        {
            switch (visual)
            {
                case TreeDataGridRow row:
                    SelectGridRow(row);
                    return true;
                case ListBoxItem item:
                    if (!item.IsSelected && ItemsControl.ItemsControlFromItemContainer(item) is ListBox list)
                        list.SelectedIndex = list.IndexFromContainer(item);
                    return true;
            }

            if (ReferenceEquals(visual, owner)) break;
        }

        return false;
    }

    private static void SelectGridRow(TreeDataGridRow row)
    {
        if (row.IsSelected || row.FindAncestorOfType<TreeDataGrid>() is not { Rows: { } rows, RowSelection: { } selection })
            return;
        if (row.RowIndex < 0 || row.RowIndex >= rows.Count) return;
        selection.SelectedIndex = rows.RowIndexToModelIndex(row.RowIndex);
    }
}

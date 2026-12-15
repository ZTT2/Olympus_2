using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

// Fill down and fill series in a Data Entry table (QOL Q51): Ctrl+D and the fill handle. The fill itself is InputPageViewModel.FillColumn.
public partial class InputPageEntryView
{
    private PageCellViewModel? _fillOrigin;
    private int _fillTargetRow;

    private void HookFill()
    {
        AddHandler(PointerPressedEvent, OnFillPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnFillMoved, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnFillReleased, RoutingStrategies.Tunnel);
    }

    /// <summary>Ctrl+D: the cell gets the value (or the next in the series) from the cells above it; focus moves down so a second press goes on.</summary>
    private bool TryFillDown(InputPageViewModel page, PageTableViewModel? table, PageKey key, PageCellViewModel cell)
    {
        if (table is null || key.Row is not { } row || row < 2) return false;
        var column = table.Definition.Columns.FirstOrDefault(c => c.Id == key.Column);
        if (column is null || !cell.CanEdit) return false;
        if (page.FillColumn(table.Definition, column, row - 1, row) > 0 && row < table.Rows.Count)
            Dispatcher.UIThread.Post(() => FocusCell(table.Rows[row].Cells[table.Definition.Columns.IndexOf(column)]));
        return true;
    }

    private void OnFillPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is not Border border || !border.Classes.Contains("FillHandle") || border.DataContext is not PageCellViewModel cell) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _fillOrigin = cell;
        _fillTargetRow = 0;
        e.Pointer.Capture(border);
        e.Handled = true;
    }

    private void OnFillMoved(object? sender, PointerEventArgs e)
    {
        if (_fillOrigin is null || DataContext is not InputPageViewModel page) return;
        _fillTargetRow = CellUnder(page, e.GetPosition(this)) is { } hit && Same(page, _fillOrigin, hit) ? hit.Row : 0;
    }

    private void OnFillReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_fillOrigin is not { } origin) return;
        _fillOrigin = null;
        e.Pointer.Capture(null);
        if (DataContext is not InputPageViewModel page) return;
        var target = CellUnder(page, e.GetPosition(this)) is { } hit && Same(page, origin, hit) ? hit.Row : _fillTargetRow;
        var from = Locate(page, origin);
        if (from.Table is null || from.Row is not { } row || target <= row) return;
        var column = from.Table.Definition.Columns[from.Column - 1];
        page.FillColumn(from.Table.Definition, column, row, target);
        e.Handled = true;
    }

    private (PageCellViewModel Cell, int Row)? CellUnder(InputPageViewModel page, Point point)
    {
        if (this.InputHitTest(point) is not Visual visual || Field(visual)?.DataContext is not PageCellViewModel cell) return null;
        return Locate(page, cell).Row is { } row ? (cell, row) : null;
    }

    private bool Same(InputPageViewModel page, PageCellViewModel origin, (PageCellViewModel Cell, int Row) hit)
    {
        var a = Locate(page, origin);
        var b = Locate(page, hit.Cell);
        return a.Table is not null && ReferenceEquals(a.Table, b.Table) && a.Column == b.Column;
    }
}

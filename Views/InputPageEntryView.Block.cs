using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Lists;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

// Block selection in a Data Entry table (QOL Q4, Q51): click, Shift+click or drag over cells; the statistics bar shows the numbers in the block,
// Ctrl+C copies it as a table and Ctrl+D fills it down. The rectangle, rows and figures are the shared CellBlock.
public partial class InputPageEntryView
{
    private PageTableViewModel? _blockTable;
    private (int Row, int Column)? _blockAnchor;
    private CellBlock? _block;
    private bool _blockDragging;

    /// <summary>The block now selected (rows and columns from 0), or null; for tests.</summary>
    internal CellBlock? Block => _block;

    private void HookBlock()
    {
        // Registered before the cell key handler, so Ctrl+C, Ctrl+D and Esc on a block come first.
        AddHandler(KeyDownEvent, OnBlockKeyDown, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, (_, _) => ClearBlock(), RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnBlockPressed, RoutingStrategies.Tunnel, true);
        AddHandler(PointerMovedEvent, OnBlockMoved, RoutingStrategies.Tunnel, true);
        AddHandler(PointerReleasedEvent, (_, _) => _blockDragging = false, RoutingStrategies.Tunnel, true);
    }

    private static bool IsCellControl(Control c) =>
        c.DataContext is PageCellViewModel && (c is TextBox or ComboBox || c is TextBlock t && t.Classes.Contains("PageCalculated"));

    private (PageTableViewModel Table, int Row, int Column)? CellOf(Visual? source)
    {
        if (DataContext is not InputPageViewModel page || source?.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(IsCellControl) is not { } control) return null;
        var (table, row, column) = Locate(page, (PageCellViewModel)control.DataContext!);
        return table is null || row is null || column < 1 ? null : (table, row.Value - 1, column - 1);
    }

    private void OnBlockPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Border border && border.Classes.Contains("FillHandle")) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var hit = CellOf(e.Source as Visual);
        if (hit is null) { ClearBlock(); return; }
        var (table, row, column) = hit.Value;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && _blockAnchor is { } anchor && ReferenceEquals(_blockTable, table))
        {
            SetBlock(table, CellBlock.Between(anchor, (row, column)));
            e.Handled = true;
            return;
        }

        _blockTable = table;
        _blockAnchor = (row, column);
        _blockDragging = true;
        ClearBlock(keepAnchor: true);
    }

    private void OnBlockMoved(object? sender, PointerEventArgs e)
    {
        if (!_blockDragging || _blockAnchor is not { } anchor || _blockTable is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (CellOf(this.InputHitTest(e.GetPosition(this)) as Visual) is not { } hit || !ReferenceEquals(hit.Table, _blockTable)) return;
        // A drag inside the one cell stays a text selection.
        if ((hit.Row, hit.Column) == anchor && _block is null) return;
        SetBlock(_blockTable, CellBlock.Between(anchor, (hit.Row, hit.Column)));
    }

    private string? BlockText(int row, int column) =>
        _blockTable is { } t && row >= 0 && row < t.Rows.Count && column >= 0 && column < t.Rows[row].Cells.Count ? t.Rows[row].Cells[column].Text : null;

    private void SetBlock(PageTableViewModel table, CellBlock block)
    {
        _blockTable = table;
        _block = block.IsBlock ? block : null;
        if (_block is not null) ClearTextSelection();
        ApplyBlock();
        BlockStats.Show(_block?.Statistics(BlockText), "Block");
    }

    private void ClearTextSelection()
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox box) box.ClearSelection();
    }

    internal void ClearBlock(bool keepAnchor = false)
    {
        if (!keepAnchor) { _blockAnchor = null; _blockDragging = false; }
        if (_block is null && !BlockStats.IsVisible) return;
        _block = null;
        ApplyBlock();
        BlockStats.Show((ListStatistics?)null);
    }

    private void ApplyBlock()
    {
        foreach (var control in this.GetVisualDescendants().OfType<Control>().Where(IsCellControl))
        {
            var cell = (PageCellViewModel)control.DataContext!;
            var inBlock = false;
            if (_block is { } b && DataContext is InputPageViewModel page)
            {
                var (table, row, column) = Locate(page, cell);
                inBlock = ReferenceEquals(table, _blockTable) && row is not null && b.Contains(row.Value - 1, column - 1);
            }

            control.Classes.Set("BlockSelected", inBlock);
        }
    }

    private void OnBlockKeyDown(object? sender, KeyEventArgs e)
    {
        if (_block is not { } block || _blockTable is not { } table) return;
        if (e.Key == Key.Escape) { ClearBlock(); e.Handled = true; return; }
        if (e.KeyModifiers != KeyModifiers.Control) return;
        if (e.Key == Key.C)
        {
            e.Handled = true;
            _ = CopyBlockAsync(table, block);
        }
        else if (e.Key == Key.D && DataContext is InputPageViewModel { IsReadOnly: false } page)
        {
            e.Handled = true;
            var columns = Enumerable.Range(block.Column1, block.ColumnCount).Select(c => table.Definition.Columns[c]);
            page.FillBlock(table.Definition, columns, block.Row1 + 1, block.Row2 + 1);
            BlockStats.Show(block.Statistics(BlockText), "Block");
        }
    }

    private async Task CopyBlockAsync(PageTableViewModel table, CellBlock block)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        var headers = Enumerable.Range(block.Column1, block.ColumnCount).Select(c => table.Definition.Columns[c].Label ?? table.Definition.Columns[c].Id).ToList();
        var list = ListSnapshot.Of(table.Label, headers, block.Rows(BlockText));
        await ListTools.CopyToClipboardAsync(clipboard, list);
        if (DataContext is InputPageViewModel page) page.Toast = ListClipboardText.CopiedText(list.Rows.Count);
    }
}

public partial class InputPageEntryView
{
    /// <summary>Selects <paramref name="block"/> as a drag would (for tests).</summary>
    internal void SelectBlockForTest(PageTableViewModel table, CellBlock block)
    {
        _blockTable = table;
        _blockAnchor = (block.Row1, block.Column1);
        SetBlock(table, block);
    }
}

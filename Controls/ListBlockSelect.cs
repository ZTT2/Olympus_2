using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Models.Lists;

namespace Olympus_2.Controls;

/// <summary>
/// Block selection for a list that is not a grid control, such as the Performance averages (QOL Q4): click, Shift+click or drag over
/// the cells of its rows (a <see cref="TextBlock"/> in the row's <see cref="Grid"/> column) and the <see cref="ListStatsBar"/> shows the
/// figures of the numbers in the block. Esc clears it; Ctrl+C copies the block as a table with the column headers when the list gives them.
/// </summary>
public sealed class ListBlockSelect : AvaloniaObject
{
    public static readonly AttachedProperty<ListStatsBar?> StatsBarProperty =
        AvaloniaProperty.RegisterAttached<ListBlockSelect, ItemsControl, ListStatsBar?>("StatsBar");

    /// <summary>The names of the columns, in Grid column order, for Copy. Optional: without it the header row above the list gives them.</summary>
    public static readonly AttachedProperty<IReadOnlyList<string>?> HeadersProperty =
        AvaloniaProperty.RegisterAttached<ListBlockSelect, ItemsControl, IReadOnlyList<string>?>("Headers");

    private static readonly AttachedProperty<Session?> SessionProperty =
        AvaloniaProperty.RegisterAttached<ListBlockSelect, ItemsControl, Session?>("Session");

    public static ListStatsBar? GetStatsBar(ItemsControl list) => list.GetValue(StatsBarProperty);
    public static void SetStatsBar(ItemsControl list, ListStatsBar? value) => list.SetValue(StatsBarProperty, value);
    public static IReadOnlyList<string>? GetHeaders(ItemsControl list) => list.GetValue(HeadersProperty);
    public static void SetHeaders(ItemsControl list, IReadOnlyList<string>? value) => list.SetValue(HeadersProperty, value);

    static ListBlockSelect() =>
        StatsBarProperty.Changed.AddClassHandler<ItemsControl>((list, e) =>
        {
            if (e.NewValue is null || list.GetValue(SessionProperty) is not null) return;
            var session = new Session(list);
            list.SetValue(SessionProperty, session);
            list.AddHandler(InputElement.PointerPressedEvent, session.OnPressed, RoutingStrategies.Tunnel, true);
            list.AddHandler(InputElement.PointerMovedEvent, session.OnMoved, RoutingStrategies.Tunnel, true);
            list.AddHandler(InputElement.KeyDownEvent, session.OnKeyDown, RoutingStrategies.Tunnel);
        });

    /// <summary>The block now selected in <paramref name="list"/> (for tests).</summary>
    internal static CellBlock? BlockOf(ItemsControl list) => list.GetValue(SessionProperty)?.Block;

    /// <summary>The column names Copy puts above a block of <paramref name="list"/> (for tests).</summary>
    internal static IReadOnlyDictionary<int, string>? HeaderNamesOf(ItemsControl list) => list.GetValue(SessionProperty)?.HeaderNames;

    internal sealed class Session(ItemsControl list)
    {
        private (int Row, int Column)? _anchor;
        public CellBlock? Block { get; private set; }

        public void OnPressed(object? sender, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(list).Properties.IsLeftButtonPressed) return;
            if ((e.Source as Visual)?.FindAncestorOfType<Button>(true) is not null) return;
            var hit = CellAt(e.Source as Visual);
            if (hit is null) { Clear(); return; }
            _anchor = e.KeyModifiers.HasFlag(KeyModifiers.Shift) && _anchor is not null ? _anchor : hit;
            Set(CellBlock.Between(_anchor.Value, hit.Value));
            // Esc and Ctrl+C reach the list only when it has the focus; a ListBox gives it to the row itself.
            if (list is not ListBox) { list.Focusable = true; list.Focus(); }
        }

        public void OnMoved(object? sender, PointerEventArgs e)
        {
            if (_anchor is null || !e.GetCurrentPoint(list).Properties.IsLeftButtonPressed) return;
            var hit = CellAt(list.InputHitTest(e.GetPosition(list)) as Visual);
            if (hit is not null) Set(CellBlock.Between(_anchor.Value, hit.Value));
        }

        public void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (Block is not { } block) return;
            if (e.Key == Key.Escape) { Clear(); e.Handled = true; }
            else if (e.Key == Key.C && e.KeyModifiers == KeyModifiers.Control && block.IsBlock)
            {
                e.Handled = true;
                _ = CopyAsync(block);
            }
        }

        private async System.Threading.Tasks.Task CopyAsync(CellBlock block)
        {
            if (TopLevel.GetTopLevel(list)?.Clipboard is not { } clipboard) return;
            var headers = GetHeaders(list);
            var above = headers is null ? HeaderTexts() : null;
            var names = Enumerable.Range(block.Column1, block.ColumnCount)
                .Select(c => headers is not null && c < headers.Count ? headers[c] : above?.GetValueOrDefault(c) ?? $"Column {c + 1}").ToList();
            var snapshot = ListSnapshot.Of(Avalonia.Automation.AutomationProperties.GetName(list) is { Length: > 0 } n ? n : "List", names, block.Rows(TextAt));
            await ListTools.CopyToClipboardAsync(clipboard, snapshot);
            Olympus_2.Services.UserNotices.Info("Copy", ListClipboardText.CopiedText(snapshot.Rows.Count));
        }

        /// <summary>The texts of the header row: the nearest grid with several columns that stands before the list in one of its parent panels.</summary>
        private Dictionary<int, string> HeaderTexts()
        {
            Visual inside = list;
            foreach (var parent in list.GetVisualAncestors().Take(8))
            {
                if (parent is Panel panel)
                {
                    var at = panel.Children.IndexOf((Control)inside);
                    var header = panel.Children.Take(Math.Max(at, 0)).OfType<Grid>().LastOrDefault(g => g.ColumnDefinitions.Count > 1);
                    if (header is not null)
                        return Cells(header).Where(c => !string.IsNullOrWhiteSpace(c.Text.Text)).GroupBy(c => c.Column).ToDictionary(g => g.Key, g => g.First().Text.Text!);
                }

                inside = parent;
            }

            return [];
        }

        /// <summary>The column names Copy puts above the block (for tests).</summary>
        internal IReadOnlyDictionary<int, string> HeaderNames => HeaderTexts();

        private void Set(CellBlock block)
        {
            Block = block;
            Highlight();
            GetStatsBar(list)?.Show(block.IsBlock ? block.Statistics(TextAt) : null, "Block");
        }

        public void Clear()
        {
            Block = null;
            _anchor = null;
            Highlight();
            GetStatsBar(list)?.Show((ListStatistics?)null);
        }

        private void Highlight()
        {
            var rows = Rows();
            for (var r = 0; r < rows.Count; r++)
                foreach (var (column, text) in Cells(rows[r]))
                    text.Classes.Set("BlockSelected", Block is { IsBlock: true } b && b.Contains(r, column));
        }

        private List<Grid> Rows() => list.GetVisualDescendants().OfType<Grid>().Where(g => g.ColumnDefinitions.Count > 1 && IsRowGrid(g)).ToList();

        /// <summary>A row's grid: the outermost grid of an item (its parent chain reaches the list through a presenter, not another grid).</summary>
        private bool IsRowGrid(Grid grid) => grid.GetVisualAncestors().TakeWhile(a => !ReferenceEquals(a, list)).OfType<Grid>().All(g => g.ColumnDefinitions.Count <= 1);

        private static IEnumerable<(int Column, TextBlock Text)> Cells(Grid row)
        {
            foreach (var child in row.Children)
            {
                var text = child as TextBlock ?? child.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();
                if (text is not null) yield return (Grid.GetColumn(child), text);
            }
        }

        private (int Row, int Column)? CellAt(Visual? source)
        {
            if (source is null) return null;
            var grid = source.GetSelfAndVisualAncestors().OfType<Grid>().Where(g => g.ColumnDefinitions.Count > 1 && IsRowGrid(g)).FirstOrDefault();
            if (grid is null) return null;
            var child = source.GetSelfAndVisualAncestors().FirstOrDefault(v => ReferenceEquals(v.GetVisualParent(), grid)) as Control;
            if (child is null) return null;
            var rows = Rows();
            var row = rows.IndexOf(grid);
            return row < 0 ? null : (row, Grid.GetColumn(child));
        }

        private string? TextAt(int row, int column)
        {
            var rows = Rows();
            if (row < 0 || row >= rows.Count) return null;
            foreach (var (c, text) in Cells(rows[row]))
                if (c == column) return text.Text;
            return null;
        }
    }
}

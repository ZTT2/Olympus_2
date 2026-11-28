using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
namespace Olympus_2.Views;

/// <summary>The page editor (E§4.3). The buttons and the text boxes whose edit needs an index or a refusal message call the view model methods from here.</summary>
public partial class PageEditorView : UserControl
{
    public PageEditorView() => InitializeComponent();

    private PageEditorViewModel? Editor => DataContext as PageEditorViewModel;

    // ----- page, tables, cells -----

    private void OnPageNameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || Editor is not { } editor) return;
        if (string.IsNullOrWhiteSpace(box.Text) || box.Text == editor.Page.Name) { box.Text = editor.Page.Name; return; }
        if (editor.Rename(null, null, box.Text) is not null) box.Text = editor.Page.Name;
    }

    private void OnAddTable(object? sender, RoutedEventArgs e) => Editor?.AddTable();
    private void OnAddOpenTable(object? sender, RoutedEventArgs e) => Editor?.AddTable(true);

    private void OnAddCell(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string kind }) Editor?.AddCell(kind);
    }

    private void OnCellLabelLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: PageCellEditorViewModel cell } box || Editor is not { } editor) return;
        if (string.IsNullOrWhiteSpace(box.Text) || box.Text == cell.Label) { box.Text = cell.Label; return; }
        if (editor.Rename(null, cell.Id, box.Text) is not null) box.Text = cell.Label;
    }

    // ----- columns -----

    private void OnRemoveColumn(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: PageColumnEditorViewModel column } control && TableOf(control) is { } table) table.RemoveColumn(column.Id);
    }

    // ----- fixed row labels -----

    private void OnAddRowLabel(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { Parent: Panel panel } control || TableOf(control) is not { } table) return;
        if (panel.Children.OfType<TextBox>().FirstOrDefault() is not { } box) return;
        if (table.AddRowLabel(box.Text ?? string.Empty)) box.Text = string.Empty;
    }

    private void OnRemoveRowLabel(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control && TableOf(control) is { } table && IndexOf(control) is var index and >= 0) table.RemoveRowLabel(index);
    }

    private void OnRowLabelLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: string old } box || TableOf(box) is not { } table || IndexOf(box) < 0) return;
        if (box.Text == old) return;
        if (!table.SetRowLabel(IndexOf(box), box.Text ?? string.Empty)) box.Text = old;
    }

    // ----- choice items -----

    private void OnAddItem(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { Parent: Panel panel } control || ColumnOf(control) is not { } column) return;
        if (panel.Children.OfType<TextBox>().FirstOrDefault() is not { } box) return;
        if (column.AddItem(box.Text ?? string.Empty)) box.Text = string.Empty;
    }

    private void OnRemoveItem(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control && ColumnOf(control) is { } column && IndexOf(control) is var index and >= 0) column.RemoveItem(index);
    }

    private void OnItemLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: string old } box || ColumnOf(box) is not { } column || IndexOf(box) < 0) return;
        if (box.Text == old) return;
        if (!column.RenameItem(IndexOf(box), box.Text ?? string.Empty)) box.Text = old;
    }

    // ----- defaults -----

    private void OnDefaultLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: string old } box || ColumnOf(box) is not { } column || IndexOf(box) < 0) return;
        if ((box.Text ?? string.Empty) == old) return;
        if (!column.SetDefault(IndexOf(box), box.Text)) box.Text = old;
    }

    // ----- meter file mapping -----

    private void OnImportAliasLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: ImportAlias alias } box || TableOf(box) is not { } table) return;
        if ((box.Text ?? string.Empty) == alias.Names) return;
        if (!table.SetImportAliases(alias.ColumnId, box.Text)) box.Text = alias.Names;
    }

    // ----- layer: Revert To Base -----

    private void OnRevertPage(object? sender, RoutedEventArgs e) => Editor?.RevertToBase(null, null);

    private void OnRevertRemoved(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not RemovedItem item) return;
        if (item.TableId is not null) Editor?.RevertToBase(item.TableId, null);
        else Editor?.RevertToBase(null, item.CellId);
    }

    // ----- card menus (finding 30): one Add menu and one "⋯" menu per card, filled each time they open -----

    private void OnTableAddMenuOpening(object? sender, EventArgs e)
    {
        if (sender is MenuFlyout menu && menu.Target?.DataContext is PageTableEditorViewModel table) Fill(menu, TableAddMenu(table));
    }

    private void OnTableMoreMenuOpening(object? sender, EventArgs e)
    {
        if (sender is MenuFlyout menu && menu.Target?.DataContext is PageTableEditorViewModel table) Fill(menu, TableMoreMenu(table));
    }

    private void OnCellMoreMenuOpening(object? sender, EventArgs e)
    {
        if (sender is MenuFlyout menu && menu.Target?.DataContext is PageCellEditorViewModel cell) Fill(menu, CellMoreMenu(cell));
    }

    private static void Fill(MenuFlyout menu, IEnumerable<Control> items)
    {
        menu.Items.Clear();
        foreach (var item in items) menu.Items.Add(item);
    }

    /// <summary>The Add menu of a table card: the four column kinds, then the meter file mapping while the table has none.</summary>
    public static IReadOnlyList<Control> TableAddMenu(PageTableEditorViewModel table)
    {
        var items = new List<Control>
        {
            Item("Add reading column", table.AddColumnOfKindCommand, PageColumn.Reading),
            Item("Add calculated column", table.AddColumnOfKindCommand, PageColumn.Calculated),
            Item("Add choice column", table.AddColumnOfKindCommand, PageColumn.Choice),
            Item("Add text column", table.AddColumnOfKindCommand, PageColumn.Text),
        };
        if (!table.HasImport)
        {
            items.Add(new Separator());
            items.Add(Item("Add meter file mapping", table.AddMeterFileMappingCommand));
        }
        return items;
    }

    /// <summary>
    /// The "⋯" menu of a table card: in a layer, Revert to base for the table and for each column (the targets the old
    /// per-table and per-column buttons had); then, after a separator, Remove meter file mapping (while there is one) and Remove table.
    /// </summary>
    public static IReadOnlyList<Control> TableMoreMenu(PageTableEditorViewModel table)
    {
        var items = new List<Control>();
        if (table.IsLayer)
        {
            items.Add(Item("Revert table to base", table.RevertTableToBaseCommand));
            foreach (var column in table.LayerColumns)
                items.Add(Item($"Revert column \u201C{column.Label}\u201D to base", table.RevertColumnToBaseCommand, column));
            items.Add(new Separator());
        }
        if (table.HasImport) items.Add(Item("Remove meter file mapping", table.RemoveMeterFileMappingCommand, tip: UndoTip("Remove meter file mapping")));
        items.Add(Item("Remove table", table.RemoveTableCommand, tip: UndoTip("Remove table"), destructive: true));
        return items;
    }

    /// <summary>The "⋯" menu of a page cell card: Revert to base in a layer, then Remove cell.</summary>
    public static IReadOnlyList<Control> CellMoreMenu(PageCellEditorViewModel cell)
    {
        var items = new List<Control>();
        if (cell.IsLayer)
        {
            items.Add(Item("Revert cell to base", cell.RevertCellToBaseCommand));
            items.Add(new Separator());
        }
        items.Add(Item("Remove cell", cell.RemoveCellCommand, tip: UndoTip("Remove cell"), destructive: true));
        return items;
    }

    private static string UndoTip(string action) => action + " (Ctrl+Z to undo)";

    private static MenuItem Item(string header, System.Windows.Input.ICommand command, object? parameter = null, string? tip = null, bool destructive = false)
    {
        var item = new MenuItem { Header = header, Command = command, CommandParameter = parameter };
        if (tip is not null) ToolTip.SetTip(item, tip);
        if (destructive) item.Classes.Add("Destructive");
        return item;
    }

    // ----- helpers -----

    private static PageTableEditorViewModel? TableOf(Control control) =>
        control.GetVisualAncestors().OfType<Control>().Select(c => c.DataContext).OfType<PageTableEditorViewModel>().FirstOrDefault();

    private static PageColumnEditorViewModel? ColumnOf(Control control) =>
        control.GetVisualAncestors().OfType<Control>().Select(c => c.DataContext).OfType<PageColumnEditorViewModel>().FirstOrDefault();

    /// <summary>The position of the item that holds <paramref name="control"/> in the nearest items list above it, or -1.</summary>
    private static int IndexOf(Control control)
    {
        if (control.GetVisualAncestors().OfType<ItemsControl>().FirstOrDefault() is not { } list) return -1;
        for (var i = 0; i < list.ItemCount; i++)
            if (list.ContainerFromIndex(i) is Visual container && (ReferenceEquals(container, control) || container.IsVisualAncestorOf(control))) return i;
        return -1;
    }
}

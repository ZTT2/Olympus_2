using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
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
        if (sender is not TextBox box || Editor is not { } editor || box.Text is not { Length: > 0 } text || text == editor.Page.Name) return;
        if (editor.Rename(null, null, null, text) is not null) box.Text = editor.Page.Name;
    }

    private void OnAddTable(object? sender, RoutedEventArgs e) => Editor?.AddTable();
    private void OnAddOpenTable(object? sender, RoutedEventArgs e) => Editor?.AddTable(true);

    private void OnRemoveTable(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PageTableEditorViewModel table) Editor?.RemoveTable(table.Id);
    }

    private void OnAddCell(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string kind }) Editor?.AddCell(kind);
    }

    private void OnRemoveCell(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PageCellEditorViewModel cell) Editor?.RemoveCell(cell.Id);
    }

    private void OnCellLabelLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: PageCellEditorViewModel cell } box || Editor is not { } editor) return;
        if (string.IsNullOrWhiteSpace(box.Text) || box.Text == cell.Label) { box.Text = cell.Label; return; }
        if (editor.Rename(null, cell.Id, null, box.Text) is not null) box.Text = cell.Label;
    }

    // ----- columns -----

    private void OnAddColumn(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string kind } control && TableOf(control) is { } table) table.AddColumn(kind);
    }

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

    private void OnAddImportMapping(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control) TableOf(control)?.AddImportMapping();
    }

    private void OnRemoveImportMapping(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control) TableOf(control)?.RemoveImportMapping();
    }

    private void OnImportAliasLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: ImportAlias alias } box || TableOf(box) is not { } table) return;
        if ((box.Text ?? string.Empty) == alias.Names) return;
        if (!table.SetImportAliases(alias.ColumnId, box.Text)) box.Text = alias.Names;
    }

    // ----- layer: Revert To Base -----

    private void OnRevertPage(object? sender, RoutedEventArgs e) => Editor?.RevertToBase(null, null);

    private void OnRevertTable(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PageTableEditorViewModel table) Editor?.RevertToBase(table.Id, null);
    }

    private void OnRevertColumn(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: LayerItemTag item } control && TableOf(control) is { } table) Editor?.RevertToBase(table.Id, item.Id);
    }

    private void OnRevertCell(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PageCellEditorViewModel cell) Editor?.RevertToBase(null, cell.Id);
    }

    private void OnRevertRemoved(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not RemovedItem item) return;
        if (item.TableId is not null) Editor?.RevertToBase(item.TableId, null);
        else Editor?.RevertToBase(null, item.CellId);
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

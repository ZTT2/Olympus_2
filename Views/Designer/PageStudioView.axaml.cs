using Avalonia.Controls;
using System.Linq;
using Avalonia.Input;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The page studio (item 31): the jagged rows of an input page and the Properties panel. Keyboard: the arrow keys move the selected cell
/// when no box has the focus, Enter goes to the Properties panel's Name box, Delete removes the selected cell, Escape closes the panel.
/// </summary>
public partial class PageStudioView : UserControl
{
    public PageStudioView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnStudioKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private void OnStudioKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not PageStudioViewModel studio || e.KeyModifiers != KeyModifiers.None) return;
        if (e.Source is TextBox or ComboBox) { if (e.Key == Key.Escape && studio.IsPropertiesOpen) { Focus(); e.Handled = true; } return; }
        switch (e.Key)
        {
            case Key.Left: studio.MoveSelection(-1, 0); break;
            case Key.Right: studio.MoveSelection(1, 0); break;
            case Key.Up: studio.MoveSelection(0, -1); break;
            case Key.Down: studio.MoveSelection(0, 1); break;
            case Key.Escape when studio.IsPropertiesOpen: studio.ClosePropertiesCommand.Execute(null); break;
            case Key.Delete when studio.RemoveCellCommand.CanExecute(null): studio.RemoveCellCommand.Execute(null); break;
            case Key.Enter when studio.IsPropertiesOpen:
                this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.Name == "CellName")?.Focus();
                break;
            default: return;
        }
        e.Handled = true;
    }
}

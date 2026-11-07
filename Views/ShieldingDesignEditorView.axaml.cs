using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class ShieldingDesignEditorView : UserControl
{
    public ShieldingDesignEditorView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Escape anywhere in the editor (a text box, the tool bar, a panel) cancels Insert and the other temporary
    /// floorplan tools back to Select; the canvas handles it first when it has the focus.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && DataContext is ShieldingDesignEditorViewModel vm && vm.CancelTool())
            e.Handled = true;
    }

    private void OnZoomToFit(object? sender, RoutedEventArgs e) => FloorplanEditor.ZoomToFit();
    private void OnZoomIn(object? sender, RoutedEventArgs e) => FloorplanEditor.ZoomIn();
    private void OnZoomOut(object? sender, RoutedEventArgs e) => FloorplanEditor.ZoomOut();
    private void OnZoomReset(object? sender, RoutedEventArgs e) => FloorplanEditor.SetZoomPercent(100);

    /// <summary>Closes the Symbols menu once a symbol is picked and hands the keyboard back to the canvas.</summary>
    private void OnInsertPicked(object? sender, RoutedEventArgs e)
    {
        InsertButton.Flyout?.Hide();
        FloorplanEditor.Focus();
    }
}

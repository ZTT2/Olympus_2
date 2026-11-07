using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Olympus_2.Views;

public partial class ShieldingDesignEditorView : UserControl
{
    public ShieldingDesignEditorView()
    {
        InitializeComponent();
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

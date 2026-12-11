using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Floor Maps tab. Code-behind only for gestures: a unit dragged from the unplaced list onto the drawing, Fit, and Esc
/// (stops the tool, then clears the selection).
/// </summary>
public partial class FloorMapsView : UserControl
{
    private PointerPressedEventArgs? _press;
    private Point _pressAt;
    private string? _pressKey;

    public FloorMapsView()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;
    }

    private FloorMapsViewModel? Page => DataContext as FloorMapsViewModel;

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || Page is not { } page) return;
        page.EscapeCommand.Execute(null);
        e.Handled = true;
    }

    private void OnFit(object? sender, RoutedEventArgs e) => Canvas.Fit();

    private void OnTrayPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { Tag: string key } control || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed) return;
        _press = e;
        _pressAt = e.GetPosition(this);
        _pressKey = key;
    }

    private async void OnTrayMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || _pressKey is not { } key || Page is not { CanEdit: true }) return;
        if (!DragThreshold.Exceeded(_pressAt, e.GetPosition(this))) return;
        _press = null;
        _pressKey = null;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(FloorMapCanvas.UnitFormat, key));
        await DragStart.RunAsync(press, data, DragDropEffects.Move);
    }

    private void OnTrayReleased(object? sender, PointerReleasedEventArgs e)
    {
        _press = null;
        _pressKey = null;
    }
}

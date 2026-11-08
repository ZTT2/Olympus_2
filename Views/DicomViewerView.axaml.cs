using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class DicomViewerView : UserControl
{
    public DicomViewerView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnAnyPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private static void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.TryGetFiles() is { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None;

    /// <summary>Files or folders dropped anywhere on the page are imported.</summary>
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (Vm is not { } vm || e.DataTransfer.TryGetFiles() is not { Length: > 0 } items) return;
        e.Handled = true;
        await vm.ImportDroppedAsync(items.Select(i => i.TryGetLocalPath()).OfType<string>());
    }

    private DicomViewerViewModel? Vm => DataContext as DicomViewerViewModel;

    private void OnSeriesDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Vm?.SelectedSeries is { } item) Vm.OpenInPane(item);
    }

    /// <summary>Any click on a pane (any button) makes it the active pane.</summary>
    private void OnAnyPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm is { } vm && (e.Source as Avalonia.Visual)?.FindAncestorOfType<DicomImageCanvas>(includeSelf: true) is { Pane: { } pane })
            vm.ActivePane = pane;
    }

    /// <summary>
    /// Keyboard shortcuts for the active pane. Ignored while an input control has focus (typing a label, a toolbar
    /// button's Space, arrows in the series list); clicking a pane focuses it again.
    /// </summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is not { } vm || e.Source is TextBox or Button or ListBoxItem or ComboBox or CheckBox) return;
        var pane = vm.ActivePane;
        switch (e.Key)
        {
            case Key.Up: pane.Step(-1); break;
            case Key.Down: pane.Step(1); break;
            case Key.PageUp: pane.Step(-10); break;
            case Key.PageDown: pane.Step(10); break;
            case Key.Space: pane.ToggleCine(); break;
            case Key.Escape: vm.Tool = ViewerTool.Pointer; break;
            case Key.Delete or Key.Back: pane.DeleteSelected(); break;
            case >= Key.D1 and <= Key.D6: pane.ApplyPreset(e.Key - Key.D0); break;
            case >= Key.NumPad1 and <= Key.NumPad6: pane.ApplyPreset(e.Key - Key.NumPad0); break;
            default: return;
        }
        e.Handled = true;
    }
}

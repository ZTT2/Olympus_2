using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The block palette of the report designer. Double-click or Enter on an entry inserts it after the selected block; moving the pointer
/// past the drag threshold with an entry pressed starts a drag (<see cref="BlockDrag"/>) that the block canvas accepts.
/// </summary>
public partial class BlockPalettePane : UserControl
{
    /// <summary>The left press on an entry, kept until the pointer moves past the drag threshold (or is released); the drag needs it.</summary>
    private PointerPressedEventArgs? _press;
    private Point _pressAt;
    private PaletteEntry? _pressEntry;

    /// <summary>Creates the pane.</summary>
    public BlockPalettePane()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnPointerEnded, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(InputElement.PointerCaptureLostEvent, OnPointerEnded, RoutingStrategies.Direct);
        AddHandler(DoubleTappedEvent, OnDoubleTapped);
        AddHandler(KeyDownEvent, OnKeyDown);
    }

    private BlockPaletteViewModel? Vm => DataContext as BlockPaletteViewModel;

    private static PaletteEntry? EntryOf(object? source) =>
        (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as PaletteEntry;

    /// <summary>A left press on an entry is remembered but not handled, so selection and double-click work as usual.</summary>
    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Clear();
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (EntryOf(e.Source) is not { } entry) return;
        _press = e;
        _pressAt = e.GetPosition(this);
        _pressEntry = entry;
    }

    private async void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || _pressEntry is not { } entry) return;
        if (!DragThreshold.Exceeded(_pressAt, e.GetPosition(this))) return;
        Clear();
        if (Vm is { CanEdit: false }) return;
        await DragDrop.DoDragDropAsync(press, BlockDrag.Create(new BlockDragItem(entry.Id, null)), DragDropEffects.Copy);
    }

    private void OnPointerEnded(object? sender, RoutedEventArgs e) => Clear();

    private void Clear()
    {
        _press = null;
        _pressEntry = null;
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (EntryOf(e.Source) is { } entry) Vm?.InsertAfterSelected(entry);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.Handled) return;
        if (EntryOf(e.Source) is not { } entry) return;
        Vm?.InsertAfterSelected(entry);
        e.Handled = true;
    }
}

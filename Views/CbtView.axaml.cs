using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The CBT page. The code-behind moves a block by drag: an editor presses a block's handle (Border.CbtGrip) and drags; a line shows
/// where it lands (above a block in its upper half, below it in its lower half), and the drop saves the new place.
/// </summary>
public partial class CbtView : UserControl
{
    private static readonly DataFormat<string> BlockFormat = DataFormat.CreateInProcessFormat<string>("olympus.cbt-block");

    private PointerPressedEventArgs? _press;
    private Point _pressAt;
    private CbtItemViewModel? _pressItem;
    private CbtItemViewModel? _marked;

    public CbtView()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(BlockList, true);
        BlockList.AddHandler(PointerPressedEvent, OnBlockPointerPressed, RoutingStrategies.Tunnel);
        BlockList.AddHandler(PointerMovedEvent, OnBlockPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        BlockList.AddHandler(PointerReleasedEvent, OnPointerEnded, RoutingStrategies.Tunnel, handledEventsToo: true);
        BlockList.AddHandler(PointerCaptureLostEvent, OnPointerEnded, RoutingStrategies.Direct);
        BlockList.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        BlockList.AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        BlockList.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private CbtViewModel? Page => DataContext as CbtViewModel;

    /// <summary>The page block (not an addendum inside it) that holds <paramref name="source"/>: the presenter of one of the page's items.</summary>
    private ContentPresenter? PageBlockOf(object? source) => Page is { } page
        ? (source as Visual)?.GetSelfAndVisualAncestors().OfType<ContentPresenter>()
            .FirstOrDefault(p => p.DataContext is CbtItemViewModel i && page.Items.Contains(i))
        : null;

    /// <summary>A content row of the Cards view double-clicked: it opens (a single click shows it in the side panel).</summary>
    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Page is { } page && sender is Control row && page.OpenItemCommand.CanExecute(row)) page.OpenItemCommand.Execute(row);
    }

    private void OnBlockPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ClearPress();
        if (Page is not { CanEdit: true } || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.Source is not Visual source) return;
        // Only the handle starts a drag: text stays selectable and buttons keep their clicks.
        if (!IsGrip(source) || PageBlockOf(source) is not { } holder || holder.DataContext is not CbtItemViewModel item) return;
        _press = e;
        _pressAt = e.GetPosition(this);
        _pressItem = item;
    }

    private static bool IsGrip(Visual source) =>
        source.GetSelfAndVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains("CbtGrip"));

    private async void OnBlockPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || _pressItem is not { } item || Page is not { } page) return;
        if (!DragThreshold.Exceeded(_pressAt, e.GetPosition(this))) return;
        ClearPress();
        var index = page.Items.IndexOf(item);
        if (index < 0) return;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(BlockFormat, index.ToString(CultureInfo.InvariantCulture)));
        await DragStart.RunAsync(press, data, DragDropEffects.Move, ClearMarker);
    }

    private void OnPointerEnded(object? sender, RoutedEventArgs e) => ClearPress();

    private void ClearPress()
    {
        _press = null;
        _pressItem = null;
    }

    /// <summary>The place a drop at the pointer gives (0 before the first block, the count after the last), and the block it marks.</summary>
    private (int Place, CbtItemViewModel Target, bool Above)? DropPlace(DragEventArgs e)
    {
        if (Page is not { } page || PageBlockOf(e.Source) is not { DataContext: CbtItemViewModel target } holder) return null;
        var index = page.Items.IndexOf(target);
        if (index < 0) return null;
        var above = e.GetPosition(holder).Y < holder.Bounds.Height / 2;
        return (above ? index : index + 1, target, above);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(BlockFormat) is null || DropPlace(e) is not { } drop)
        {
            ClearMarker();
            e.DragEffects = DragDropEffects.None;
            return;
        }
        e.DragEffects = DragDropEffects.Move;
        e.Handled = true;
        if (_marked != drop.Target) ClearMarker();
        _marked = drop.Target;
        drop.Target.DropMarker = drop.Above ? CbtDropMarker.Above : CbtDropMarker.Below;
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => ClearMarker();

    private void OnDrop(object? sender, DragEventArgs e)
    {
        ClearMarker();
        if (Page is not { } page || e.DataTransfer.TryGetValue(BlockFormat) is not { } raw || DropPlace(e) is not { } drop) return;
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var from) || from >= page.Items.Count) return;
        e.Handled = true;
        // The place counts the dragged block still where it was.
        page.MoveToPlace(page.Items[from], drop.Place > from ? drop.Place - 1 : drop.Place);
    }

    private void ClearMarker()
    {
        if (_marked is not null) _marked.DropMarker = CbtDropMarker.None;
        _marked = null;
    }
}

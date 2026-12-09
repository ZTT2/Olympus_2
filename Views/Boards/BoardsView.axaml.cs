using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.ViewModels.Boards;

namespace Olympus_2.Views.Boards;

/// <summary>
/// The Boards page. Its code is pointer work only: a board card (or a Needs planning item, BRD-03) dropped on a day of the
/// planning lane, and a planning item dragged out of the tray or opened with a click or Enter. What a drop does is
/// <see cref="BoardsViewModel.DropOnDay"/> and the board's Move delegate.
/// </summary>
public partial class BoardsView : UserControl
{
    private const string DayClass = "BoardDay";

    private PointerPressedEventArgs? _press;
    private Point _pressAt;
    private BoardCardViewModel? _pressCard;

    public BoardsView()
    {
        InitializeComponent();
        WeekStrip.AddHandler(DragDrop.DragOverEvent, OnDayDragOver);
        WeekStrip.AddHandler(DragDrop.DragLeaveEvent, OnDayDragLeave);
        WeekStrip.AddHandler(DragDrop.DropEvent, OnDayDrop);
        PlanningTray.AddHandler(PointerPressedEvent, OnTrayPointerPressed, RoutingStrategies.Tunnel);
        PlanningTray.AddHandler(PointerMovedEvent, OnTrayPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        PlanningTray.AddHandler(PointerReleasedEvent, (_, _) => ClearPress(), RoutingStrategies.Tunnel, handledEventsToo: true);
        PlanningTray.AddHandler(TappedEvent, OnTrayTapped, RoutingStrategies.Bubble);
        PlanningTray.AddHandler(KeyDownEvent, OnTrayKeyDown, RoutingStrategies.Tunnel);
    }

    private BoardsViewModel? Page => DataContext as BoardsViewModel;

    private static WeekDayCell? DayOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(DayClass))?.DataContext as WeekDayCell;

    private static BoardCardViewModel? TrayCardOf(object? source) =>
        (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as BoardCardViewModel;

    private void ClearDayTargets()
    {
        if (Page is not { } page) return;
        foreach (var day in page.WeekDays) day.IsDropTarget = false;
    }

    private void OnDayDragOver(object? sender, DragEventArgs e)
    {
        if (Page is not { } page || BoardCardDrag.TryGet(e.DataTransfer) is not { } card) return;
        var target = BoardsViewModel.CanDropOnDay(card) ? DayOf(e.Source) : null;
        foreach (var day in page.WeekDays) day.IsDropTarget = ReferenceEquals(day, target);
        e.DragEffects = target is null ? DragDropEffects.None : DragDropEffects.Move;
        e.Handled = true;
    }

    private void OnDayDragLeave(object? sender, DragEventArgs e) => ClearDayTargets();

    private void OnDayDrop(object? sender, DragEventArgs e)
    {
        ClearDayTargets();
        if (Page is not { } page || BoardCardDrag.TryGet(e.DataTransfer) is not { } card || DayOf(e.Source) is not { } day) return;
        page.DropOnDay(card, day);
        e.Handled = true;
    }

    // ------------------------------------------------------------------ the Needs planning tray (BRD-03)

    private void OnTrayPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ClearPress();
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || TrayCardOf(e.Source) is not { CanMove: true } card) return;
        _press = e;
        _pressAt = e.GetPosition(this);
        _pressCard = card;
    }

    private async void OnTrayPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || _pressCard is not { } card) return;
        if (!DragThreshold.Exceeded(_pressAt, e.GetPosition(this))) return;
        ClearPress();
        await DragStart.RunAsync(press, BoardCardDrag.Create(card), DragDropEffects.Move, () =>
        {
            ClearDayTargets();
            Page?.Board.ClearDropTargets();
        });
    }

    private void ClearPress()
    {
        _press = null;
        _pressCard = null;
    }

    private void OnTrayTapped(object? sender, TappedEventArgs e)
    {
        if (TrayCardOf(e.Source) is { } card && card.OpenCommand?.CanExecute(card) == true) card.OpenCommand.Execute(card);
    }

    private void OnTrayKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space) || e.KeyModifiers != KeyModifiers.None || TrayCardOf(e.Source) is not { } card) return;
        if (card.OpenCommand?.CanExecute(card) == true) card.OpenCommand.Execute(card);
        e.Handled = true;
    }
}

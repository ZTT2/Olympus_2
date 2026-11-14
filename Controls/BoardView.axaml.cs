using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels.Boards;

namespace Olympus_2.Controls;

/// <summary>
/// Shows a <see cref="BoardViewModel"/>: columns of cards. Its code is the pointer and keyboard work only: starting
/// a drag past the threshold, marking the column under the pointer, working out where in the column a drop lands,
/// and the keys (Enter opens, Ctrl+Left and Ctrl+Right move a card one column). Every decision is the view model's.
/// </summary>
public partial class BoardView : UserControl
{
    private const string ColumnClass = "BoardColumn";

    private PointerPressedEventArgs? _press;
    private Point _pressAt;
    private BoardCardViewModel? _pressCard;

    public BoardView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnCardPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnCardPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnPointerEnded, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, OnPointerEnded, RoutingStrategies.Direct);
        AddHandler(TappedEvent, OnTapped, RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private BoardViewModel? Board => DataContext as BoardViewModel;

    private static BoardCardViewModel? CardOf(object? source) =>
        (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as BoardCardViewModel;

    private static Border? ColumnBorderOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(ColumnClass));

    private static BoardColumnViewModel? ColumnOf(object? source) => ColumnBorderOf(source)?.DataContext as BoardColumnViewModel;

    private static bool IsInButton(object? source) => (source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null;

    // ------------------------------------------------------------------ open and keys

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (IsInButton(e.Source) || CardOf(e.Source) is not { } card) return;
        if (card.OpenCommand?.CanExecute(card) == true) card.OpenCommand.Execute(card);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsInButton(e.Source) || CardOf(e.Source) is not { } card) return;
        if (e.Key is Key.Enter or Key.Space && e.KeyModifiers == KeyModifiers.None)
        {
            if (card.OpenCommand?.CanExecute(card) == true) card.OpenCommand.Execute(card);
            e.Handled = true;
        }
        else if (e.Key is Key.Left or Key.Right && e.KeyModifiers == KeyModifiers.Control && Board is { } board)
        {
            board.MoveSideways(card, e.Key == Key.Left ? -1 : 1);
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------ drag

    private void OnCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ClearPress();
        if (Board is not { IsReadOnly: false } || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (IsInButton(e.Source) || CardOf(e.Source) is not { CanMove: true } card) return;
        _press = e;
        _pressAt = e.GetPosition(this);
        _pressCard = card;
    }

    private async void OnCardPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || _pressCard is not { } card) return;
        if (!DragThreshold.Exceeded(_pressAt, e.GetPosition(this))) return;
        ClearPress();
        try
        {
            await DragDrop.DoDragDropAsync(press, BoardCardDrag.Create(card), DragDropEffects.Move);
        }
        finally
        {
            Board?.ClearDropTargets();
        }
    }

    private void OnPointerEnded(object? sender, RoutedEventArgs e) => ClearPress();

    private void ClearPress()
    {
        _press = null;
        _pressCard = null;
    }

    // ------------------------------------------------------------------ drop

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (Board is not { } board || BoardCardDrag.TryGet(e.DataTransfer) is not { } card) return;
        var column = ColumnOf(e.Source);
        foreach (var other in board.Columns) other.IsDropTarget = ReferenceEquals(other, column) && board.CanDrop(card, column);
        e.DragEffects = board.CanDrop(card, column) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => Board?.ClearDropTargets();

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (Board is not { } board || BoardCardDrag.TryGet(e.DataTransfer) is not { } card) return;
        board.ClearDropTargets();
        if (ColumnOf(e.Source) is not { } column) return;
        board.Drop(card, column, InsertionIndex(e, column, card));
        e.Handled = true;
    }

    /// <summary>
    /// Where a drop lands among the column's other cards (the dragged card not counted): before the card under the
    /// pointer in its upper half, after it in its lower half, and at the end (-1) when the pointer is over no card.
    /// </summary>
    private static int InsertionIndex(DragEventArgs e, BoardColumnViewModel column, BoardCardViewModel dragged)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { DataContext: BoardCardViewModel over } item)
            return -1;
        var others = column.Cards.Where(c => !ReferenceEquals(c, dragged)).ToList();
        var index = others.IndexOf(over);
        if (index < 0) return ReferenceEquals(over, dragged) ? Math.Max(0, column.Cards.IndexOf(dragged)) : -1;
        return e.GetPosition(item).Y < item.Bounds.Height / 2 ? index : index + 1;
    }
}

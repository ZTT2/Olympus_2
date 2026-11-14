using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.ViewModels.Boards;

namespace Olympus_2.Views.Boards;

/// <summary>
/// The Boards page. Its code is the week strip's drop only: a board card dragged out of the board and dropped on a
/// day. What the drop does is <see cref="BoardsViewModel.DropOnDay"/>.
/// </summary>
public partial class BoardsView : UserControl
{
    private const string DayClass = "BoardDay";

    public BoardsView()
    {
        InitializeComponent();
        WeekStrip.AddHandler(DragDrop.DragOverEvent, OnDayDragOver);
        WeekStrip.AddHandler(DragDrop.DragLeaveEvent, OnDayDragLeave);
        WeekStrip.AddHandler(DragDrop.DropEvent, OnDayDrop);
    }

    private BoardsViewModel? Page => DataContext as BoardsViewModel;

    private static WeekDayCell? DayOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(DayClass))?.DataContext as WeekDayCell;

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
}

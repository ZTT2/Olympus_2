using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// Instant card moves (BRD-08): a card moves on screen at once, the move is written off the UI thread
/// (<see cref="Loader.Heavy{T}"/>, inline in tests), and only the moved card, the column counts and the day counts are
/// brought up to date. A refused or failed move puts the card back and says why. A move to a Done column or onto a day is
/// followed by an Undo toast (standards S7).
/// </summary>
public partial class BoardsViewModel
{
    /// <summary>The board's Move delegate: moves a task's card (or plans a tray item, BRD-03) and says why when the move is refused.</summary>
    private bool MoveCard(BoardCardViewModel card, BoardColumnViewModel column, int index)
    {
        if (card.Tag is TrayItem item) return DropTrayItem(item, column);
        if (card.Tag is not CalendarTask task) return false;

        // Group by person: a drop in another person's lane gives the task to them first.
        var laneChange = MoveToPersonLane(task, column, () => MoveCard(card, column, index));
        if (laneChange == false) return false;

        // My tasks: a type column means the first column of that type on the task's own board.
        var columnId = TaskCards.TargetColumnId(column, task, _boards);
        if (columnId == 0)
        {
            NotifyUser("Boards", $"\"{task.BoardName}\" has no {column.Name} column", false);
            return false;
        }

        if (columnId == task.ColumnId && column.Tag is BoardColumnType)
        {
            if (laneChange == true) ShowTasks();   // same stage, another person's lane
            return laneChange == true;
        }

        var targetType = column.Tag switch
        {
            TaskBoardColumn shown => shown.Type,
            BoardColumnType type => type,
            _ => task.ColumnType
        };
        if (BoardRules.PlanMove(CurrentUser, task.AssignedUserId, task.IsCompleted, task.IsApproved, targetType) is { Allowed: false } refused)
        {
            NotifyUser("Boards", refused.Refusal ?? "The task could not be moved.", false);
            return false;
        }

        // The view counts the cards it shows; with a filter on, the column holds more. Land before the same card.
        var visible = column.Cards.Where(c => c.IsShown && !ReferenceEquals(c, card)).ToList();
        var before = index >= 0 && index < visible.Count ? visible[index] : null;
        var beforeTask = before?.Tag as CalendarTask;
        var storedIndex = column.Tag is TaskBoardColumn target && beforeTask is not null
            ? _tasks.Where(t => t.ColumnId == target.Id && t.Id != task.Id).ToList().FindIndex(t => t.Id == beforeTask.Id)
            : -1;   // the end; in a Done column the top (the newest finished first)

        // The undo puts it back where it was: its column, before the card that followed it.
        var undoColumn = task.ColumnId;
        var from = Board.ColumnOf(card);
        var fromIndex = from?.Cards.IndexOf(card) ?? -1;
        var undoIndex = _tasks.Where(t => t.ColumnId == undoColumn).ToList().FindIndex(t => t.Id == task.Id);

        // At once on screen (optimistic): out of its column, into the new one.
        from?.Cards.Remove(card);
        var at = before is not null ? column.Cards.IndexOf(before) : targetType == BoardColumnType.Done ? 0 : column.Cards.Count;
        column.Cards.Insert(Math.Clamp(at, 0, column.Cards.Count), card);

        _ = WriteMoveAsync(card, task, from, fromIndex, column, columnId, storedIndex, beforeTask, undoColumn, undoIndex, targetType);
        return true;
    }

    private async Task WriteMoveAsync(BoardCardViewModel card, CalendarTask task, BoardColumnViewModel? from, int fromIndex,
        BoardColumnViewModel column, int columnId, int storedIndex, CalendarTask? beforeTask, int undoColumn, int undoIndex, BoardColumnType targetType)
    {
        var user = CurrentUser;
        CalendarTaskRepository.MoveResult? result = null;
        CalendarTask? fresh = null;
        var error = await AttemptAsync(async () =>
        {
            (result, fresh) = await Loader.Heavy(() =>
            {
                var moved = CalendarTaskRepository.MoveTask(task.Id, columnId, storedIndex, user);
                return (moved, moved.Moved ? CalendarTaskRepository.GetTask(task.Id) : null);
            });
        }, "Could not move the task.");

        if (error is not null || result is not { Moved: true } || fresh is null)
        {
            // Refused or failed: the card goes back, with the reason.
            column.Cards.Remove(card);
            if (from is not null) from.Cards.Insert(Math.Clamp(fromIndex, 0, from.Cards.Count), card);
            NotifyUser("Boards", error ?? result?.Refusal ?? "The task could not be moved.", false);
            return;
        }

        // Patch the moved task and its card only.
        fresh.VisitUnitIds = task.VisitUnitIds;
        fresh.VisitUnitsTested = task.VisitUnitsTested;
        fresh.SiteAnswer = task.SiteAnswer;
        task.CopyFrom(fresh);
        _tasks.Remove(task);
        var position = beforeTask is not null ? _tasks.IndexOf(beforeTask) : -1;
        if (position >= 0) _tasks.Insert(position, task);
        else _tasks.Add(task);
        ReplaceCard(card, task);
        RefreshCounts();
        LoadWeek();

        // Board rules (BRD.15): say what they did; a rule that added a task needs the board read again.
        if (result.RulesDone is { Count: > 0 } rules)
        {
            NotifyUser("Board rules", Capitalised(string.Join("; ", rules)) + ".");
            if (rules.Any(r => r.StartsWith("added task", StringComparison.Ordinal))) Reload();
            return;
        }

        if (result.Effect == MoveEffect.Complete || targetType == BoardColumnType.Done)
        {
            var done = result.Effect == MoveEffect.Complete
                ? IsAdmin ? "Task completed. Approve it to finish it" : "Task completed. Waiting for admin approval"
                : $"Moved \"{task.Name}\" to {column.Name}";
            OfferUndo(done, () => CalendarTaskRepository.MoveTask(task.Id, undoColumn, undoIndex, CurrentUser, runRules: false));
        }
    }

    /// <summary>Puts a new card for <paramref name="task"/> where <paramref name="card"/> is (its texts and pills follow the task).</summary>
    private void ReplaceCard(BoardCardViewModel card, CalendarTask task)
    {
        if (Board.ColumnOf(card) is not { } column) return;
        var index = column.Cards.IndexOf(card);
        var fresh = TaskCard(task, showBoard: SelectedBoard is null);
        fresh.IsShown = Matches(task);
        column.Cards[index] = fresh;
    }

    /// <summary>The column counts and limits after a move, from the tasks held (no read).</summary>
    private void RefreshCounts()
    {
        foreach (var column in Board.AllColumns)
        {
            if (column.Lane is null && column.Tag is TaskBoardColumn stored)
            {
                var all = _tasks.Count(t => t.ColumnId == stored.Id);
                column.CountText = BoardRules.CountText(stored, all);
                column.LimitReached = BoardRules.LimitReached(stored, all);
            }
            else
            {
                column.CountText = column.Cards.Count.ToString(CultureInfo.CurrentCulture);
            }
        }

        UpdateSummary();
    }

    /// <summary>The Undo toast: undo runs <paramref name="undo"/> and reads the board again.</summary>
    private void OfferUndo(string done, Action undo) =>
        UndoOffers.Offer(new ReversibleAction(done, () =>
        {
            Try("Boards", undo, failure: "Could not undo that.");
            TasksChanged();
        }));

    // ------------------------------------------------------------------ the days

    /// <summary>Whether a card may be dropped on a day: a task card the signed-in account may change, or a tray item (BRD-03).</summary>
    public static bool CanDropOnDay(BoardCardViewModel? card) =>
        card is { CanMove: true, Tag: CalendarTask { IsCompleted: false } } or { Tag: TrayItem };

    /// <summary>
    /// A card dropped on a day: the task moves to that day and keeps its time of day and length; a task with no date
    /// becomes an all-day task on that day. Undo puts its old dates (or no date) back. A tray item becomes a new card on that day.
    /// </summary>
    public bool DropOnDay(BoardCardViewModel card, WeekDayCell day)
    {
        if (!CanDropOnDay(card)) return false;
        if (card.Tag is TrayItem item) return PlanTrayItem(item, 0, day.Date);
        if (card.Tag is not CalendarTask task) return false;
        var (start, end) = BoardRules.MoveToDay(task.IsScheduled, task.StartAt, task.EndAt, day.Date);
        return BookTask(task, start, end, () => ScheduleOnDay(card, task, start, end, day.Date));
    }

    private bool ScheduleOnDay(BoardCardViewModel card, CalendarTask task, DateTime start, DateTime end, DateTime day)
    {
        if (!Try("Boards", () => CalendarTaskRepository.SetSchedule(task.Id, start, end, CurrentUser), failure: "Could not schedule the task.")) return false;
        var (oldStart, oldEnd) = task.IsScheduled ? ((DateTime?)task.StartAt, (DateTime?)task.EndAt) : (null, null);
        task.IsScheduled = true;
        task.StartAt = start;
        task.EndAt = end;
        ReplaceCard(card, task);
        LoadWeek();
        OfferUndo($"Scheduled for {day.ToString("dddd d MMMM", CultureInfo.CurrentCulture)}" + OverbookedText(task),
            () => CalendarTaskRepository.SetSchedule(task.Id, oldStart, oldEnd, CurrentUser));
        return true;
    }
}

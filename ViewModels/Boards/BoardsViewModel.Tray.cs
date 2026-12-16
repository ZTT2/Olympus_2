using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Boards;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// The Needs planning tray (BRD-03): a collapsible list beside the Board tab with Units due (overdue first), Retests waiting
/// (open follow-ups with no retest) and Undated tasks. An item dragged onto a column or a day becomes a Test due or Retest
/// card linked to its unit or follow-up (an undated task moves or gets that day). It suggests nothing by itself.
/// </summary>
public partial class BoardsViewModel
{
    /// <summary>Whether the last page had the tray open (kept while the app runs, like the week strip).</summary>
    private static bool _trayOpen = true;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TrayToggleTip))] private bool _isTrayOpen = _trayOpen;

    public string TrayToggleTip => IsTrayOpen ? "Hide Needs planning" : "Show Needs planning";

    /// <summary>The tray belongs to the Board tab and to the accounts that plan (administrators and physicists).</summary>
    public bool ShowsTray => IsTaskBoard && CanPlanWeek;

    public BulkObservableCollection<BoardCardViewModel> TrayUnitsDue { get; } = new();
    public BulkObservableCollection<BoardCardViewModel> TrayRetests { get; } = new();
    public BulkObservableCollection<BoardCardViewModel> TrayUndated { get; } = new();

    [ObservableProperty] private string _trayUnitsDueTitle = "Units due";
    [ObservableProperty] private string _trayRetestsTitle = "Retests waiting";
    [ObservableProperty] private string _trayUndatedTitle = "Undated tasks";

    /// <summary>The tray's total, for its header ("12").</summary>
    [ObservableProperty] private int _trayCount;

    [RelayCommand]
    private void ToggleTray()
    {
        IsTrayOpen = !IsTrayOpen;
        _trayOpen = IsTrayOpen;
    }

    private void LoadTray()
    {
        if (!CanPlanWeek) return;
        var user = CurrentUser;
        _ = Loading.Run("the planning tray", () => PlanningTray.Read(user, DateTime.Today), tray =>
        {
            _tray = tray;
            _trayGroup = null;
            ShowTray();
        });
    }

    private PlanningTray.Contents? _tray;
    private string? _trayGroup;

    /// <summary>Shows the tray's items, only those of the site group chosen; nothing to do while the tray and the group stay the same.</summary>
    private void ShowTray()
    {
        if (_tray is not { } tray || _trayGroup == (Filters.ValueOf(SiteGroupFilter.Key) ?? string.Empty)) return;
        _trayGroup = Filters.ValueOf(SiteGroupFilter.Key) ?? string.Empty;
        var query = Filters.Query;
        var count = 0;
        string Show(BulkObservableCollection<BoardCardViewModel> list, IReadOnlyList<TrayItem> items, string name)
        {
            var kept = items.Where(i => GroupChip.Keep(query, i.Task?.WorkSiteId ?? i.SiteId)).ToList();
            list.ReplaceAll(kept.Take(PlanningTray.GroupLimit).Select(TrayCard));
            count += kept.Count;
            return $"{name} ({kept.Count.ToString(CultureInfo.CurrentCulture)})";
        }

        TrayUnitsDueTitle = Show(TrayUnitsDue, tray.UnitsDue, "Units due");
        TrayRetestsTitle = Show(TrayRetests, tray.Retests, "Retests waiting");
        TrayUndatedTitle = Show(TrayUndated, tray.Undated, "Undated tasks");
        TrayCount = count;
    }

    private BoardCardViewModel TrayCard(TrayItem item) => new(item.Key, item.Title)
    {
        Detail = item.Detail,
        KindText = TaskKinds.Text(item.Kind),
        Flag = item.Pill,
        FlagKind = item.PillTone switch { "Bad" => BoardFlagKind.Fail, "Warn" => BoardFlagKind.Warning, _ => BoardFlagKind.Neutral },
        CanMove = item.Task is not { } task || BoardRules.CanChange(CurrentUser, task.AssignedUserId),
        OpenCommand = PlanTrayCardCommand,
        Tag = item,
    };

    /// <summary>A click (or Enter) on a tray item: the side sheet opens with the card it would become, on no date yet.</summary>
    [RelayCommand]
    private void PlanTrayCard(BoardCardViewModel? card)
    {
        if (card?.Tag is not TrayItem item) return;
        if (item.Task is { } task)
        {
            OpenEditor(task, null, 0, false, "Task updated");
            return;
        }

        OpenEditor(null, TrayDraft(item, null), SelectedBoard?.FirstOf(BoardColumnType.ToDo)?.Id ?? 0, false, $"{TaskKinds.Text(item.Kind)} added");
    }

    /// <summary>A tray item dropped on a board column.</summary>
    private bool DropTrayItem(TrayItem item, BoardColumnViewModel column)
    {
        var columnId = column.Tag switch
        {
            TaskBoardColumn stored => stored.Id,
            BoardColumnType type => SelectedBoard?.FirstOf(type)?.Id ?? _boards.FirstOrDefault(b => b.IsDefault)?.FirstOf(type)?.Id ?? 0,
            _ => 0
        };
        if (columnId == 0) return false;
        if (item.Task is { } task)
        {
            // An undated task already on this board moves like its own card; one on another board moves there.
            if (Board.Find($"task:{task.Id.ToString(CultureInfo.InvariantCulture)}") is { } onBoard) return MoveCard(onBoard, column, -1);
            CalendarTaskRepository.MoveResult? moved = null;
            if (!Try("Boards", () => moved = CalendarTaskRepository.MoveTask(task.Id, columnId, -1, CurrentUser), failure: "Could not move the task.")) return false;
            if (moved is not { Moved: true })
            {
                NotifyUser("Boards", moved?.Refusal ?? "The task could not be moved.", false);
                return false;
            }

            TasksChanged();
            return true;
        }

        return PlanTrayItem(item, columnId, null);
    }

    /// <summary>
    /// Turns a tray item into a card: a new Test due or Retest in <paramref name="columnId"/> (0: the board's first To do column),
    /// all day on <paramref name="day"/> or with no date; an undated task gets <paramref name="day"/>. Undo takes it back.
    /// </summary>
    private bool PlanTrayItem(TrayItem item, int columnId, DateTime? day)
    {
        if (!ClientAccess.CanEdit(CurrentUser)) return false;
        if (day is not { } wanted) return PutTrayItem(item, columnId, null);
        var booked = item.Task ?? TrayDraft(item, wanted);
        var (from, to) = item.Task is { } undated ? BoardRules.MoveToDay(false, undated.StartAt, undated.EndAt, wanted) : (booked.StartAt, booked.EndAt);
        return BookTask(booked, from, to, () => PutTrayItem(item, columnId, wanted));
    }

    private bool PutTrayItem(TrayItem item, int columnId, DateTime? day)
    {
        if (item.Task is { } task)
        {
            if (day is not { } date) return false;
            var (start, end) = BoardRules.MoveToDay(false, task.StartAt, task.EndAt, date);
            if (!Try("Boards", () => CalendarTaskRepository.SetSchedule(task.Id, start, end, CurrentUser), failure: "Could not schedule the task.")) return false;
            TasksChanged();
            OfferUndo($"Scheduled for {date.ToString("dddd d MMMM", CultureInfo.CurrentCulture)}",
                () => CalendarTaskRepository.SetSchedule(task.Id, null, null, CurrentUser));
            return true;
        }

        if (columnId == 0) columnId = SelectedBoard?.FirstOf(BoardColumnType.ToDo)?.Id ?? 0;
        var draft = TrayDraft(item, day);
        draft.ColumnId = columnId;
        var id = 0;
        if (!Try("Boards", () => id = CalendarTaskRepository.SaveTask(draft, [], [], CurrentUser), failure: "Could not add the task.")) return false;
        TasksChanged();
        var added = $"{TaskKinds.Text(item.Kind)} added: {draft.Name}";
        // Only an administrator may delete a task, so only they get Undo; anyone else moves it or edits it.
        if (IsAdmin) OfferUndo(added, () => CalendarTaskRepository.DeleteTask(id, CurrentUser));
        else NotifyUser("Boards", added);
        return true;
    }

    /// <summary>The task a unit due or a retest waiting becomes: named, linked and assigned to the signed-in account.</summary>
    private static CalendarTask TrayDraft(TrayItem item, DateTime? day)
    {
        var draft = NewDraft(item.Kind, day);
        draft.Name = item.Due is { } due ? due.TaskName : $"Retest: {item.Title}";
        draft.Description = item.Detail;
        draft.UnitId = item.UnitId;
        draft.FollowUpId = item.FollowUpId;
        return draft;
    }
}

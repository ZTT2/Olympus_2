using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Boards;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// Kinds of planned work on Boards (BRD-02): the header's New menu offers Visit, Retest, Test due and Task, each opening the
/// side sheet with that kind; cards carry a kind pill and a visit's progress ("3 of 5 units tested").
/// </summary>
public partial class BoardsViewModel
{
    /// <summary>The kinds the New menu offers, in order.</summary>
    public IReadOnlyList<TaskKind> NewKinds => TaskKinds.All;

    /// <summary>New ▾ in the header: a new task of <paramref name="kind"/>, with no date yet, in the board's first To do column.</summary>
    [RelayCommand]
    private void NewOfKind(TaskKind kind)
    {
        if (!ClientAccess.CanEdit(CurrentUser)) return;
        if (!ShowsTaskTools && Tabs.FirstOrDefault(t => t.Kind == BoardTabKind.Board) is { } board) SelectedTab = board;
        var columnId = SelectedBoard?.FirstOf(BoardColumnType.ToDo)?.Id ?? 0;
        OpenEditor(null, NewDraft(kind), columnId, startUndated: true, $"{TaskKinds.Text(kind)} added");
    }

    /// <summary>A new task of <paramref name="kind"/> for the signed-in account, with no date.</summary>
    private static CalendarTask NewDraft(TaskKind kind, DateTime? day = null)
    {
        var start = (day ?? DateTime.Today).Date;
        return new CalendarTask
        {
            Kind = kind,
            IsScheduled = day is not null,
            StartAt = day is null ? start.AddHours(9) : start,
            EndAt = day is null ? start.AddHours(10) : start.AddDays(1),
            AssignedUserId = CurrentUserId,
            AssignedUserName = CurrentUser.DisplayName,
        };
    }

    /// <summary>Reads the visits' units and progress into <paramref name="tasks"/> (off the UI thread, in the board's read).</summary>
    private static List<CalendarTask> WithVisitUnits(List<CalendarTask> tasks)
    {
        CalendarTaskRepository.FillVisitUnits(tasks);
        return tasks;
    }
}

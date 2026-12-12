using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Services;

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
            StartAt = day is null ? AccountPreferences.Work().StartOn(start) : start,   // the usual start time (SET.09)
            EndAt = day is null ? AccountPreferences.Work().StartOn(start).AddHours(1) : start.AddDays(1),
            AssignedUserId = CurrentUserId,
            AssignedUserName = CurrentUser.DisplayName,
        };
    }

    /// <summary>A card's Open in Site Workspace (Ctrl+O, BRD-04): its unit, else its site, with the "From Boards" band.</summary>
    [RelayCommand]
    private void OpenCardInWorkspace(BoardCardViewModel? card)
    {
        if (card?.Tag is not CalendarTask { WorkSiteId: { } siteId } task) return;
        var request = task.UnitId is { } unitId ? SiteWorkspaceRequest.Unit(siteId, unitId) : SiteWorkspaceRequest.Site(siteId);
        SiteWorkspaceNavigator.Open(request with { ReturnLabel = $"Boards · {task.Name}", BoardTaskId = task.Id });
    }

    /// <summary>A card's Start Survey (a visit: the hub's Start Visit on its site) or Start Test (a retest or test due: on its unit).</summary>
    [RelayCommand]
    private void StartCardWork(BoardCardViewModel? card)
    {
        if (card?.Tag is not CalendarTask { WorkSiteId: { } siteId } task || TaskCards.WorkText(task) is null) return;
        var request = task.Kind == TaskKind.Visit ? SiteWorkspaceRequest.Site(siteId)
            : task.UnitId is { } unitId ? SiteWorkspaceRequest.Unit(siteId, unitId) : null;
        if (request is null) return;
        SiteWorkspaceNavigator.Open(request with { ReturnLabel = $"Boards · {task.Name}", BoardTaskId = task.Id, StartWork = true });
    }

    /// <summary>Reads the visits' units and progress into <paramref name="tasks"/> (off the UI thread, in the board's read).</summary>
    private static List<CalendarTask> WithVisitUnits(List<CalendarTask> tasks)
    {
        CalendarTaskRepository.FillVisitUnits(tasks);
        return tasks;
    }
}

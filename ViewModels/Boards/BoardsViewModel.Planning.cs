using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// Planning on Boards (Boards is where planning happens): Plan Week in the header, a jump to a given week or task from
/// another page (<see cref="BoardsNavigator"/>, <see cref="Show"/>), and the page header's view tabs and board picker (BRD-01).
/// </summary>
public partial class BoardsViewModel
{
    /// <summary>Plan Week is for administrators and physicists (it adds calendar tasks).</summary>
    public bool CanPlanWeek => CurrentUser.CanUsePhysicistApplications;

    /// <summary>
    /// Plan Week from the header: on the week the strip shows when the user moved it there (and Plan Week offers it), else
    /// Plan Week's own default (next week).
    /// </summary>
    [RelayCommand]
    private void PlanWeek() => PlanWeekFrom(WeekStart == MondayOf(DateTime.Today) ? null : WeekStart);

    /// <summary>Opens Plan Week; after Create Tasks the strip shows the planned week and the board is read again.</summary>
    private void PlanWeekFrom(DateTime? day)
    {
        if (!CanPlanWeek) return;
        WeekPlanInput? input = null;
        if (!Try("Plan Week", () => input = WeekPlanInput.Read(CurrentUser, DateTime.Today), failure: "Could not read the units due.")
            || input is null) return;
        var plan = new WeekPlanViewModel(Dialog, input);
        if (day is { } wanted && plan.Weeks.FirstOrDefault(w => w.Value == MondayOf(wanted)) is { } week) plan.Week = week;
        Dialog.CreateDialog(plan)
            .WithSuccessCallback(closed =>
            {
                if (closed.Result is not { } added) return;
                NotifyUser("Plan Week", $"{added.Plural("task")} added to the calendar");
                WeekStart = closed.Week.Value;
                TasksChanged();
            })
            .Dismissible()
            .Show();
    }

    /// <summary>
    /// Shows the week of <paramref name="day"/> on the week strip (opened if folded), on a board tab: the entry point for
    /// "plan this week" from another page.
    /// </summary>
    public void OpenWeek(DateTime day)
    {
        if (!ShowsTaskTools && Tabs.FirstOrDefault(t => t.Kind == BoardTabKind.Board) is { } board) SelectedTab = board;
        IsWeekStripOpen = _weekStripOpen = true;
        WeekStart = MondayOf(day);
    }

    /// <summary>Carries out a jump to Boards from another page (<see cref="BoardsNavigator"/>).</summary>
    public void Show(BoardsRequest request)
    {
        if (request.Day is { } day) OpenWeek(day);
        if (request.TaskId is { } id) OpenTask(id);
        if (request.PlanWeek) PlanWeekFrom(request.Day);
    }

    // ------------------------------------------------------------------ header: view tabs and board picker (BRD-01)

    /// <summary>The page's tabs, views only: Board (the board the picker chooses), My tasks, Unit pipeline, Archive.</summary>
    public IReadOnlyList<BoardTab> ViewTabs { get; } = new[]
    {
        new BoardTab(BoardTabKind.Board, "Board"),
        new BoardTab(BoardTabKind.MyTasks, "My tasks"),
        new BoardTab(BoardTabKind.UnitPipeline, "Unit pipeline"),
        new BoardTab(BoardTabKind.Archive, "Archive"),
    };

    /// <summary>The shared boards, for the header's board picker.</summary>
    public BulkObservableCollection<BoardTab> BoardChoices { get; } = new();

    [ObservableProperty] private BoardTab? _selectedView;
    [ObservableProperty] private BoardTab? _selectedBoardChoice;
    private bool _syncingViews;

    partial void OnSelectedViewChanged(BoardTab? value)
    {
        if (_syncingViews || value is null) return;
        SelectedTab = value.Kind == BoardTabKind.Board
            ? SelectedBoardChoice ?? BoardChoices.FirstOrDefault()
            : Tabs.FirstOrDefault(t => t.Kind == value.Kind);
    }

    partial void OnSelectedBoardChoiceChanged(BoardTab? value)
    {
        if (_syncingViews || value is null || !IsTaskBoard) return;
        SelectedTab = value;
    }

    /// <summary>The view tab and the picker follow <see cref="BoardsViewModel.SelectedTab"/>, the page's one selection.</summary>
    private void SyncViews()
    {
        _syncingViews = true;
        SelectedView = SelectedTab is { } tab ? ViewTabs.First(v => v.Kind == tab.Kind) : null;
        SelectedBoardChoice = SelectedTab is { Kind: BoardTabKind.Board } board
            ? BoardChoices.FirstOrDefault(b => b.Key == board.Key)
            : SelectedBoardChoice is { } kept && BoardChoices.Contains(kept) ? kept : BoardChoices.FirstOrDefault();
        _syncingViews = false;
    }
}

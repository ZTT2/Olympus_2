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

    /// <summary>Workload… in the header's menu (DSH-15, administrators): each physicist's sites and units due, with Reassign.</summary>
    [RelayCommand]
    private void ShowWorkload()
    {
        if (!IsAdmin) return;
        WorkloadViewModel? workload = null;
        if (!Try("Physicist Workload", () =>
            {
                var names = Models.Testing.PhysicistWorkload.PhysicistNames(CalendarTaskRepository.GetUsers(), EquipmentManager.GetUnits().Select(u => u.Owner));
                workload = new WorkloadViewModel(Dialog, CurrentUser, names);
            }, failure: "Could not read the physicists' workload.") || workload is null) return;
        Dialog.CreateDialog(workload)
            .WithSuccessCallback(closed =>
            {
                if (closed.Changed) TasksChanged();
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
    public IReadOnlyList<BoardViewTab> ViewTabs { get; } = new[]
    {
        new BoardViewTab(BoardTabKind.Board, "Board"),
        new BoardViewTab(BoardTabKind.MyTasks, "My tasks"),
        new BoardViewTab(BoardTabKind.UnitPipeline, "Unit pipeline"),
        new BoardViewTab(BoardTabKind.Archive, "Archive"),
        new BoardViewTab(BoardTabKind.Timeline, "Timeline"),
        new BoardViewTab(BoardTabKind.Deliverables, "Visit Deliverables"),
    };

    /// <summary>
    /// The tab count badges (BRD-01): open tasks on the board the picker shows, your open tasks, the units in the pipeline and the
    /// archived tasks. Read off the UI thread after each change to tasks.
    /// </summary>
    private void LoadCounts()
    {
        var boardId = (SelectedBoardChoice ?? BoardChoices.FirstOrDefault())?.BoardId;
        var userId = CurrentUserId;
        var user = CurrentUser;
        _ = Loading.RunHeavy("the tab counts", () =>
            (Tasks: CalendarTaskRepository.CountForTabs(boardId, userId, DateTime.Now),
             Covered: CalendarTaskRepository.CoveredTasks(Models.Planning.WorkCoverStore.For(user, DateTime.Now), DateTime.Now).Count(),   // Q16
             Pipeline: Models.Boards.UnitPipeline.Load(DateTime.Today).Sum(c => c.Units.Count)), counts =>
        {
            ViewTabs[0].Count = counts.Tasks.Board;
            ViewTabs[1].Count = counts.Tasks.Mine + counts.Covered;
            ViewTabs[2].Count = counts.Pipeline;
            ViewTabs[3].Count = counts.Tasks.Archived;
        });
    }

    /// <summary>The shared boards, for the header's board picker.</summary>
    public BulkObservableCollection<BoardTab> BoardChoices { get; } = new();

    [ObservableProperty] private BoardViewTab? _selectedView;
    [ObservableProperty] private BoardTab? _selectedBoardChoice;
    private bool _syncingViews;

    partial void OnSelectedViewChanged(BoardViewTab? value)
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
        LoadCounts();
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

/// <summary>A view tab of the Boards page header (Board, My tasks, Unit pipeline, Archive) with its count badge (BRD-01).</summary>
public sealed partial class BoardViewTab : ObservableObject
{
    public BoardViewTab(BoardTabKind kind, string title)
    {
        Kind = kind;
        Title = title;
    }

    public BoardTabKind Kind { get; }
    public string Title { get; }

    /// <summary>The badge's number; null until read (no badge).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CountText), nameof(HasCount))] private int? _count;

    public string CountText => Count?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? string.Empty;
    public bool HasCount => Count is not null;
}

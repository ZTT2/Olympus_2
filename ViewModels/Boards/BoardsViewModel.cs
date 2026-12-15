using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using Olympus_2.Views.Boards;
using ShadUI;

namespace Olympus_2.ViewModels.Boards;

/// <summary>What a tab of the Boards page shows.</summary>
public enum BoardTabKind
{
    /// <summary>One shared task board.</summary>
    Board,

    /// <summary>The signed-in account's tasks on every board, by column type.</summary>
    MyTasks,

    /// <summary>Units by work state; read-only.</summary>
    UnitPipeline,

    /// <summary>Archived tasks, as a list.</summary>
    Archive,

    /// <summary>Several weeks of tasks, one lane per person (BRD.14).</summary>
    Timeline,

    /// <summary>Each visit as a lane of deliverables; read-only (BRD.18).</summary>
    Deliverables
}

/// <summary>A tab of the Boards page.</summary>
public sealed record BoardTab(BoardTabKind Kind, string Title, int BoardId = 0)
{
    /// <summary>Identifies the tab across reloads, so the selection is kept.</summary>
    public string Key => Kind == BoardTabKind.Board ? $"board:{BoardId.ToString(CultureInfo.InvariantCulture)}" : Kind.ToString();
}

/// <summary>A choice in the Assignee filter; a null <see cref="UserId"/> is "Everyone".</summary>
public sealed record AssigneeChoice(int? UserId, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// Boards (physicist applications): shared task boards whose cards are the calendar's tasks, My tasks, the unit
/// pipeline and the archive. A card is dragged to another column to change its stage, onto a day of the week strip to
/// schedule it, and opened to edit it. Administrators add boards, edit columns and approve finished tasks.
/// </summary>
public partial class BoardsViewModel : PageViewModel, IKeptPage
{
    /// <summary>
    /// The tab the signed-in account last had open, kept with its sign-in (the <see cref="User"/> object of the
    /// session): coming back to the page opens it again, and the next sign-in starts on the first board.
    /// </summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<User, string> LastTabs = new();

    private static string? LastTab => GlobalConfig.currentUser is { } user && LastTabs.TryGetValue(user, out var key) ? key : null;

    private static void RememberTab(string key)
    {
        if (GlobalConfig.currentUser is { } user) LastTabs.AddOrUpdate(user, key);
    }

    [ObservableProperty] private DialogManager _dialog = new();
    [ObservableProperty] private ToastManager _toast = new();

    protected override ToastManager? Toasts => Toast;

    /// <summary>Null only after sign-out; treated as a non-admin with no id.</summary>
    private static User CurrentUser => GlobalConfig.currentUser ?? new User();
    private static int CurrentUserId => CurrentUser.UserId ?? -1;

    public bool IsAdmin => CurrentUser.IsAdministrator;

    private List<TaskBoard> _boards = new();
    private List<CalendarTask> _tasks = new();
    private List<PipelineColumn> _pipeline = new();
    private bool _settingTabs;

    public BoardsViewModel()
    {
        Dialog.Register<WeekPlanView, WeekPlanViewModel>();
        Dialog.Register<BoardEditorView, BoardEditorViewModel>();
        Dialog.Register<WorkloadView, WorkloadViewModel>();
        RegisterPlanDialogs();
        LoadTemplates();
        Board.Move = MoveCard;
        SetUpFilters();
        SetUpPlanFilters();
        BuildWeek();
        Reload();
    }

    // ------------------------------------------------------------------ tabs

    public BulkObservableCollection<BoardTab> Tabs { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTaskBoard), nameof(IsMyTasks), nameof(IsUnitPipeline), nameof(IsArchive), nameof(IsTimeline), nameof(IsDeliverables), nameof(ShowsBoard),
        nameof(ShowsTaskTools), nameof(CanEditBoard), nameof(CanCloseBoard), nameof(BoardHint), nameof(ShowsTray))]
    private BoardTab? _selectedTab;

    public bool IsTaskBoard => SelectedTab?.Kind == BoardTabKind.Board;
    public bool IsMyTasks => SelectedTab?.Kind == BoardTabKind.MyTasks;
    public bool IsUnitPipeline => SelectedTab?.Kind == BoardTabKind.UnitPipeline;
    public bool IsArchive => SelectedTab?.Kind == BoardTabKind.Archive;
    public bool IsTimeline => SelectedTab?.Kind == BoardTabKind.Timeline;
    public bool IsDeliverables => SelectedTab?.Kind == BoardTabKind.Deliverables;

    /// <summary>Every tab but the archive, the timeline and the visit deliverables shows a board.</summary>
    public bool ShowsBoard => SelectedTab is not null && !IsArchive && !IsTimeline && !IsDeliverables;

    /// <summary>The task filters, Add task and the week strip belong to the tabs whose cards are tasks.</summary>
    public bool ShowsTaskTools => IsTaskBoard || IsMyTasks;

    public bool CanEditBoard => IsAdmin && IsTaskBoard;
    public bool CanCloseBoard => CanEditBoard && SelectedBoard is { IsDefault: false };

    private TaskBoard? SelectedBoard => SelectedTab is { Kind: BoardTabKind.Board } tab ? _boards.FirstOrDefault(b => b.Id == tab.BoardId) : null;

    /// <summary>One line under the tabs saying what the tab is and how it works.</summary>
    public string BoardHint => SelectedTab?.Kind switch
    {
        BoardTabKind.Board => "Drag a card to another column to change its stage, or onto a day to schedule it. Ctrl+Left and Ctrl+Right move the selected card.",
        BoardTabKind.MyTasks => "Your tasks on every board, by stage.",
        BoardTabKind.UnitPipeline => "Units move by themselves as testing progresses. Open a card to work on the unit.",
        BoardTabKind.Archive => "Approved tasks that have left their board's Done column.",
        BoardTabKind.Timeline => "Several weeks of tasks, a lane per person; shaded days are away. Drag a bar to move a task, drag its right end to change its last day.",
        BoardTabKind.Deliverables => "Each visit of the last 60 days and the next 14, from testing to the report sent. Read from the tests, reviews and deliveries.",
        _ => string.Empty
    };

    partial void OnSelectedTabChanged(BoardTab? value)
    {
        SyncViews();
        if (_settingTabs || value is null) return;
        RememberTab(value.Key);
        LoadSelected();
    }

    /// <summary>Reads the boards again, rebuilds the tabs and reloads the selected one and the week strip.</summary>
    [RelayCommand]
    private void Reload()
    {
        _ = Loading.Run("the boards", () => TaskBoardManager.GetBoards(), boards =>
        {
            _boards = boards;
            UpdateLabelChoices();
            var keep = SelectedTab?.Key ?? LastTab;
            var tabs = boards.Select(b => new BoardTab(BoardTabKind.Board, b.Name, b.Id)).ToList();
            tabs.Add(new BoardTab(BoardTabKind.MyTasks, "My tasks"));
            tabs.Add(new BoardTab(BoardTabKind.UnitPipeline, "Unit pipeline"));
            tabs.Add(new BoardTab(BoardTabKind.Archive, "Archive"));
            tabs.Add(new BoardTab(BoardTabKind.Timeline, "Timeline"));
            tabs.Add(new BoardTab(BoardTabKind.Deliverables, "Visit Deliverables"));
            _settingTabs = true;
            Tabs.ReplaceAll(tabs);
            BoardChoices.ReplaceAll(tabs.Where(t => t.Kind == BoardTabKind.Board));
            SelectedTab = tabs.FirstOrDefault(t => t.Key == keep) ?? tabs.FirstOrDefault();
            _settingTabs = false;
            LoadSelected();
            LoadWeek();
            LoadTray();
            LoadCounts();
        });
        LoadFilters();
    }

    private void LoadSelected()
    {
        var tab = SelectedTab;
        var user = CurrentUser;
        var now = DateTime.Now;
        switch (tab?.Kind)
        {
            case BoardTabKind.Board:
                IsBoardLoading = true;
                _ = Loading.Run("the board", () => (Tasks: WithVisitUnits(CalendarTaskRepository.GetBoardTasks(tab.BoardId, now)), Pending: PendingSync.Load()), read =>
                {
                    if (!ReferenceEquals(tab, SelectedTab)) return;
                    PendingSync.Use(read.Pending);
                    _tasks = read.Tasks;
                    ShowTasks();
                });
                break;
            case BoardTabKind.MyTasks:
                IsBoardLoading = true;
                _ = Loading.Run("your tasks", () => (Tasks: WithVisitUnits(CalendarTaskRepository.GetTasksAssignedTo(user.UserId ?? -1, now)), Pending: PendingSync.Load()), read =>
                {
                    if (!ReferenceEquals(tab, SelectedTab)) return;
                    PendingSync.Use(read.Pending);
                    _tasks = read.Tasks;
                    ShowTasks();
                });
                break;
            case BoardTabKind.UnitPipeline:
                _ = Loading.Run("the unit pipeline", () => UnitPipeline.Load(DateTime.Today), columns =>
                {
                    if (!ReferenceEquals(tab, SelectedTab)) return;
                    _pipeline = columns;
                    ShowPipeline();
                });
                break;
            case BoardTabKind.Timeline:
                LoadTimeline();
                break;
            case BoardTabKind.Deliverables:
                LoadDeliverables();
                break;
            case BoardTabKind.Archive:
                LoadArchive();
                break;
        }
    }

    // ------------------------------------------------------------------ the board

    /// <summary>The board every tab but the archive shows.</summary>
    public BoardViewModel Board { get; } = new();

    [ObservableProperty] private string _summary = string.Empty;

    /// <summary>True when the selected tab has no card at all (drives the empty state under the columns).</summary>
    [ObservableProperty] private bool _hasNoCards;

    private BoardCardViewModel TaskCard(CalendarTask task, bool showBoard) =>
        TaskCards.Create(task, CurrentUser, showBoard, OpenCardCommand, ApproveCardCommand, notSynced: PendingSync.IsPending("CalendarTasks", task.Id),
            workspace: SiteWorkspaceNavigator.IsAvailable ? OpenCardInWorkspaceCommand : null,
            work: SiteWorkspaceNavigator.IsAvailable ? StartCardWorkCommand : null, plan: CardPlan);

    private void ShowPipeline()
    {
        Board.IsReadOnly = true;
        Board.CanCheck = false;
        var canSchedule = ClientAccess.CanEdit(CurrentUser);
        Board.Show(_pipeline.Select(column =>
        {
            var view = new BoardColumnViewModel($"state:{column.State}", column.Name)
            {
                AcceptsDrops = false,
                CountText = column.Units.Count.ToString(CultureInfo.CurrentCulture),
            };
            view.Cards.ReplaceAll(column.Units.Select(unit =>
            {
                var serial = unit.Due.Unit.SerialNumber;
                var offer = canSchedule && unit.CanSchedule && unit.Task is null;
                return new BoardCardViewModel($"unit:{unit.Due.Unit.id}", unit.Due.UnitLabel)
                {
                    Detail = string.Join(" · ", new[]
                    {
                        string.IsNullOrWhiteSpace(serial) ? null : $"S/N {serial}", Modalities.Normalize(unit.Due.Unit.Modality), unit.Due.SiteName
                    }.Where(s => !string.IsNullOrWhiteSpace(s))),
                    // A unit that is due says so; in the other columns the column is the state, and the chip is when it is next due.
                    Chip = unit.Due.IsOverdue ? null
                        : unit.Due.IsDueSoon ? unit.Due.StateText
                        : unit.Due.NextDue is null ? null : $"Next due {unit.Due.NextDueDisplay}",
                    Flag = unit.Due.IsOverdue ? unit.Due.StateText : null,
                    FlagKind = BoardFlagKind.Fail,
                    Footnote = unit.Task is { } task ? $"Task: {task.Name} · {task.CardDateText}" : null,
                    ActionText = offer ? "Schedule Task…" : null,
                    ActionIcon = Lucide.Avalonia.LucideIconKind.CalendarPlus,
                    ActionCommand = offer ? ScheduleUnitCommand : null,
                    OpenCommand = OpenCardCommand,
                    Tag = unit,
                };
            }));
            return view;
        }));
        var total = _pipeline.Sum(c => c.Units.Count);
        HasNoCards = total == 0;
        Summary = total == 0 ? "No units need work" : $"{total.Plural("unit")} in the pipeline";
    }

    // ------------------------------------------------------------------ moving, approving, deleting

    [RelayCommand]
    private void ApproveCard(BoardCardViewModel? card)
    {
        if (!IsAdmin || card?.Tag is not CalendarTask task) return;
        var finished = false;
        int? nextId = null;
        if (!Try("Boards", () => finished = CalendarTaskRepository.Approve(task.Id, CurrentUser, out nextId), failure: "Could not approve the task."))
        {
            // Refused (approved or deleted elsewhere, WP-74) or failed: read the tasks again so the card shows what is stored.
            TasksChanged();
            return;
        }
        if (!finished)
        {
            // Someone moved the card out of Done after this page loaded: nothing was approved.
            NotifyUser("Boards", "The task is no longer completed, so it was not approved", false);
            TasksChanged();
            return;
        }

        NotifyUser("Boards", $"Approved. It stays in Done for {ArchiveDaysText(task.ArchiveAfterDays)}, then moves to the Archive" +
                             (nextId is null ? "" : ". The next card of this repeating task is on the board"));
        TasksChanged();
    }

    private static string ArchiveDaysText(int days) => days.Plural("day");

    /// <summary>After a change to tasks: the selected tab and the week strip are read again.</summary>
    private void TasksChanged()
    {
        LoadSelected();
        LoadWeek();
        LoadTray();
        LoadCounts();
    }

    // ------------------------------------------------------------------ the task dialog

    /// <summary>Adds a task: in the column whose Add button was used, or in the board's first To do column.</summary>
    [RelayCommand]
    private void AddTask(BoardColumnViewModel? column)
    {
        if (!ShowsTaskTools) return;
        var columnId = (column?.Tag as TaskBoardColumn)?.Id
                       ?? SelectedBoard?.FirstOf(BoardColumnType.ToDo)?.Id
                       ?? 0;
        // A task added on a board starts with no date: it gets one in the dialog or by being dropped on a day.
        OpenEditor(null, null, columnId, startUndated: true, "Task added");
    }

    [RelayCommand]
    private void OpenCard(BoardCardViewModel? card)
    {
        switch (card?.Tag)
        {
            case CalendarTask task:
                OpenEditor(task, null, 0, false, "Task updated");
                break;
            case PipelineUnit unit:
                OpenPipelineUnit(unit);
                break;
        }
    }

    /// <summary>
    /// Opens the New task dialog for a unit whose test is due, pre-filled as the Dashboard's Schedule button does it
    /// (an all-day "Test due" task on the due date) and linked to the unit. Nothing is saved until Add task.
    /// </summary>
    [RelayCommand]
    private void ScheduleUnit(BoardCardViewModel? card)
    {
        if (card?.Tag is not PipelineUnit unit) return;
        var item = unit.Due;
        if (TestSchedule.HasOpenTask(item))
        {
            NotifyUser("Boards", "This test is already on the schedule", false);
            return;
        }

        var day = item.NextDue is { } due && due.Date >= DateTime.Today ? due.Date : DateTime.Today;
        var draft = new CalendarTask
        {
            Name = item.TaskName,
            Description = $"{item.Detail} · {item.StateText}",
            StartAt = day,
            EndAt = day.AddDays(1),
            AssignedUserId = CurrentUserId,
            AssignedUserName = CurrentUser.DisplayName,
            UnitId = item.Unit.id,
            Kind = TaskKind.TestDue,
        };
        OpenEditor(null, draft, 0, false, "Task added to the schedule");
    }

    // ------------------------------------------------------------------ boards and columns (administrators)

    [RelayCommand]
    private void AddBoard()
    {
        if (!IsAdmin) return;
        OpenBoardEditor(new TaskBoard { Columns = BoardRules.StarterColumns() }, "Board added");
    }

    [RelayCommand]
    private void EditColumns()
    {
        if (!CanEditBoard || SelectedBoard is not { } board) return;
        // A fresh read: the dialog edits its own copy, so Cancel leaves the page's board untouched.
        TaskBoard? copy = null;
        if (!Try("Boards", () => copy = TaskBoardManager.GetBoard(board.Id), failure: "Could not read the board.") || copy is null) return;
        OpenBoardEditor(copy, "Board saved");
    }

    private void OpenBoardEditor(TaskBoard board, string successMessage)
    {
        var editor = new BoardEditorViewModel(board, Dialog);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                if (editor.SavedBoardId is { } id) RememberTab(new BoardTab(BoardTabKind.Board, string.Empty, id).Key);
                SelectedTab = null;
                Reload();
                NotifyUser("Boards", successMessage);
            })
            .Show();
    }

    [RelayCommand]
    private void CloseBoard()
    {
        if (!CanCloseBoard || SelectedBoard is not { } board) return;
        Dialog.CreateDialog($"Close \"{board.Name}\"?", "The board is hidden from the Boards page. Its finished tasks stay in the Archive.")
            .WithPrimaryButton("Close Board", () =>
            {
                if (Try("Boards", () => TaskBoardManager.SetClosed(board.Id, true, CurrentUser)))
                {
                    SelectedTab = null;
                    Reload();
                    NotifyUser("Boards", "Board closed");
                }

                Dialog.Close(true);
            })
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    // ------------------------------------------------------------------ archive

    public BulkObservableCollection<CalendarTask> ArchivedTasks { get; } = new();
    public bool HasNoArchivedTasks => ArchivedTasks.Count == 0;

    /// <summary>The most tasks the Archive lists (the newest); tests lower it.</summary>
    public int ArchiveLimit { get; set; } = CalendarTaskRepository.DefaultArchiveLimit;

    /// <summary>True when the list hit <see cref="ArchiveLimit"/>, so older tasks may not be shown.</summary>
    [ObservableProperty] private bool _archiveCapped;

    /// <summary>The note shown when the list is capped (A03-11).</summary>
    public string ArchiveCapNote => $"Showing the latest {ArchiveLimit} tasks.";

    [ObservableProperty] private string _archiveSearch = string.Empty;
    partial void OnArchiveSearchChanged(string value)
    {
        if (IsArchive) LoadArchive();
    }

    private void LoadArchive()
    {
        var search = ArchiveSearch;
        _ = Loading.Run("the archive", () => CalendarTaskRepository.GetArchivedTasks(null, search, DateTime.Now, ArchiveLimit), tasks =>
        {
            if (!IsArchive || search != ArchiveSearch) return;   // another tab, or an older search
            ArchivedTasks.ReplaceAll(tasks);
            ArchiveCapped = tasks.Count >= ArchiveLimit;
            OnPropertyChanged(nameof(ArchiveCapNote));
            OnPropertyChanged(nameof(HasNoArchivedTasks));
            Summary = tasks.Count == 0 ? "No archived tasks" : tasks.Count.Plural("archived task");
        });
    }

    [RelayCommand]
    private void OpenArchivedTask(CalendarTask? task)
    {
        if (task is not null) OpenEditor(task, null, 0, false, "Task updated");
    }

    /// <summary>Puts an archived task back in its board's first To do column, open and unapproved (administrators).</summary>
    [RelayCommand]
    private void ReopenArchivedTask(CalendarTask? task)
    {
        if (!IsAdmin || task is null) return;
        TaskBoard? board = null;
        if (!Try("Boards", () => board = TaskBoardManager.GetBoard(task.BoardId))) return;
        // A task of a closed board comes back with its board: a hidden board must hold nothing open.
        if (board is { IsClosed: true } closed && !Try("Boards", () => TaskBoardManager.SetClosed(closed.Id, false, CurrentUser))) return;
        var reopenedBoard = board is { IsClosed: true };
        var column = board?.FirstOf(BoardColumnType.ToDo);
        if (column is null)
        {
            NotifyUser("Boards", "The task's board has no To do column", false);
            return;
        }

        CalendarTaskRepository.MoveResult? result = null;
        if (!Try("Boards", () => result = CalendarTaskRepository.MoveTask(task.Id, column.Id, -1, CurrentUser), failure: "Could not re-open the task.")) return;
        if (result is not { Moved: true })
        {
            NotifyUser("Boards", result?.Refusal ?? "The task could not be re-opened.", false);
            return;
        }

        NotifyUser("Boards", $"Re-opened in {board!.Name}: {column.Name}" + (reopenedBoard ? ". The board is open again" : ""));
        if (reopenedBoard)
        {
            Reload();   // the board's tab is back
            return;
        }

        LoadArchive();
        LoadWeek();
    }

    // ------------------------------------------------------------------ week strip

    /// <summary>The Monday of the week the strip shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WeekTitle))]
    private DateTime _weekStart = MondayOf(DateTime.Today);

    public BulkObservableCollection<WeekDayCell> WeekDays { get; } = new();

    /// <summary>Whether the last page had the week strip open: a laptop screen gets the room back, and it stays that way.</summary>
    private static bool _weekStripOpen = true;

    /// <summary>False when the week strip is folded to its header, which leaves the columns more height.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WeekStripToggleTip))]
    private bool _isWeekStripOpen = _weekStripOpen;

    public string WeekStripToggleTip => IsWeekStripOpen ? "Hide the days (more room for the board)" : "Show the days";

    [RelayCommand]
    private void ToggleWeekStrip()
    {
        IsWeekStripOpen = !IsWeekStripOpen;
        _weekStripOpen = IsWeekStripOpen;
    }

    /// <summary>The planning lane's title: its two weeks ("7 – 20 December"), or in the Month view the month ("December 2026").</summary>
    public string WeekTitle => IsMonthView
        ? MonthStart.ToString("MMMM yyyy", CultureInfo.CurrentCulture)
        : WeekStart.Month == WeekStart.AddDays(LaneDays - 1).Month
            ? $"{WeekStart.Day.ToString(CultureInfo.CurrentCulture)} – {WeekStart.AddDays(LaneDays - 1).ToString("d MMMM", CultureInfo.CurrentCulture)}"
            : $"{WeekStart.ToString("d MMM", CultureInfo.CurrentCulture)} – {WeekStart.AddDays(LaneDays - 1).ToString("d MMM", CultureInfo.CurrentCulture)}";

    /// <summary>The planning lane shows two weeks (BRD-10).</summary>
    public const int LaneDays = 14;

    /// <summary>
    /// The planning lane shows a whole month as a calendar (Monday-to-Sunday rows) instead of two weeks. A day still filters
    /// the board and still takes a dropped card. Kept for the next page, like the fold.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WeekTitle), nameof(IsTwoWeekView), nameof(LaneColumns), nameof(PreviousLaneTip), nameof(NextLaneTip),
        nameof(ThisLaneText))]
    private bool _isMonthView = _monthView;

    private static bool _monthView;

    /// <summary>The two-week lane (the default): the other half of the "2 weeks / Month" switch.</summary>
    public bool IsTwoWeekView
    {
        get => !IsMonthView;
        set => IsMonthView = !value;
    }

    /// <summary>Days to a row: 14 for the two-week lane, 7 for the month.</summary>
    public int LaneColumns => IsMonthView ? 7 : LaneDays;

    public string PreviousLaneTip => IsMonthView ? "Previous month" : "Previous week";
    public string NextLaneTip => IsMonthView ? "Next month" : "Next week";
    public string ThisLaneText => IsMonthView ? "This Month" : "This Week";

    /// <summary>The weekday names over the Month view's columns.</summary>
    public IReadOnlyList<string> WeekdayNames { get; } = MonthGrid.WeekdayNames();

    /// <summary>The first day of the month the Month view shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WeekTitle))]
    private DateTime _monthStart = MonthGrid.FirstOf(DateTime.Today);

    partial void OnIsMonthViewChanged(bool value)
    {
        _monthView = value;
        // This week's lane shows this month; another week's shows the month its first week ends in.
        if (value) MonthStart = MonthGrid.FirstOf(WeekStart == MondayOf(DateTime.Today) ? DateTime.Today : WeekStart.AddDays(6));
        else if (WeekStart.Month != MonthStart.Month || WeekStart.Year != MonthStart.Year) WeekStart = MonthGrid.MondayOf(MonthStart);
        BuildWeek();
        LoadWeek();
    }

    partial void OnMonthStartChanged(DateTime value)
    {
        if (!IsMonthView) return;
        BuildWeek();
        LoadWeek();
    }

    /// <summary>Open tasks with no date that the signed-in account would see on the Schedule if they had one.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(UnscheduledText), nameof(HasUnscheduled))]
    private int _unscheduledCount;

    public bool HasUnscheduled => UnscheduledCount > 0;
    public string UnscheduledText => UnscheduledCount.Plural("task has no date yet", "tasks have no date yet");

    private static DateTime MondayOf(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    partial void OnWeekStartChanged(DateTime value)
    {
        if (IsMonthView)
        {
            MonthStart = MonthGrid.FirstOf(value);   // a jump to a week (Plan Week, another page) shows its month
            return;
        }
        BuildWeek();
        LoadWeek();
    }

    /// <summary>Back a week, or in the Month view a month.</summary>
    [RelayCommand]
    private void PreviousWeek()
    {
        if (IsMonthView) MonthStart = MonthStart.AddMonths(-1);
        else WeekStart = WeekStart.AddDays(-7);
    }

    /// <summary>On a week, or in the Month view a month.</summary>
    [RelayCommand]
    private void NextWeek()
    {
        if (IsMonthView) MonthStart = MonthStart.AddMonths(1);
        else WeekStart = WeekStart.AddDays(7);
    }

    /// <summary>This week, or in the Month view this month.</summary>
    [RelayCommand]
    private void ThisWeek()
    {
        if (IsMonthView) MonthStart = MonthGrid.FirstOf(DateTime.Today);
        else WeekStart = MondayOf(DateTime.Today);
    }

    /// <summary>The lane's days: two weeks from <see cref="WeekStart"/>, or the Month view's whole weeks.</summary>
    private IReadOnlyList<DateTime> LaneDates() => IsMonthView
        ? MonthGrid.Days(MonthStart)
        : Enumerable.Range(0, LaneDays).Select(i => WeekStart.AddDays(i)).ToList();

    private void BuildWeek() => WeekDays.ReplaceAll(LaneDates().Select(day => new WeekDayCell(day)
    {
        IsFilterDay = DayFilter == day.Date,
        IsOtherMonth = IsMonthView && day.Month != MonthStart.Month,
    }));

    private void LoadWeek()
    {
        var dates = LaneDates();
        var first = dates[0];
        var last = dates[^1];
        var user = CurrentUser;
        _ = Loading.Run("the week",
            () => (Tasks: CalendarTaskRepository.GetTasksInRange(first, last, user), Unscheduled: CalendarTaskRepository.CountUnscheduled(user),
                   Sites: ShowHours ? EquipmentManager.GetSites() : new List<Sites>(), Days: Models.Planning.PlanningDays.Read(first, last)),
            data =>
            {
                if (WeekDays.Count == 0 || first != WeekDays[0].Date) return;
                foreach (var day in WeekDays)
                {
                    day.Show(data.Tasks.Where(t => t.StartAt < day.Date.AddDays(1) && t.EndAt > day.Date).ToList());
                    day.Shade(data.Days);
                }

                ShowDayLoads(data.Tasks, data.Sites);
                UnscheduledCount = data.Unscheduled;
            });
    }
}

/// <summary>A small chip on a day of the planning lane: the kind and the site's name ("Visit · Providence").</summary>
public sealed record DayChip(string Text, string Tip);

/// <summary>
/// One day of the Boards page planning lane (BRD-10): its name, how many tasks it has and up to three of them as chips, then
/// "+2 more". A click filters the board to the day; a card dropped on it is scheduled for it.
/// </summary>
public sealed partial class WeekDayCell : ObservableObject
{
    /// <summary>The chips a day shows before "+n more".</summary>
    public const int ChipLimit = 3;

    public WeekDayCell(DateTime date)
    {
        Date = date.Date;
    }

    public DateTime Date { get; }
    public bool IsToday => Date == DateTime.Today;
    public bool IsWeekend => Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    /// <summary>"Fri 11": today is drawn in the accent tint and named in <see cref="AccessibleName"/>, not in the narrow title.</summary>
    public string Title => Date.ToString("ddd d", CultureInfo.CurrentCulture);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))] private string _countText = string.Empty;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))] private string _firstTask = "—";

    /// <summary>Up to <see cref="ChipLimit"/> of the day's tasks.</summary>
    public BulkObservableCollection<DayChip> Chips { get; } = new();

    /// <summary>"+2 more", or empty.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMore))] private string _moreText = string.Empty;
    public bool HasMore => MoreText.Length > 0;

    /// <summary>Each person's hours that day (BRD.05), red when over capacity; empty while Show hours is off.</summary>
    public BulkObservableCollection<CardPill> Loads { get; } = new();

    /// <summary>True while a dragged card is over the day.</summary>
    [ObservableProperty] private bool _isDropTarget;

    /// <summary>True while the board is filtered to this day.</summary>
    [ObservableProperty] private bool _isFilterDay;

    /// <summary>In the Month view, a day of the month before or after, shown to fill its week (drawn quieter).</summary>
    public bool IsOtherMonth { get; init; }

    public string AccessibleName => $"{(IsToday ? "Today, " : "")}{Date.ToString("dddd d MMMM", CultureInfo.CurrentCulture)},{(CountText.Length == 0 ? "no tasks" : CountText + " tasks")}"
                                    + (ShadeTip is { } shade ? ", " + shade.Replace("\n", ", ") : string.Empty);

    public void Show(IReadOnlyList<CalendarTask> tasks)
    {
        CountText = tasks.Count == 0 ? string.Empty : tasks.Count.ToString(CultureInfo.CurrentCulture);
        FirstTask = tasks.Count == 0 ? "—" : tasks[0].Name + (tasks.Count > 1 ? $" +{tasks.Count - 1}" : "");
        Chips.ReplaceAll(tasks.Take(ChipLimit).Select(t => new DayChip(ChipText(t), $"{t.Name} · {t.ScheduleText}")));
        MoreText = tasks.Count > ChipLimit ? $"+{(tasks.Count - ChipLimit).ToString(CultureInfo.CurrentCulture)} more" : string.Empty;
    }

    /// <summary>The kind (for a plain task, its name) and the site's first word: "Visit · Providence", "Order toner".</summary>
    public static string ChipText(CalendarTask task)
    {
        var site = string.IsNullOrWhiteSpace(task.SiteName) ? null : task.SiteName!.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        var head = task.Kind == Olympus_2.Models.Boards.TaskKind.Task ? task.Name : task.KindText;
        return site is null ? head : $"{head} · {site}";
    }
}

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
    Archive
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
public partial class BoardsViewModel : PageViewModel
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
        Dialog.Register<TaskEditorView, TaskEditorViewModel>();
        Dialog.Register<BoardEditorView, BoardEditorViewModel>();
        Board.Move = MoveCard;
        BuildWeek();
        Reload();
    }

    // ------------------------------------------------------------------ tabs

    public BulkObservableCollection<BoardTab> Tabs { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTaskBoard), nameof(IsMyTasks), nameof(IsUnitPipeline), nameof(IsArchive), nameof(ShowsBoard),
        nameof(ShowsTaskTools), nameof(CanEditBoard), nameof(CanCloseBoard), nameof(BoardHint))]
    private BoardTab? _selectedTab;

    public bool IsTaskBoard => SelectedTab?.Kind == BoardTabKind.Board;
    public bool IsMyTasks => SelectedTab?.Kind == BoardTabKind.MyTasks;
    public bool IsUnitPipeline => SelectedTab?.Kind == BoardTabKind.UnitPipeline;
    public bool IsArchive => SelectedTab?.Kind == BoardTabKind.Archive;

    /// <summary>Every tab but the archive shows a board.</summary>
    public bool ShowsBoard => SelectedTab is not null && !IsArchive;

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
        _ => string.Empty
    };

    partial void OnSelectedTabChanged(BoardTab? value)
    {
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
            var keep = SelectedTab?.Key ?? LastTab;
            var tabs = boards.Select(b => new BoardTab(BoardTabKind.Board, b.Name, b.Id)).ToList();
            tabs.Add(new BoardTab(BoardTabKind.MyTasks, "My tasks"));
            tabs.Add(new BoardTab(BoardTabKind.UnitPipeline, "Unit pipeline"));
            tabs.Add(new BoardTab(BoardTabKind.Archive, "Archive"));
            _settingTabs = true;
            Tabs.ReplaceAll(tabs);
            SelectedTab = tabs.FirstOrDefault(t => t.Key == keep) ?? tabs.FirstOrDefault();
            _settingTabs = false;
            LoadSelected();
            LoadWeek();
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
                _ = Loading.Run("the board", () => (Tasks: CalendarTaskRepository.GetBoardTasks(tab.BoardId, now), Pending: PendingSync.Load()), read =>
                {
                    if (!ReferenceEquals(tab, SelectedTab)) return;
                    PendingSync.Use(read.Pending);
                    _tasks = read.Tasks;
                    ShowTasks();
                });
                break;
            case BoardTabKind.MyTasks:
                _ = Loading.Run("your tasks", () => (Tasks: CalendarTaskRepository.GetTasksAssignedTo(user.UserId ?? -1, now), Pending: PendingSync.Load()), read =>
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

    private void ShowTasks()
    {
        var tasks = _tasks.Where(Matches).ToList();
        Board.IsReadOnly = false;
        if (SelectedBoard is { } board)
        {
            Board.Show(board.Columns.Select(column =>
            {
                var cards = tasks.Where(t => t.ColumnId == column.Id).ToList();
                var all = _tasks.Count(t => t.ColumnId == column.Id);   // the limit counts every card, filtered out or not
                var view = new BoardColumnViewModel($"column:{column.Id}", column.Name)
                {
                    Kind = BoardRules.TypeText(column.Type),
                    Tag = column,
                    AddCommand = column.Type == BoardColumnType.Done ? null : AddTaskCommand,
                    CountText = BoardRules.CountText(column, all),
                    LimitReached = BoardRules.LimitReached(column, all),
                };
                view.Cards.ReplaceAll(cards.Select(t => TaskCard(t, showBoard: false)));
                return view;
            }));
        }
        else
        {
            // My tasks: one column per column type, whatever each board calls its columns.
            Board.Show(TaskCards.ByType(tasks, t => TaskCard(t, showBoard: true)));
        }

        HasNoCards = _tasks.Count == 0;
        var open = _tasks.Count(t => !t.IsCompleted);
        var waiting = _tasks.Count(t => t.IsAwaitingApproval);
        Summary = _tasks.Count == 0
            ? "No tasks"
            : $"{open} open" + (waiting > 0 ? $" · {waiting} awaiting approval" : "") + (IsFiltering ? $" · {tasks.Count} shown" : "");
    }

    private BoardCardViewModel TaskCard(CalendarTask task, bool showBoard) =>
        TaskCards.Create(task, CurrentUser, showBoard, OpenCardCommand, ApproveCardCommand, notSynced: PendingSync.IsPending("CalendarTasks", task.Id));

    private void ShowPipeline()
    {
        Board.IsReadOnly = true;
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

    // ------------------------------------------------------------------ filters

    public BulkObservableCollection<AssigneeChoice> Assignees { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsFiltering))]
    private AssigneeChoice? _selectedAssignee;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsFiltering))]
    private string _filterText = string.Empty;

    public bool IsFiltering => SelectedAssignee?.UserId is not null || !string.IsNullOrWhiteSpace(FilterText);

    partial void OnSelectedAssigneeChanged(AssigneeChoice? value) => ApplyFilter();
    partial void OnFilterTextChanged(string value) => ApplyFilter();

    [RelayCommand]
    private void ClearFilter()
    {
        FilterText = string.Empty;
        SelectedAssignee = Assignees.FirstOrDefault();
    }

    private void ApplyFilter()
    {
        if (ShowsTaskTools) ShowTasks();
    }

    private void LoadFilters() =>
        _ = Loading.Run("the people", () => CalendarTaskRepository.GetUsers(), users =>
        {
            var keep = SelectedAssignee?.UserId;
            Assignees.ReplaceAll(new[] { new AssigneeChoice(null, "Everyone") }
                .Concat(users.Select(u => new AssigneeChoice(u.UserId, u.DisplayName))));
            SelectedAssignee = Assignees.FirstOrDefault(a => a.UserId == keep) ?? Assignees.First();
        });

    private bool Matches(CalendarTask task)
    {
        if (!IsMyTasks && SelectedAssignee?.UserId is { } userId && task.AssignedUserId != userId) return false;
        if (string.IsNullOrWhiteSpace(FilterText)) return true;
        var text = FilterText.Trim();
        return new[] { task.Name, task.Description, task.LinkText, task.AssignedUserName, task.Notes }
            .Any(s => s.ContainsText(text, StringComparison.CurrentCultureIgnoreCase));
    }

    // ------------------------------------------------------------------ moving, approving, deleting

    /// <summary>The board's Move delegate: moves a task's card and says why when the move is refused.</summary>
    private bool MoveCard(BoardCardViewModel card, BoardColumnViewModel column, int index)
    {
        if (card.Tag is not CalendarTask task) return false;
        // My tasks: a type column means the first column of that type on the task's own board.
        var columnId = TaskCards.TargetColumnId(column, task, _boards);
        if (columnId == 0)
        {
            NotifyUser("Boards", $"\"{task.BoardName}\" has no {column.Name} column", false);
            return false;
        }

        if (columnId == task.ColumnId && column.Tag is BoardColumnType) return false;   // same stage on My tasks: nothing to do
        if (index >= 0 && column.Tag is TaskBoardColumn shown)
        {
            // The view counts the cards it shows; with a filter on, the column holds more. Land before the same card.
            var visible = column.Cards.Where(c => !ReferenceEquals(c, card)).ToList();
            index = index < visible.Count && visible[index].Tag is CalendarTask before
                ? _tasks.Where(t => t.ColumnId == shown.Id && t.Id != task.Id).ToList().FindIndex(t => t.Id == before.Id)
                : -1;
        }
        CalendarTaskRepository.MoveResult? result = null;
        if (!Try("Boards", () => result = CalendarTaskRepository.MoveTask(task.Id, columnId, column.Tag is BoardColumnType ? -1 : index, CurrentUser),
                failure: "Could not move the task.")) return false;
        if (result is not { Moved: true })
        {
            NotifyUser("Boards", result?.Refusal ?? "The task could not be moved.", false);
            return false;
        }

        if (result.Effect == MoveEffect.Complete)
            NotifyUser("Boards", IsAdmin ? "Task completed. Approve it to finish it" : "Task completed. Waiting for admin approval");
        TasksChanged();
        return true;
    }

    [RelayCommand]
    private void ApproveCard(BoardCardViewModel? card)
    {
        if (!IsAdmin || card?.Tag is not CalendarTask task) return;
        var finished = false;
        if (!Try("Boards", () => finished = CalendarTaskRepository.Approve(task.Id, CurrentUser), failure: "Could not approve the task."))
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

        NotifyUser("Boards", $"Approved. It stays in Done for {ArchiveDaysText(task.ArchiveAfterDays)}, then moves to the Archive");
        TasksChanged();
    }

    private static string ArchiveDaysText(int days) => days.Plural("day");

    /// <summary>After a change to tasks: the selected tab and the week strip are read again.</summary>
    private void TasksChanged()
    {
        LoadSelected();
        LoadWeek();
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
                OpenUnit?.Invoke(unit.Due.Unit);
                break;
        }
    }

    /// <summary>Opens a unit in Equipment Manager; set by the shell (the page has no reference to it).</summary>
    public Action<Units>? OpenUnit { get; set; }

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
        };
        OpenEditor(null, draft, 0, false, "Task added to the schedule");
    }

    private void OpenEditor(CalendarTask? task, CalendarTask? draft, int columnId, bool startUndated, string successMessage)
    {
        var editor = new TaskEditorViewModel(task, draft?.StartAt ?? DateTime.Today, Dialog, draft, columnId, startUndated) { AllowDelete = true };
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                if (editor.DeleteRequested)
                {
                    if (task is not null) ConfirmDelete(task);   // Delete Task… in the dialog: nothing was saved
                    return;
                }

                TasksChanged();
                NotifyUser("Boards", successMessage);
            })
            .Show();
    }

    /// <summary>Asks, then deletes the task (administrators; the repository checks again).</summary>
    private void ConfirmDelete(CalendarTask task) =>
        Dialog.CreateDialog($"Delete \"{task.Name}\"?", "The task and its images are removed from its board and the Schedule. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    if (Try("Boards", () => CalendarTaskRepository.DeleteTask(task.Id, CurrentUser), failure: "Could not delete the task."))
                    {
                        TasksChanged();
                        NotifyUser("Boards", "Task deleted");
                    }

                    Dialog.Close(true);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();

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

    public string WeekTitle => $"Week of {WeekStart.ToString("d MMMM", CultureInfo.CurrentCulture)}";

    /// <summary>Open tasks with no date that the signed-in account would see on the Schedule if they had one.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(UnscheduledText), nameof(HasUnscheduled))]
    private int _unscheduledCount;

    public bool HasUnscheduled => UnscheduledCount > 0;
    public string UnscheduledText => UnscheduledCount.Plural("task has no date yet", "tasks have no date yet");

    private static DateTime MondayOf(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    partial void OnWeekStartChanged(DateTime value)
    {
        BuildWeek();
        LoadWeek();
    }

    [RelayCommand]
    private void PreviousWeek() => WeekStart = WeekStart.AddDays(-7);

    [RelayCommand]
    private void NextWeek() => WeekStart = WeekStart.AddDays(7);

    [RelayCommand]
    private void ThisWeek() => WeekStart = MondayOf(DateTime.Today);

    private void BuildWeek() => WeekDays.ReplaceAll(Enumerable.Range(0, 7).Select(i => new WeekDayCell(WeekStart.AddDays(i))));

    private void LoadWeek()
    {
        var first = WeekStart;
        var user = CurrentUser;
        _ = Loading.Run("the week",
            () => (Tasks: CalendarTaskRepository.GetTasksInRange(first, first.AddDays(6), user), Unscheduled: CalendarTaskRepository.CountUnscheduled(user)),
            data =>
            {
                if (first != WeekStart) return;
                foreach (var day in WeekDays)
                    day.Show(data.Tasks.Where(t => t.StartAt < day.Date.AddDays(1) && t.EndAt > day.Date).ToList());
                UnscheduledCount = data.Unscheduled;
            });
    }

    /// <summary>Whether a card may be dropped on a day: a task card the signed-in account may change.</summary>
    public static bool CanDropOnDay(BoardCardViewModel? card) => card is { CanMove: true, Tag: CalendarTask { IsCompleted: false } };

    /// <summary>
    /// A card dropped on a day: the task moves to that day and keeps its time of day and length; a task with no date
    /// becomes an all-day task on that day.
    /// </summary>
    public bool DropOnDay(BoardCardViewModel card, WeekDayCell day)
    {
        if (!CanDropOnDay(card) || card.Tag is not CalendarTask task) return false;
        var (start, end) = BoardRules.MoveToDay(task.IsScheduled, task.StartAt, task.EndAt, day.Date);
        if (!Try("Boards", () => CalendarTaskRepository.SetSchedule(task.Id, start, end, CurrentUser), failure: "Could not schedule the task.")) return false;
        NotifyUser("Boards", $"Scheduled for {day.Date.ToString("dddd d MMMM", CultureInfo.CurrentCulture)}");
        TasksChanged();
        return true;
    }
}

/// <summary>One day of the Boards page week strip: its name, how many tasks it has and the first of them.</summary>
public sealed partial class WeekDayCell : ObservableObject
{
    public WeekDayCell(DateTime date)
    {
        Date = date.Date;
    }

    public DateTime Date { get; }
    public bool IsToday => Date == DateTime.Today;
    public string Title => Date.ToString("ddd d", CultureInfo.CurrentCulture) + (IsToday ? " · Today" : "");

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))] private string _countText = string.Empty;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))] private string _firstTask = "—";

    /// <summary>True while a dragged card is over the day.</summary>
    [ObservableProperty] private bool _isDropTarget;

    public string AccessibleName => $"{Date.ToString("dddd d MMMM", CultureInfo.CurrentCulture)}, {(CountText.Length == 0 ? "no tasks" : CountText + " tasks")}";

    public void Show(IReadOnlyList<CalendarTask> tasks)
    {
        CountText = tasks.Count == 0 ? string.Empty : tasks.Count.ToString(CultureInfo.CurrentCulture);
        FirstTask = tasks.Count == 0 ? "—" : tasks[0].Name + (tasks.Count > 1 ? $" +{tasks.Count - 1}" : "");
    }
}

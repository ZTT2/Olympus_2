using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class DashboardViewModel : PageViewModel, IKeptPage
{
    /* ===== Charts: every chart as a small-multiple card on the page (DSH-08) ===== */

    /// <summary>The charts last loaded, as data (the cards are built from them).</summary>
    public IReadOnlyList<DashboardChart> LoadedCharts { get; private set; } = Array.Empty<DashboardChart>();

    private void ShowCharts(IReadOnlyList<DashboardChart> charts)
    {
        LoadedCharts = charts;
        ChartCards = Arrange(Cards(charts), _state.CardOrder, _state.HiddenCards);
        if (DetailCard is { } open) DetailCard = ChartCards.FirstOrDefault(c => c.Title == open.Title);   // the detail follows a refresh
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitsAndSitesText))]
    private int _siteCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitsAndSitesText))]
    private int _unitCount;

    /// <summary>The Units by modality header: "18 units · 2 sites".</summary>
    public string UnitsAndSitesText =>
        UnitCount.Plural("unit") + " · " + SiteCount.Plural("site");

    /// <summary>Tooltip of <see cref="UnitsAndSitesText"/>: the units whose test is up to date.</summary>
    public string UpToDateText => $"{UpToDateCount} up to date · sites include archived ones";
    [ObservableProperty] private string _lastUpdated = string.Empty;

    /* ===== Schedule: month grid + the selected day's tasks ===== */
    [ObservableProperty] private DialogManager _dialog = new();
    [ObservableProperty] private ToastManager _toast = new();

    protected override ToastManager? Toasts => Toast;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedDateTitle))]
    [NotifyPropertyChangedFor(nameof(SelectedDateIsToday))]
    [NotifyPropertyChangedFor(nameof(ScheduleTitle))]
    [NotifyPropertyChangedFor(nameof(WeekStart))]
    [NotifyPropertyChangedFor(nameof(PeriodTitle))]
    private DateTime _selectedDate = DateTime.Today;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonthTitle))]
    [NotifyPropertyChangedFor(nameof(PeriodTitle))]
    private DateTime _displayMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PeriodSummary))]
    private string _taskSummary = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonthSummary))]
    [NotifyPropertyChangedFor(nameof(PeriodSummary))]
    private int _monthTaskCount;

    public string MonthSummary => MonthTaskCount switch
    {
        0 => "No tasks this month",
        1 => "Tasks on 1 day this month",
        _ => $"Tasks on {MonthTaskCount} days this month",
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedTask))]
    [NotifyPropertyChangedFor(nameof(CanEditSelectedTask))]
    [NotifyPropertyChangedFor(nameof(CanCompleteSelectedTask))]
    [NotifyPropertyChangedFor(nameof(CanApproveSelectedTask))]
    [NotifyPropertyChangedFor(nameof(HasSelectedTaskAttachments))]
    private CalendarTask? _selectedTask;

    /// <summary>The 42 cells (six weeks, Sunday first) of the month grid.</summary>
    public BulkObservableCollection<CalendarDayCell> CalendarDays { get; } = new();
    public BulkObservableCollection<CalendarTask> TasksForSelectedDate { get; } = new();
    public ObservableCollection<TaskAttachment> SelectedTaskAttachments { get; } = new();

    /// <summary>Weekday column headings, Sunday first, in the current culture.</summary>
    public IReadOnlyList<string> WeekdayNames { get; } =
        CultureInfo.CurrentCulture.DateTimeFormat.ShortestDayNames;

    public bool HasUnits => UnitCount > 0;

    /* ===== Tests due: units overdue, never tested or due within 30 days ===== */

    /// <summary>Overdue units, including units never tested.</summary>
    [ObservableProperty] private int _overdueCount;

    [ObservableProperty] private int _dueSoonCount;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpToDateText))]
    private int _upToDateCount;

    public BulkObservableCollection<DueItem> DueUnits { get; } = new();
    public bool HasDueUnits => DueUnits.Count > 0;
    public string DueSummary => $"{OverdueCount} overdue · {DueSoonCount} due within {TestSchedule.DueSoonDays} days";

    /// <summary>
    /// Opens the New task dialog pre-filled with an all-day "Test due" task for the unit on its due date (today when it
    /// is overdue, never tested or has no date), assigned to you. Nothing is saved until the dialog's Add task.
    /// </summary>
    [RelayCommand]
    private void ScheduleDueTest(DueItem? item)
    {
        if (item is null) return;
        if (TestSchedule.HasOpenTask(item))
        {
            NotifyUser("Calendar", "This test is already on the schedule", false);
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
            AssignedUserName = CurrentUser.DisplayName
        };
        OpenEditor(null, "Task added to the calendar", draft, day);
    }

    /// <summary>Test equipment whose calibration has expired, is due within 30 days, or isn't recorded.</summary>
    public BulkObservableCollection<CalibrationDueItem> DueCalibrations { get; } = new();

    public bool HasDueCalibrations => DueCalibrations.Count > 0;

    private void LoadDueCalibrations() =>
        _ = Loading.Run("test equipment calibrations", () => InstrumentManager.GetCalibrationsDue(DateTime.Today), items =>
        {
            DueCalibrations.ReplaceAll(items);
            OnPropertyChanged(nameof(HasDueCalibrations));
            _calibrationsKnown = true;
            RebuildWorklist();
            ShowTiles();
        });

    /// <summary>The units' schedule from the overview's read: the due counts and the units that need attention.</summary>
    private void ApplySchedule(IReadOnlyList<DueItem> schedule)
    {
        OverdueCount = schedule.Count(i => i.IsOverdue);
        DueSoonCount = schedule.Count(i => i.IsDueSoon);
        UpToDateCount = schedule.Count(i => i.State == DueState.UpToDate);
        DueUnits.ReplaceAll(schedule.Where(i => i.NeedsAttention));
        OnPropertyChanged(nameof(HasDueUnits));
        OnPropertyChanged(nameof(DueSummary));
    }

    /// <summary>QC and open follow-ups, one quiet line at the foot of the site list.</summary>
    [ObservableProperty] private string? _qcSummary;

    /// <summary>
    /// QC summary and the open follow-ups (the Follow-ups page's query) from the overview's read: the follow-ups tile, its
    /// "not yet reported" hint and the follow-up rows the notification centre shares.
    /// </summary>
    private void ApplyFollowUps(IReadOnlyList<TestIssue> issues, SitesAndUnits data, (int Due, int Missed, int Failed) qc, DateTime today)
    {
        var units = data.Units.Where(u => u.id is not null).GroupBy(u => u.id!.Value).ToDictionary(g => g.Key, g => g.First());
        var critical = issues.Count(i => i.Severity == TestIssues.Critical);
        // Escalated follow-ups (site not told after 7 days, Critical open over 30) first, then the oldest first.
        _followUpItems = issues.Select(i => WorkItem.For(i, units.GetValueOrDefault(i.UnitId), today))
            .OrderByDescending(r => r.IsEscalated).ToList();
        QcSummary = $"QC: {qc.Due} due · {qc.Missed} missed · {qc.Failed} out of limit   |   Follow-ups: {issues.Count} open" +
                    (critical > 0 ? $" ({critical} critical)" : "");
        OpenFollowUpCount = issues.Count;
        UnreportedFollowUpCount = issues.Count(i => i.IsOpen && i.NotifiedDate is null);
    }

    public DashboardViewModel()
    {
        // The editor dialog must be registered before AddTask/EditSelectedTask can open it.
        Dialog.Register<TaskEditorView, TaskEditorViewModel>();
        RegisterExportDialogs();
        RegisterPlanningDialogs();
        LoadState();   // the last visit's snapshot paints the tiles at once (DSH-28)
        Refresh();
        RefreshSchedule();   // the old Today panel's state, kept until Boards owns all task editing (handoffs.md)
        LoadBoardFilters();
    }

    private static User CurrentUser => GlobalConfig.currentUser ?? new User();
    private static int CurrentUserId => CurrentUser.UserId ?? -1;

    public bool IsAdmin => CurrentUser.IsAdministrator;
    public string MonthTitle => DisplayMonth.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
    public string SelectedDateTitle => SelectedDate.ToString("dddd, MMMM d", CultureInfo.CurrentCulture);

    /// <summary>The Today panel's title: "Today", or "Schedule" while another day is picked (the date is beside it).</summary>
    public string ScheduleTitle => SelectedDateIsToday ? "Today" : "Schedule";
    public bool SelectedDateIsToday => SelectedDate.Date == DateTime.Today;
    public bool HasTasksForSelectedDate => TasksForSelectedDate.Count > 0;
    public string ScheduleScopeText => IsAdmin ? "All team tasks" : "Tasks assigned to you";

    public bool HasSelectedTask => SelectedTask is not null;
    public bool HasSelectedTaskAttachments => SelectedTaskAttachments.Count > 0;
    public bool CanEditSelectedTask => IsAdmin && SelectedTask is not null;

    // Only the assigned user may mark a task complete.
    public bool CanCompleteSelectedTask =>
        SelectedTask is { IsCompleted: false } task && task.AssignedUserId == CurrentUserId;

    // Admin sign-off is only meaningful once the assigned user has completed the task.
    public bool CanApproveSelectedTask =>
        IsAdmin && SelectedTask is { IsCompleted: true, IsApproved: false };

    partial void OnSelectedDateChanged(DateTime value)
    {
        var month = new DateTime(value.Year, value.Month, 1);
        if (month != DisplayMonth)
        {
            DisplayMonth = month; // rebuilds the grid
        }
        else
        {
            foreach (var cell in CalendarDays) cell.IsSelected = cell.Date == value.Date;
        }
        if (_gridWeek == WeekStart)
        {
            foreach (var cell in WeekDays) cell.IsSelected = cell.Date == value.Date;
        }
        else
        {
            BuildWeek();
        }
        RefreshTasks();
    }

    partial void OnDisplayMonthChanged(DateTime value) => BuildMonth();

    partial void OnSelectedTaskChanged(CalendarTask? value)
    {
        foreach (var task in TasksForSelectedDate) task.IsSelected = ReferenceEquals(task, value);
        LoadSelectedTaskAttachments();
    }

    [RelayCommand]
    private void SelectTask(CalendarTask? task)
    {
        if (task is not null) SelectedTask = task;
    }

    /// <summary>Reloads the month grid and the selected day's tasks.</summary>
    public void RefreshSchedule()
    {
        BuildMonth();
        BuildWeek();
        RefreshTasks();
    }

    // The month and the day the lists were last loaded for: rows of another month or day never stay on screen.
    private DateTime? _gridMonth;
    private DateTime? _tasksDay;
    private int? _taskToKeep; // the selected task's id when the day changed, restored when the new day loads

    private void BuildMonth()
    {
        var first = DisplayMonth;
        if (_gridMonth != first)
        {
            _gridMonth = first;
            CalendarDays.Clear();
            MonthTaskCount = 0;
        }

        var gridStart = first.AddDays(-(int)first.DayOfWeek);
        var gridEnd = gridStart.AddDays(41);
        var user = CurrentUser;

        var board = BoardFilterId;
        _ = Loading.Run("the calendar", () => CalendarTaskRepository.GetTaskCountsByDay(gridStart, gridEnd, user, board), counts =>
        {
            CalendarDays.ReplaceAll(Enumerable.Range(0, 42).Select(i =>
            {
                var day = gridStart.AddDays(i);
                return new CalendarDayCell(day, day.Month == first.Month)
                {
                    TaskCount = counts.GetValueOrDefault(day),
                    IsSelected = day == SelectedDate.Date,
                };
            }));

            MonthTaskCount = counts.Keys.Count(d => d.Month == first.Month && d.Year == first.Year);
        });
    }

    /// <summary>Reloads the day's tasks and keeps the same task selected when it still exists.</summary>
    private void RefreshTasks()
    {
        var day = SelectedDate.Date;
        if (_tasksDay != day)
        {
            _tasksDay = day;
            _taskToKeep = SelectedTask?.Id;
            TasksForSelectedDate.Clear();
            TaskSummary = string.Empty;
            OnPropertyChanged(nameof(HasTasksForSelectedDate));
            SelectedTask = null;
        }

        var user = CurrentUser;
        var board = BoardFilterId;
        _ = Loading.Run("the day's tasks", () => CalendarTaskRepository.GetTasksForDay(day, user, board), tasks =>
        {
            var previouslySelectedId = _taskToKeep ?? SelectedTask?.Id;
            _taskToKeep = null;
            TasksForSelectedDate.ReplaceAll(PendingDeletes.Current.Visible(tasks, "CalendarTasks", t => t.Id));   // hidden while Undo is offered

            TaskSummary = tasks.Count switch
            {
                0 => "Nothing scheduled",
                1 => "1 task",
                _ => $"{tasks.Count} tasks",
            };
            OnPropertyChanged(nameof(HasTasksForSelectedDate));

            SelectedTask = tasks.FirstOrDefault(task => task.Id == previouslySelectedId) ?? tasks.FirstOrDefault();
        });
    }

    /// <summary>After a change: refresh the counts on the grid as well as the day's list.</summary>
    private void TasksChanged()
    {
        BuildMonth();
        BuildWeek();
        RefreshTasks();
        LoadBoardFilters();
    }

    private void LoadSelectedTaskAttachments()
    {
        SelectedTaskAttachments.Clear();
        OnPropertyChanged(nameof(HasSelectedTaskAttachments));
        if (SelectedTask is not { } task) return;
        _ = Loading.Run("the task's images", () => CalendarTaskRepository.GetAttachments(task.Id), attachments =>
        {
            if (!ReferenceEquals(SelectedTask, task)) return;   // another task was selected meanwhile
            foreach (var attachment in attachments) SelectedTaskAttachments.Add(attachment);
            OnPropertyChanged(nameof(HasSelectedTaskAttachments));
        });
    }

    [RelayCommand]
    private void SelectDay(CalendarDayCell? cell)
    {
        if (cell is not null) SelectedDate = cell.Date;
    }

    [RelayCommand]
    private void PreviousMonth() => DisplayMonth = DisplayMonth.AddMonths(-1);

    [RelayCommand]
    private void NextMonth() => DisplayMonth = DisplayMonth.AddMonths(1);

    [RelayCommand]
    private void GoToToday()
    {
        DisplayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        SelectedDate = DateTime.Today;
    }

    [RelayCommand]
    private void AddTask()
    {
        // Everyone can add tasks; the editor limits non-admins to assigning them to themselves.
        OpenEditor(null, "Task added to the calendar");
    }

    [RelayCommand]
    private void EditSelectedTask()
    {
        if (!CanEditSelectedTask || SelectedTask is null) return;
        OpenEditor(SelectedTask, "Task updated");
    }

    private void OpenEditor(CalendarTask? task, string successMessage, CalendarTask? draft = null, DateTime? day = null)
    {
        var editor = new TaskEditorViewModel(task, day ?? SelectedDate, Dialog, draft);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                var savedId = editor.SavedTaskId;
                if (editor.SavedStartAt is { } start) SelectedDate = start.Date;
                TasksChanged();
                SelectedTask = TasksForSelectedDate.FirstOrDefault(t => t.Id == savedId) ?? SelectedTask;
                NotifyUser("Calendar", successMessage);
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteSelectedTask()
    {
        if (!CanEditSelectedTask || SelectedTask is not { } task) return;

        Dialog.CreateDialog($"Delete \"{task.Name}\"?", "The task and its images are removed from the calendar. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    SelectedTask = null;
                    var actor = CurrentUser;
                    DeleteWithUndo("Calendar", "CalendarTasks", task.Id, $"task \"{task.Name}\"",
                        () => CalendarTaskRepository.DeleteTask(task.Id, actor), TasksChanged, "Could not delete the task.", TasksChanged);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    [RelayCommand]
    private void MarkSelectedComplete()
    {
        if (!CanCompleteSelectedTask || SelectedTask is null) return;

        var taskId = SelectedTask.Id;
        var removed = false;
        if (!Try("Calendar", () => removed = CalendarTaskRepository.MarkComplete(taskId, CurrentUserId),
                failure: "Could not mark the task complete.")) return;
        TasksChanged();
        NotifyUser("Calendar", removed
            ? "Task completed and approved, so it was removed from the calendar"
            : "Task marked complete. Waiting for admin approval");
    }

    [RelayCommand]
    private void ApproveSelected()
    {
        if (!CanApproveSelectedTask || SelectedTask is null) return;

        var taskId = SelectedTask.Id;
        var removed = false;
        if (!Try("Calendar", () => removed = CalendarTaskRepository.Approve(taskId, CurrentUser),
                failure: "Could not approve the task."))
        {
            // Refused (approved or deleted elsewhere, WP-74) or failed: read the tasks again so the day shows what is stored.
            TasksChanged();
            return;
        }
        TasksChanged();
        NotifyUser("Calendar", removed
            ? "Approved and removed from the calendar"
            : "Task approved");
    }

    /// <summary>Reads everything the Dashboard shows again.</summary>
    [RelayCommand]
    private void Refresh()
    {
        // Staged (DSH-22): the overview (tiles, headline, site rows) first; it starts the charts when it lands. Then the
        // calibrations tile, the week strip, drafts and reviews.
        LoadOverview();
        LoadDueCalibrations();
        LoadAgenda();
        LoadMyOpenDrafts();
        LoadReviewsForMe();
    }

    /// <summary>Kept between visits (FND-06): read again, keeping the scope and the "View all" choice.</summary>
    public void RefreshOnReturn() => Refresh();
}

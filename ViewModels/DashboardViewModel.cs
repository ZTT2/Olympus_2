using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;
using SkiaSharp;

namespace Olympus_2.ViewModels;

/// <summary>One named count of the chart shown, with its colour (drives both a pie chart and its legend).</summary>
public sealed record ChartSlice(string Name, int Count, string Color)
{
    public IBrush Brush { get; } = Avalonia.Media.Brush.Parse(Color);
}

/// <summary>One position dot under the chart carousel: a click shows that chart.</summary>
public sealed record ChartDot(int Index, string Title, bool IsCurrent, System.Windows.Input.ICommand Show)
{
    /// <summary>Tooltip and screen-reader name, e.g. "Chart 3 of 27: Units by Make".</summary>
    public string Label { get; init; } = Title;
}

public partial class DashboardViewModel : PageViewModel
{
    // Slice colours come from the theme's ChartSeries1..8 tokens; this gray ramp is the fallback
    // when a token cannot be found (for example before the theme is loaded).
    private const int SliceCount = DashboardCharts.MaxSlices;
    private static readonly string[] FallbackSliceColors =
        { "#E8E8E8", "#C6C6CA", "#A6A6AB", "#88888D", "#6C6C71", "#545458", "#404044", "#303034" };

    private static string SliceColor(int index)
    {
        var app = Avalonia.Application.Current;
        if (app != null
            && app.TryGetResource("ChartSeries" + (index % SliceCount + 1), app.ActualThemeVariant, out var found)
            && found is ISolidColorBrush brush)
            return brush.Color.ToString();
        return FallbackSliceColors[index % SliceCount];
    }

    /// <summary>Gap colour between pie slices: the card background of the current theme.</summary>
    private static string SliceSeparatorColor => ChartStyle.Background;

    /* ===== Charts: one panel that steps through them with its arrows ===== */

    /// <summary>The charts, in the order the arrows step through them (empty until the first load).</summary>
    public IReadOnlyList<DashboardChart> Charts { get; private set; } = Array.Empty<DashboardChart>();

    /// <summary>Which of <see cref="Charts"/> is shown.</summary>
    [ObservableProperty] private int _chartIndex;
    partial void OnChartIndexChanged(int value) => ShowChart();

    private DashboardChart? CurrentChart => ChartIndex >= 0 && ChartIndex < Charts.Count ? Charts[ChartIndex] : null;

    /// <summary>The panel's title: the name of the chart shown.</summary>
    public string ChartTitle => CurrentChart?.Title ?? DashboardCharts.ByModality;

    /// <summary>"2 of 5", beside the arrows.</summary>
    public string ChartPosition => Charts.Count == 0 ? string.Empty : $"{ChartIndex + 1} of {Charts.Count}";

    public bool CanStepCharts => Charts.Count > 1;
    public bool HasChartData => CurrentChart?.HasData == true;
    public string ChartEmptyText => CurrentChart?.EmptyText ?? "No units recorded yet";
    public bool IsPieChart => HasChartData && CurrentChart!.Kind == DashboardChartKind.Pie;

    /// <summary>A chart drawn on axes: columns, rows or a line.</summary>
    public bool IsColumnChart => HasChartData && CurrentChart!.Kind is DashboardChartKind.Columns or DashboardChartKind.Rows
        or DashboardChartKind.Line;

    /// <summary>What the chart shown counts and over which period (under the title).</summary>
    public string ChartNote => CurrentChart?.Note ?? string.Empty;

    /// <summary>One dot per chart under the carousel; the current one is filled.</summary>
    public IReadOnlyList<ChartDot> ChartDots { get; private set; } = Array.Empty<ChartDot>();

    /// <summary>
    /// The chart titles, in carousel order: the items of the "Go to chart" dropdown. A pick runs
    /// <see cref="GoToChartCommand"/>; the view then puts the dropdown back to its placeholder.
    /// </summary>
    public IReadOnlyList<string> ChartTitles { get; private set; } = Array.Empty<string>();

    [RelayCommand]
    private void GoToChart(int index)
    {
        if (index >= 0 && index < Charts.Count) ChartIndex = index;
    }

    /// <summary>The slices of a pie chart, or the columns of a column chart.</summary>
    public ISeries[] ChartSeries { get; private set; } = Array.Empty<ISeries>();
    public Axis[] ChartXAxes { get; private set; } = Array.Empty<Axis>();
    public Axis[] ChartYAxes { get; private set; } = Array.Empty<Axis>();

    /// <summary>The legend of a pie chart: each slice with its colour and count.</summary>
    public IReadOnlyList<ChartSlice> ChartLegend { get; private set; } = Array.Empty<ChartSlice>();

    /// <summary>The slices of the Equipment by Modality chart, whichever chart is shown.</summary>
    public IReadOnlyList<ChartSlice> ModalityBreakdown { get; private set; } = Array.Empty<ChartSlice>();

    /// <summary>The largest modality count: the full length of a bar in the modality strip (at least 1).</summary>
    public int ModalityMax => ModalityBreakdown.Count == 0 ? 1 : Math.Max(1, ModalityBreakdown.Max(s => s.Count));

    public bool HasModalityBreakdown => ModalityBreakdown.Count > 0;

    [RelayCommand]
    private void NextChart()
    {
        if (Charts.Count > 0) ChartIndex = (ChartIndex + 1) % Charts.Count;
    }

    [RelayCommand]
    private void PreviousChart()
    {
        if (Charts.Count > 0) ChartIndex = (ChartIndex - 1 + Charts.Count) % Charts.Count;
    }

    /// <summary>A count axis from zero in whole steps (no "0.5 units").</summary>
    private static Axis CountAxis()
    {
        var axis = ChartStyle.Axis(labeler: v => v.ToString("0", CultureInfo.CurrentCulture));
        axis.MinLimit = 0;
        axis.MinStep = 1;
        return axis;
    }

    private static IReadOnlyList<ChartSlice> Slices(DashboardChart chart) =>
        chart.Values.Select((v, i) => new ChartSlice(v.Name, v.Count, SliceColor(i))).ToList();

    private void ShowCharts(IReadOnlyList<DashboardChart> charts)
    {
        Charts = charts;
        // Replace the dropdown's items only when the titles change (they are fixed), so its selection is kept.
        if (!ChartTitles.SequenceEqual(charts.Select(c => c.Title)))
        {
            ChartTitles = charts.Select(c => c.Title).ToList();
            OnPropertyChanged(nameof(ChartTitles));
        }
        ModalityBreakdown = charts.FirstOrDefault(c => c.Title == DashboardCharts.ByModality) is { } modality
            ? Slices(modality)
            : Array.Empty<ChartSlice>();
        if (ChartIndex >= charts.Count) ChartIndex = 0;   // raises ShowChart through the property
        ShowChart();
        OnPropertyChanged(nameof(ModalityBreakdown));
        OnPropertyChanged(nameof(ModalityMax));
        OnPropertyChanged(nameof(HasModalityBreakdown));
        OnPropertyChanged(nameof(CanStepCharts));
    }

    /// <summary>Builds what the chart shown draws.</summary>
    private void ShowChart()
    {
        var chart = CurrentChart;
        ChartLegend = Array.Empty<ChartSlice>();
        ChartSeries = Array.Empty<ISeries>();
        ChartXAxes = Array.Empty<Axis>();
        ChartYAxes = Array.Empty<Axis>();
        if (chart is { HasData: true, Kind: DashboardChartKind.Pie })
        {
            ChartLegend = Slices(chart);
            // The outline separates slices; with a single slice it would only draw a stray line from the
            // centre to the edge, so leave it off.
            var separate = ChartLegend.Count(s => s.Count > 0) > 1;
            ChartSeries = ChartLegend
                .Select(s => (ISeries)new PieSeries<int>
                {
                    Values = new[] { s.Count },
                    Name = s.Name,
                    Fill = new SolidColorPaint(SKColor.Parse(s.Color)),
                    Stroke = separate ? new SolidColorPaint(SKColor.Parse(SliceSeparatorColor)) { StrokeThickness = 2 } : null
                })
                .ToArray();
        }
        else if (chart is { HasData: true, Kind: DashboardChartKind.Columns or DashboardChartKind.Line })
        {
            var values = chart.Values.Select(v => (double?)v.Count);
            ChartSeries = new ISeries[]
            {
                chart.Kind == DashboardChartKind.Line
                    ? ChartStyle.Line(chart.Title, values, SliceColor(0))
                    : ChartStyle.Columns(chart.Title, values, SliceColor(0))
            };
            ChartXAxes = new[] { ChartStyle.Axis(chart.Values.Select(v => v.Name).ToArray()) };
            ChartYAxes = new[] { CountAxis() };
        }
        else if (chart is { HasData: true, Kind: DashboardChartKind.Rows })
        {
            // A row chart draws its first value at the bottom; reverse so the largest is on top.
            var rows = chart.Values.Reverse().ToList();
            ChartSeries = new ISeries[] { ChartStyle.Rows(chart.Title, rows.Select(v => (double?)v.Count), SliceColor(0)) };
            ChartXAxes = new[] { CountAxis() };
            ChartYAxes = new[] { ChartStyle.Axis(rows.Select(v => ChartStyle.ShortName(v.Name, 28)).ToArray()) };
        }

        ChartDots = Charts.Select((c, i) => new ChartDot(i, c.Title, i == ChartIndex, GoToChartCommand)
        {
            Label = $"Chart {i + 1} of {Charts.Count}: {c.Title}"
        }).ToList();

        foreach (var name in new[]
                 {
                     nameof(ChartTitle), nameof(ChartPosition), nameof(HasChartData), nameof(ChartEmptyText), nameof(IsPieChart),
                     nameof(IsColumnChart), nameof(ChartSeries), nameof(ChartXAxes), nameof(ChartYAxes), nameof(ChartLegend),
                     nameof(ChartNote), nameof(ChartDots)
                 })
            OnPropertyChanged(name);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitsAndSitesText))]
    private int _siteCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitsAndSitesText))]
    private int _unitCount;

    /// <summary>The Units by modality header: "18 units · 2 sites".</summary>
    public string UnitsAndSitesText =>
        (UnitCount == 1 ? "1 unit" : $"{UnitCount} units") + " · " + (SiteCount == 1 ? "1 site" : $"{SiteCount} sites");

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

    /// <summary>Adds an all-day "Test due" task for the unit on its due date (today when overdue), assigned to you.</summary>
    [RelayCommand]
    private void ScheduleDueTest(DueItem? item)
    {
        if (item is null) return;
        if (TestSchedule.HasOpenTask(item.TaskName))
        {
            NotifyUser("Calendar", "This test is already on the schedule", false);
            return;
        }

        var day = item.NextDue is { } due && due.Date >= DateTime.Today ? due.Date : DateTime.Today;
        var task = new CalendarTask
        {
            Name = item.TaskName,
            Description = $"{item.Detail} · {item.StateText}",
            StartAt = day,
            EndAt = day.AddDays(1),
            AssignedUserId = CurrentUserId,
            AssignedUserName = CurrentUser.DisplayName
        };
        if (!Try("Calendar",
                () => CalendarTaskRepository.SaveTask(task, Array.Empty<TaskAttachment>(), Array.Empty<int>(), CurrentUser),
                failure: "Could not add the task.")) return;

        SelectedDate = day;
        TasksChanged();
        SelectedTask = TasksForSelectedDate.FirstOrDefault(t => t.Id == task.Id) ?? SelectedTask;
        NotifyUser("Calendar", $"Added to the schedule for {day.ToString("d", CultureInfo.CurrentCulture)}");
    }

    /// <summary>Test equipment whose calibration has expired, is due within 30 days, or isn't recorded.</summary>
    public BulkObservableCollection<CalibrationDueItem> DueCalibrations { get; } = new();

    public bool HasDueCalibrations => DueCalibrations.Count > 0;

    private void LoadDueCalibrations() =>
        _ = Loading.Run("test equipment calibrations", () => InstrumentManager.GetCalibrationsDue(DateTime.Today), items =>
        {
            DueCalibrations.ReplaceAll(items);
            OnPropertyChanged(nameof(HasDueCalibrations));
            RebuildWorklist();
        });

    private void LoadDueUnits() =>
        _ = Loading.Run("the tests due",
            () => TestSchedule.GetSchedule(EquipmentManager.GetUnits(), EquipmentManager.GetSites(), DateTime.Today),
            schedule =>
            {
                OverdueCount = schedule.Count(i => i.IsOverdue);
                DueSoonCount = schedule.Count(i => i.IsDueSoon);
                UpToDateCount = schedule.Count(i => i.State == DueState.UpToDate);
                DueUnits.ReplaceAll(schedule.Where(i => i.NeedsAttention));
                OnPropertyChanged(nameof(HasDueUnits));
                OnPropertyChanged(nameof(DueSummary));
                RebuildWorklist();
            });

    /// <summary>QC and open follow-ups, one quiet line at the foot of the worklist.</summary>
    [ObservableProperty] private string? _qcSummary;

    /// <summary>
    /// QC summary and the open follow-ups (the Follow-ups page's query): the follow-ups tile, its "not yet reported" hint
    /// and the worklist's Follow-ups group.
    /// </summary>
    private void LoadQcAndFollowUps() =>
        _ = Loading.Run("the QC and follow-up summary", () =>
        {
            var (due, missed, failed) = Olympus_2.Models.Qc.QualityControl.Summary(DateTime.Today);
            var issues = TestIssues.Get();
            var units = EquipmentManager.GetUnits().Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
            var critical = issues.Count(i => i.Severity == TestIssues.Critical);
            var untold = issues.Count(i => i.IsOpen && i.NotifiedDate is null);
            var rows = issues.Select(i => WorkItem.For(i, units.GetValueOrDefault(i.UnitId), DateTime.Today)).ToList();
            return (due, missed, failed, open: issues.Count, critical, untold, rows);
        }, summary =>
        {
            QcSummary = $"QC: {summary.due} due · {summary.missed} missed · {summary.failed} out of limit this week   |   Follow-ups: {summary.open} open" +
                        (summary.critical > 0 ? $" ({summary.critical} critical)" : "");
            OpenFollowUpCount = summary.open;
            UnreportedFollowUpCount = summary.untold;
            _followUpItems = summary.rows;
            RebuildWorklist();
        });

    public DashboardViewModel()
    {
        // The editor dialog must be registered before AddTask/EditSelectedTask can open it.
        Dialog.Register<TaskEditorView, TaskEditorViewModel>();
        Refresh();
        RefreshSchedule();
        _ = new WeakThemeSubscription<DashboardViewModel>(this, vm => vm.RedrawChartsForTheme());
    }

    /// <summary>
    /// Rebuilds the chart shown, its legend and the Equipment by Modality key from the charts already loaded: slice colours are
    /// read from the theme when they are built, so a theme change would otherwise leave the old colours until the next refresh.
    /// </summary>
    public void RedrawChartsForTheme() => ShowCharts(Charts);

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

        _ = Loading.Run("the calendar", () => CalendarTaskRepository.GetTaskCountsByDay(gridStart, gridEnd, user), counts =>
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
        _ = Loading.Run("the day's tasks", () => CalendarTaskRepository.GetTasksForDay(day, user), tasks =>
        {
            var previouslySelectedId = _taskToKeep ?? SelectedTask?.Id;
            _taskToKeep = null;
            TasksForSelectedDate.ReplaceAll(tasks);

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
    }

    private void LoadSelectedTaskAttachments()
    {
        SelectedTaskAttachments.Clear();
        if (SelectedTask is not null)
        {
            foreach (var attachment in CalendarTaskRepository.GetAttachments(SelectedTask.Id))
            {
                SelectedTaskAttachments.Add(attachment);
            }
        }
        OnPropertyChanged(nameof(HasSelectedTaskAttachments));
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

    private void OpenEditor(CalendarTask? task, string successMessage)
    {
        var editor = new TaskEditorViewModel(task, SelectedDate, Dialog);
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

        Dialog.CreateDialog($"Delete \"{task.Name}\"?", "The task and its images are removed from the calendar. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    if (Try("Calendar", () => CalendarTaskRepository.DeleteTask(task.Id, CurrentUser),
                            failure: "Could not delete the task."))
                    {
                        SelectedTask = null;
                        TasksChanged();
                        NotifyUser("Calendar", "Task deleted");
                    }
                    Dialog.Close(true);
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
        if (!Try("Calendar", () => removed = CalendarTaskRepository.Approve(taskId, CurrentUserId),
                failure: "Could not approve the task.")) return;
        TasksChanged();
        NotifyUser("Calendar", removed
            ? "Approved and removed from the calendar"
            : "Task approved");
    }

    /// <summary>Reads everything the Dashboard shows again.</summary>
    [RelayCommand]
    private void Refresh()
    {
        _ = Loading.Run("sites and units", () => (Sites: EquipmentManager.GetSites(), Units: EquipmentManager.GetUnits()), data =>
        {
            SiteCount = data.Sites.Count;
            UnitCount = data.Units.Count;
            LastUpdated = "Last updated " + DateTime.Now.ToString("g", CultureInfo.CurrentCulture);
            OnPropertyChanged(nameof(HasUnits));
        });
        _ = Loading.Run("the dashboard charts",
            () => DashboardCharts.Load(EquipmentManager.GetUnits(), EquipmentManager.GetSites(), DateTime.Today), ShowCharts);
        LoadDueUnits();
        LoadDueCalibrations();
        LoadQcAndFollowUps();
    }
}

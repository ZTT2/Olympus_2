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

/// <summary>One slice of the modality breakdown (drives both the pie chart and its legend).</summary>
public sealed record ModalitySlice(string Name, int Count, string Color)
{
    public IBrush Brush { get; } = Avalonia.Media.Brush.Parse(Color);
}

public partial class DashboardViewModel : PageViewModel
{
    // Slice colours come from the theme's ChartSeries1..8 tokens; this gray ramp is the fallback
    // when a token cannot be found (for example before the theme is loaded).
    private const int SliceCount = 8;
    private static readonly string[] FallbackSliceColors =
        { "#E8E8E8", "#C6C6CA", "#A6A6AB", "#88888D", "#6C6C71", "#545458", "#404044", "#303034" };

    private static string SliceColor(int index)
    {
        var app = Avalonia.Application.Current;
        if (app != null
            && app.TryGetResource("ChartSeries" + (index + 1), app.ActualThemeVariant, out var found)
            && found is ISolidColorBrush brush)
            return brush.Color.ToString();
        return FallbackSliceColors[index];
    }
    private const int SliceShades = 7;

    /// <summary>Slice colour ramp, strongest first: the theme's text colour fading toward its card colour.</summary>
    private static string SliceColor(int index) =>
        ChartStyle.Blend(ChartStyle.Primary, ChartStyle.Background, 0.7 * index / (SliceShades - 1));

    public ISeries[] Series { get; set; } = Array.Empty<ISeries>();

    /// <summary>Gap colour between pie slices: the card background of the current theme.</summary>
    private static string SliceSeparatorColor => ChartStyle.Background;

    public IReadOnlyList<ModalitySlice> ModalityBreakdown { get; private set; } = Array.Empty<ModalitySlice>();

    [ObservableProperty] private EquipmentManager _equipmentManager = new();
    [ObservableProperty] private int _subfacilityCount;
    [ObservableProperty] private int _unitCount;
    [ObservableProperty] private string _lastUpdated = string.Empty;

    /* ===== Schedule: month grid + the selected day's tasks ===== */
    [ObservableProperty] private DialogManager _dialog = new();
    [ObservableProperty] private ToastManager _toast = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedDateTitle))]
    [NotifyPropertyChangedFor(nameof(SelectedDateIsToday))]
    private DateTime _selectedDate = DateTime.Today;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonthTitle))]
    private DateTime _displayMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    [ObservableProperty] private string _taskSummary = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonthSummary))]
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
    public ObservableCollection<CalendarDayCell> CalendarDays { get; } = new();
    public ObservableCollection<CalendarTask> TasksForSelectedDate { get; } = new();
    public ObservableCollection<TaskAttachment> SelectedTaskAttachments { get; } = new();

    /// <summary>Weekday column headings, Sunday first, in the current culture.</summary>
    public IReadOnlyList<string> WeekdayNames { get; } =
        CultureInfo.CurrentCulture.DateTimeFormat.ShortestDayNames;

    public bool HasUnits => UnitCount > 0;

    /* ===== Tests due: units overdue, never tested or due within 30 days ===== */

    /// <summary>Overdue units, including units never tested.</summary>
    [ObservableProperty] private int _overdueCount;

    [ObservableProperty] private int _dueSoonCount;
    [ObservableProperty] private int _upToDateCount;

    public ObservableCollection<DueItem> DueUnits { get; } = new();
    public bool HasDueUnits => DueUnits.Count > 0;
    public string DueSummary => $"{OverdueCount} overdue · {DueSoonCount} due within {TestSchedule.DueSoonDays} days";

    /// <summary>Adds an all-day "Test due" task for the unit on its due date (today when overdue), assigned to you.</summary>
    [RelayCommand]
    private void ScheduleDueTest(DueItem? item)
    {
        if (item is null) return;
        if (TestSchedule.HasOpenTask(item.TaskName))
        {
            ShowToast("This test is already on the schedule");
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
        try
        {
            CalendarTaskRepository.SaveTask(task, Array.Empty<TaskAttachment>(), Array.Empty<int>(), CurrentUser);
            SelectedDate = day;
            TasksChanged();
            SelectedTask = TasksForSelectedDate.FirstOrDefault(t => t.Id == task.Id) ?? SelectedTask;
            ShowToast($"Added to the schedule for {day.ToString("d", CultureInfo.CurrentCulture)}");
        }
        catch (Exception e)
        {
            ShowToast($"Could not add the task: {e.Message}");
        }
    }

    /// <summary>Test equipment whose calibration has expired, is due within 30 days, or isn't recorded.</summary>
    public ObservableCollection<CalibrationDueItem> DueCalibrations { get; } = new();

    public bool HasDueCalibrations => DueCalibrations.Count > 0;

    private void LoadDueCalibrations()
    {
        DueCalibrations.Clear();
        try
        {
            foreach (var item in InstrumentManager.GetCalibrationsDue(DateTime.Today)) DueCalibrations.Add(item);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not check test equipment calibrations: {e.Message}");
        }

        OnPropertyChanged(nameof(HasDueCalibrations));
    }

    private void LoadDueUnits(IReadOnlyList<Units> units, IReadOnlyList<Sites> sites)
    {
        DueUnits.Clear();
        try
        {
            var schedule = TestSchedule.GetSchedule(units, sites, DateTime.Today);
            OverdueCount = schedule.Count(i => i.IsOverdue);
            DueSoonCount = schedule.Count(i => i.IsDueSoon);
            UpToDateCount = schedule.Count(i => i.State == DueState.UpToDate);
            foreach (var item in schedule.Where(i => i.NeedsAttention)) DueUnits.Add(item);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not work out which tests are due: {e.Message}");
        }

        OnPropertyChanged(nameof(HasDueUnits));
        OnPropertyChanged(nameof(DueSummary));
        LoadQcAndFollowUps();
    }

    /// <summary>QC and open follow-ups, one line under the due list.</summary>
    [ObservableProperty] private string? _qcSummary;

    private void LoadQcAndFollowUps()
    {
        try
        {
            var (due, missed, failed) = Olympus_2.Models.Qc.QualityControl.Summary(DateTime.Today);
            var issues = Olympus_2.Models.Testing.TestIssues.Get();
            var critical = issues.Count(i => i.Severity == Olympus_2.Models.Testing.TestIssues.Critical);
            QcSummary = $"QC: {due} due · {missed} missed · {failed} out of limit this week   |   Follow-ups: {issues.Count} open" +
                        (critical > 0 ? $" ({critical} critical)" : "");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not summarise QC: {e.Message}");
            QcSummary = null;
        }
    }

    public DashboardViewModel()
    {
        // The editor dialog must be registered before AddTask/EditSelectedTask can open it.
        Dialog.Register<TaskEditorView, TaskEditorViewModel>();
        Refresh();
        RefreshSchedule();
    }

    private static User CurrentUser => GlobalConfig.currentUser ?? new User();
    private static int CurrentUserId => CurrentUser.UserId ?? -1;

    public bool IsAdmin => CurrentUser.IsAdministrator;
    public string MonthTitle => DisplayMonth.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
    public string SelectedDateTitle => SelectedDate.ToString("dddd, MMMM d", CultureInfo.CurrentCulture);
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
        RefreshTasks();
    }

    private void BuildMonth()
    {
        var first = DisplayMonth;
        var gridStart = first.AddDays(-(int)first.DayOfWeek);
        var gridEnd = gridStart.AddDays(41);

        Dictionary<DateTime, int> counts;
        try
        {
            counts = CalendarTaskRepository.GetTaskCountsByDay(gridStart, gridEnd, CurrentUser);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load calendar tasks: {e.Message}");
            counts = new Dictionary<DateTime, int>();
        }

        CalendarDays.Clear();
        for (var i = 0; i < 42; i++)
        {
            var day = gridStart.AddDays(i);
            CalendarDays.Add(new CalendarDayCell(day, day.Month == first.Month)
            {
                TaskCount = counts.GetValueOrDefault(day),
                IsSelected = day == SelectedDate.Date,
            });
        }

        MonthTaskCount = counts.Keys.Count(d => d.Month == first.Month && d.Year == first.Year);
    }

    /// <summary>Reloads the day's tasks and keeps the same task selected when it still exists.</summary>
    private void RefreshTasks()
    {
        var day = SelectedDate.Date;
        var previouslySelectedId = SelectedTask?.Id;

        List<CalendarTask> tasks;
        try
        {
            tasks = CalendarTaskRepository.GetTasksForDay(day, CurrentUser);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load calendar tasks: {e.Message}");
            tasks = new List<CalendarTask>();
        }

        TasksForSelectedDate.Clear();
        foreach (var task in tasks) TasksForSelectedDate.Add(task);

        TaskSummary = tasks.Count switch
        {
            0 => "Nothing scheduled",
            1 => "1 task",
            _ => $"{tasks.Count} tasks",
        };
        OnPropertyChanged(nameof(HasTasksForSelectedDate));

        SelectedTask = tasks.FirstOrDefault(task => task.Id == previouslySelectedId) ?? tasks.FirstOrDefault();
    }

    /// <summary>After a change: refresh the counts on the grid as well as the day's list.</summary>
    private void TasksChanged()
    {
        BuildMonth();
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
                ShowToast(successMessage);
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
                    try
                    {
                        CalendarTaskRepository.DeleteTask(task.Id, CurrentUser);
                        SelectedTask = null;
                        TasksChanged();
                        ShowToast("Task deleted");
                    }
                    catch (Exception e)
                    {
                        ShowToast(e.Message);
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

        var removed = CalendarTaskRepository.MarkComplete(SelectedTask.Id, CurrentUserId);
        TasksChanged();
        ShowToast(removed
            ? "Task completed and approved, so it was removed from the calendar"
            : "Task marked complete. Waiting for admin approval");
    }

    [RelayCommand]
    private void ApproveSelected()
    {
        if (!CanApproveSelectedTask || SelectedTask is null) return;

        var removed = CalendarTaskRepository.Approve(SelectedTask.Id, CurrentUserId);
        TasksChanged();
        ShowToast(removed
            ? "Approved and removed from the calendar"
            : "Task approved");
    }

    private void ShowToast(string message)
    {
        Toast.CreateToast("Calendar")
            .WithContent(message)
            .DismissOnClick()
            .Show();
    }

    private void Refresh()
    {
        try
        {
            var sites = EquipmentManager.GetSites();
            var units = EquipmentManager.GetUnits();
            SubfacilityCount = sites.Count;
            UnitCount = units.Count;
            LoadDueUnits(units, sites);
            LoadDueCalibrations();

            var groups = units
                .GroupBy(u => Modalities.Normalize(u.Modality) ?? "Unspecified")
                .Select(g => (Name: g.Key, Count: g.Count()))
                .OrderByDescending(g => g.Count)
                .ToList();

            // Keep the chart readable: show the largest groups and fold the rest into "Other".
            if (groups.Count > SliceCount)
            {
                var head = groups.Take(SliceCount - 1).ToList();
                head.Add(("Other", groups.Skip(SliceCount - 1).Sum(g => g.Count)));
            if (groups.Count > SliceShades)
            {
                var head = groups.Take(SliceShades - 1).ToList();
                head.Add(("Other", groups.Skip(SliceShades - 1).Sum(g => g.Count)));
                groups = head;
            }

            ModalityBreakdown = groups
                .Select((g, i) => new ModalitySlice(g.Name, g.Count, SliceColor(i)))
                .ToList();

            // The dark outline separates slices; with a single slice it would only draw a stray
            // line from the centre to the edge, so leave it off.
            var separate = ModalityBreakdown.Count > 1;
            Series = ModalityBreakdown
                .Select(s => (ISeries)new PieSeries<int>
                {
                    Values = new[] { s.Count },
                    Name = s.Name,
                    Fill = new SolidColorPaint(SKColor.Parse(s.Color)),
                    Stroke = separate ? new SolidColorPaint(SKColor.Parse(SliceSeparatorColor)) { StrokeThickness = 2 } : null
                })
                .ToArray();
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load dashboard data: {e.Message}");
        }

        LastUpdated = "Last updated " + DateTime.Now.ToString("g", CultureInfo.CurrentCulture);
        OnPropertyChanged(nameof(HasUnits));
    }
}

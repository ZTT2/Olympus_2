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
    // Grayscale ramp for chart slices, lightest first, to stay within the dark grayscale theme.
    private static readonly string[] SliceColors =
        { "#E8E8E8", "#C6C6CA", "#A6A6AB", "#88888D", "#6C6C71", "#545458", "#404044" };

    public ISeries[] Series { get; set; } = Array.Empty<ISeries>();

    /// <summary>Gap colour between pie slices: the card background of the current theme.</summary>
    private static string SliceSeparatorColor =>
        Avalonia.Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light ? "#FFFFFF" : "#151516";

    public IReadOnlyList<ModalitySlice> ModalityBreakdown { get; private set; } = Array.Empty<ModalitySlice>();

    [ObservableProperty] private EquipmentManager _equipmentManager = new();
    [ObservableProperty] private int _subfacilityCount;
    [ObservableProperty] private int _unitCount;
    [ObservableProperty] private string _lastUpdated = string.Empty;

    /* Calendar tasks (merged from the calendar feature) */
    [ObservableProperty] private DialogManager _dialog = new();
    [ObservableProperty] private ToastManager _toast = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedDateTitle))]
    private DateTime? _selectedDate = DateTime.Today;

    [ObservableProperty] private string _taskSummary = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedTask))]
    [NotifyPropertyChangedFor(nameof(CanEditSelectedTask))]
    [NotifyPropertyChangedFor(nameof(CanCompleteSelectedTask))]
    [NotifyPropertyChangedFor(nameof(CanApproveSelectedTask))]
    private CalendarTask? _selectedTask;

    private HashSet<DateTime> _markedDays = new();
    private DateTime? _markedRangeFirst;
    private DateTime? _markedRangeLast;

    public ObservableCollection<CalendarTask> TasksForSelectedDate { get; } = new();
    public ObservableCollection<TaskAttachment> SelectedTaskAttachments { get; } = new();


    public bool HasUnits => UnitCount > 0;

    public DashboardViewModel()
    {
        Refresh();
    }

    private static User CurrentUser => GlobalConfig.currentUser ?? new User();


    public bool IsAdmin => CurrentUser.IsAdministrator;
    public string SelectedDateTitle => (SelectedDate ?? DateTime.Today).ToString("dddd, MMMM d, yyyy");
    public bool HasSelectedTask => SelectedTask is not null;
    public bool CanEditSelectedTask => IsAdmin && SelectedTask is not null;

    // Only the assigned user may mark a task complete.
    public bool CanCompleteSelectedTask =>
        SelectedTask is { IsCompleted: false } task && task.AssignedUserId == CurrentUserId;

    // Admin sign-off is only meaningful once the assigned user has completed the task.
    public bool CanApproveSelectedTask =>
        IsAdmin && SelectedTask is { IsCompleted: true, IsApproved: false };

    private static int CurrentUserId => CurrentUser.UserId ?? -1;

    partial void OnSelectedDateChanged(DateTime? value) => RefreshTasks();

    partial void OnSelectedTaskChanged(CalendarTask? value) => LoadSelectedTaskAttachments();

    /// <summary>
    /// Reloads the day's tasks for the current user and keeps the same task selected when it still exists.
    /// </summary>
    private void RefreshTasks()
    {
        var day = (SelectedDate ?? DateTime.Today).Date;
        var previouslySelectedId = SelectedTask?.Id;

        // Task data is changing, so the marked-date cache must be rebuilt on the next layout.
        _markedRangeFirst = null;

        var tasks = CalendarTaskRepository.GetTasksForDay(day, CurrentUser);

        TasksForSelectedDate.Clear();
        foreach (var task in tasks)
        {
            TasksForSelectedDate.Add(task);
        }

        TaskSummary = tasks.Count switch
        {
            0 => "No tasks scheduled",
            1 => "1 task",
            _ => $"{tasks.Count} tasks",
        };

        SelectedTask = previouslySelectedId is int id
            ? tasks.FirstOrDefault(task => task.Id == id)
            : null;
    }

    /// <summary>
    /// Loads the set of days with tasks for the range the calendar grid is showing.
    /// Cached until the tasks change, because the view calls this on every layout pass.
    /// </summary>
    public void EnsureMarkedDays(DateTime firstDay, DateTime lastDay)
    {
        if (_markedRangeFirst == firstDay.Date && _markedRangeLast == lastDay.Date) return;

        _markedDays = CalendarTaskRepository.GetTaskDays(firstDay, lastDay, CurrentUser);
        _markedRangeFirst = firstDay.Date;
        _markedRangeLast = lastDay.Date;
    }

    public bool HasTasksOn(DateTime day) => _markedDays.Contains(day.Date);

    private void LoadSelectedTaskAttachments()
    {
        SelectedTaskAttachments.Clear();
        if (SelectedTask is null) return;

        foreach (var attachment in CalendarTaskRepository.GetAttachments(SelectedTask.Id))
        {
            SelectedTaskAttachments.Add(attachment);
        }
    }

    [RelayCommand]
    private void AddTask()
    {
        // Everyone can add tasks; the editor limits non-admins to assigning them to themselves.
        var editor = new TaskEditorViewModel(null, SelectedDate ?? DateTime.Today, Dialog);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                SelectedDate = editor.SavedStartAt?.Date ?? SelectedDate;
                RefreshTasks();
                ShowToast("Task added to the calendar");
            })
            .Show();
    }

    [RelayCommand]
    private void EditSelectedTask()
    {
        if (!CanEditSelectedTask || SelectedTask is null) return;

        var editor = new TaskEditorViewModel(SelectedTask, SelectedDate ?? DateTime.Today, Dialog);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                SelectedDate = editor.SavedStartAt?.Date ?? SelectedDate;
                RefreshTasks();
                ShowToast("Task updated");
            })
            .Show();
    }

    [RelayCommand]
    private void MarkSelectedComplete()
    {
        if (!CanCompleteSelectedTask || SelectedTask is null) return;

        var removed = CalendarTaskRepository.MarkComplete(SelectedTask.Id, CurrentUserId);
        RefreshTasks();
        ShowToast(removed
            ? "Task completed and approved, so it was removed from the calendar"
            : "Task marked complete. Waiting for admin approval");
    }

    [RelayCommand]
    private void ApproveSelected()
    {
        if (!CanApproveSelectedTask || SelectedTask is null) return;

        var removed = CalendarTaskRepository.Approve(SelectedTask.Id, CurrentUserId);
        RefreshTasks();
        ShowToast(removed
            ? "Approved. Task was already complete, so it was removed from the calendar"
            : "Task approved. Waiting for the assigned user to complete it");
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

            var groups = units
                .GroupBy(u => Modalities.Normalize(u.Modality) ?? "Unspecified")
                .Select(g => (Name: g.Key, Count: g.Count()))
                .OrderByDescending(g => g.Count)
                .ToList();

            // Keep the chart readable: show the largest groups and fold the rest into "Other".
            if (groups.Count > SliceColors.Length)
            {
                var head = groups.Take(SliceColors.Length - 1).ToList();
                head.Add(("Other", groups.Skip(SliceColors.Length - 1).Sum(g => g.Count)));
                groups = head;
            }

            ModalityBreakdown = groups
                .Select((g, i) => new ModalitySlice(g.Name, g.Count, SliceColors[i]))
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

using System;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Adding and changing calendar tasks from the Dashboard's calendar: Add Task on the chosen day (the button under the grid, or a day's
/// right-click menu), and a task's right-click menu with Open on Boards, Edit, Mark Done and Delete. Every change goes through the
/// Boards task editor (<see cref="TaskEditorViewModel"/>, shown as a dialog) and <see cref="CalendarTaskRepository"/>, which checks
/// who may do what again.
/// </summary>
public partial class DashboardViewModel
{
    private bool _taskEditorRegistered;

    /// <summary>Tasks can be added here by administrators and physicists (a client account cannot add tasks).</summary>
    public bool CanAddCalendarTasks => CurrentUser.CanUsePhysicistApplications;

    /// <summary>Add Task: a new task on <paramref name="cell"/>'s day (the chosen day when null), assigned to you, in the task editor.</summary>
    [RelayCommand]
    private void AddCalendarTask(CalendarDayCell? cell)
    {
        if (!CanAddCalendarTasks) return;
        var day = cell?.Date ?? CalendarDay;
        if (cell is not null) ChooseCalendarDay(cell);
        ShowTaskEditor(new TaskEditorViewModel(null, day, Dialog, null, 0, false), "Task added");
    }

    /// <summary>A day's Open on Boards: that day's week on Boards.</summary>
    [RelayCommand]
    private void OpenCalendarCell(CalendarDayCell? cell)
    {
        if (cell is not null && BoardsNavigator.IsAvailable) BoardsNavigator.OpenWeek(cell.Date);
    }

    /// <summary>Edit: the task in the task editor (read-only when you may not change it).</summary>
    [RelayCommand]
    private void EditAgendaTask(AgendaTask? item)
    {
        if (item is null) return;
        CalendarTask? task = null;
        if (!Try("Calendar", () => task = CalendarTaskRepository.GetTask(item.Id), failure: "Could not read the task.")) return;
        if (task is null)
        {
            NotifyUser("Calendar", "That task no longer exists", false);
            LoadCalendar();
            return;
        }
        ShowTaskEditor(new TaskEditorViewModel(task, task.StartAt, Dialog, null, 0, false) { AllowDelete = IsAdmin }, "Task updated", task);
    }

    /// <summary>Mark Done: your own open task, moved to its board's Done column.</summary>
    [RelayCommand]
    private void MarkAgendaTaskDone(AgendaTask? item)
    {
        if (item is not { CanMarkDone: true } || CurrentUser.UserId is not { } me) return;
        if (Try("Calendar", () => CalendarTaskRepository.MarkComplete(item.Id, me), $"{item.Name}: done", "Could not mark the task done."))
            LoadCalendar();
    }

    /// <summary>Delete: asks first, then deletes the task (administrators; the repository checks again).</summary>
    [RelayCommand]
    private void DeleteAgendaTask(AgendaTask? item)
    {
        if (item is null || !IsAdmin) return;
        ConfirmDeleteTask(item.Id, item.Name);
    }

    /// <summary>The task editor last opened from the calendar (null before any); its dialog owns it.</summary>
    public TaskEditorViewModel? LastTaskEditor { get; private set; }

    private void ShowTaskEditor(TaskEditorViewModel editor, string successMessage, CalendarTask? task = null)
    {
        LastTaskEditor = editor;
        if (!_taskEditorRegistered)
        {
            Dialog.Register<TaskEditorView, TaskEditorViewModel>();
            _taskEditorRegistered = true;
        }
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(closed =>
            {
                if (closed.DeleteRequested)
                {
                    if (task is not null) ConfirmDeleteTask(task.Id, task.Name);   // Delete Task… in the editor: nothing was saved
                    return;
                }
                LoadCalendar();
                NotifyUser("Calendar", successMessage);
            })
            .Show();
    }

    /// <summary>The Boards page's delete confirmation, word for word.</summary>
    private void ConfirmDeleteTask(int taskId, string name) =>
        Dialog.CreateDialog($"Delete \"{name}\"?", "The task and its images are removed from its board and the Schedule. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    if (Try("Calendar", () => CalendarTaskRepository.DeleteTask(taskId, CurrentUser), failure: "Could not delete the task."))
                    {
                        LoadCalendar();
                        NotifyUser("Calendar", "Task deleted");
                    }

                    Dialog.Close(true);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
}

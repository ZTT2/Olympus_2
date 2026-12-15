using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

// Remind me (Q8) on a saved board task: the shared dialog, opened from the task editor (Boards sheet or dialog).
public partial class TaskEditorViewModel
{
    /// <summary>A saved task and a staff account: Remind Me… is offered.</summary>
    public bool CanRemindMe => !IsNew && GlobalConfig.currentUser is { } user && !ClientAccess.IsClient(user);

    [RelayCommand(CanExecute = nameof(CanRemindMe))]
    private void RemindMe()
    {
        var problem = RemindMeViewModel.Open(_dialogManager, ReminderKind.Task, Reminders.UidOf("CalendarTasks", _task.Id), _task.Name ?? "Task");
        if (problem is not null) ErrorMessage = problem;
    }
}

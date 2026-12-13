using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Data;
using Olympus_2.Models.Boards;

namespace Olympus_2.ViewModels;

/// <summary>
/// The "From Boards" band (BRD-04): a hand-off from a Boards card names its task above the record, and Mark done moves the task
/// to its board's Done column (it then waits for an administrator's approval, as on the board). The next hand-off replaces
/// or clears it.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    private CalendarTask? _boardTask;

    /// <summary>"From Boards: Visit: North Clinic · Thu 10 Dec"; null hides the band.</summary>
    [ObservableProperty] private string? _fromBoardsText;

    /// <summary>The band's action ("Mark done"); null when the task is done already or not the user's to change.</summary>
    [ObservableProperty] private string? _fromBoardsAction;

    /// <summary>Reads the Boards task a hand-off names and shows it in the band; null clears the band.</summary>
    private void ShowBoardTask(int? taskId)
    {
        _boardTask = null;
        if (taskId is { } id) Attempt(() => _boardTask = CalendarTaskRepository.GetTask(id), "Could not read the task from Boards.");
        UpdateBoardBand();
    }

    private void UpdateBoardBand()
    {
        if (_boardTask is not { } task)
        {
            FromBoardsText = FromBoardsAction = null;
            return;
        }

        var user = GlobalConfig.currentUser ?? new User();
        FromBoardsText = $"From Boards: {task.Name} · {task.CardDateText}" + (task.IsCompleted ? " · done" : "");
        FromBoardsAction = !task.IsCompleted && BoardRules.CanChange(user, task.AssignedUserId) ? "Mark done" : null;
    }

    /// <summary>Mark done on the band: the task moves to its board's Done column.</summary>
    [RelayCommand]
    private void MarkBoardTaskDone()
    {
        if (_boardTask is not { IsCompleted: false } task) return;
        var user = GlobalConfig.currentUser ?? new User();
        string? refusal = null;
        var error = Attempt(() =>
        {
            var done = TaskBoardManager.GetBoard(task.BoardId)?.FirstOf(BoardColumnType.Done);
            if (done is null)
            {
                refusal = "The task's board has no Done column.";
                return;
            }

            var moved = CalendarTaskRepository.MoveTask(task.Id, done.Id, -1, user);
            if (!moved.Moved) refusal = moved.Refusal ?? "The task could not be moved.";
            else _boardTask = CalendarTaskRepository.GetTask(task.Id);
        }, "Could not mark the task done.");
        if ((error ?? refusal) is { } message)
        {
            NotifyUser("Boards", message, false);
            return;
        }

        UpdateBoardBand();
        NotifyUser("Boards", Permissions.Has(user, Permission.ApproveTasks) ? "Task done. Approve it on Boards to finish it" : "Task done. Waiting for admin approval");
    }
}

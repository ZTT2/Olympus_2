using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// The task editor in the page's side sheet (BRD-05, standards S4): the board stays on screen and live while a task is
/// added or edited; Delete is in the sheet's menu and asks first. Pipeline cards open their unit in the Site Workspace.
/// </summary>
public partial class BoardsViewModel
{
    /// <summary>The task being added or edited, beside the board.</summary>
    public SideSheetState<TaskEditorViewModel> Sheet { get; } = new();

    /// <summary>Coming back to the page (a kept page, FND-06): the boards and the week are read again, the tab and filters stay.</summary>
    public void RefreshOnReturn() => Reload();

    private void OpenEditor(CalendarTask? task, CalendarTask? draft, int columnId, bool startUndated, string successMessage)
    {
        if (Sheet.Editor is { } open)
        {
            if (task is not null && !open.IsNew && open.TaskId == task.Id) return;   // already open
            if (open.IsDirty)
            {
                NotifyUser("Boards", "Save or cancel the task you are editing first.", false);
                return;
            }
        }

        var editor = new TaskEditorViewModel(task, draft?.StartAt ?? System.DateTime.Today, Dialog, draft, columnId, startUndated)
        {
            AllowDelete = true,
            Sheet = Sheet,
        };
        Sheet.Open(editor, (closed, saved) =>
        {
            if (!saved) return;
            if (closed.DeleteRequested)
            {
                if (task is not null) ConfirmDelete(task);   // Delete in the sheet's menu: nothing was saved
                return;
            }

            TasksChanged();
            NotifyUser("Boards", successMessage);
        });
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

    /// <summary>A pipeline card: its unit in the Site Workspace (BRD-04), with a chip back to Boards.</summary>
    private static void OpenPipelineUnit(PipelineUnit unit)
    {
        if (unit.Due.Unit is not { SiteID: { } siteId, id: { } unitId }) return;
        SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Unit(siteId, unitId) with { ReturnLabel = "Boards · Unit pipeline" });
    }

    /// <summary>
    /// Opens a task in the side sheet, on its own board's tab (<see cref="BoardsNavigator.OpenTask"/>, the Dashboard's
    /// schedule). A task that is gone says so.
    /// </summary>
    public void OpenTask(int taskId)
    {
        CalendarTask? task = null;
        if (!Try("Boards", () => task = CalendarTaskRepository.GetTask(taskId), failure: "Could not read the task.")) return;
        if (task is null)
        {
            NotifyUser("Boards", "That task no longer exists", false);
            return;
        }

        var key = new BoardTab(BoardTabKind.Board, string.Empty, task.BoardId).Key;
        if (Tabs.FirstOrDefault(t => t.Key == key) is { } tab) SelectedTab = tab;
        else if (SelectedTab is null) RememberTab(key);   // the tabs are still being read: Reload picks it
        OpenEditor(task, null, 0, false, "Task updated");
    }
}

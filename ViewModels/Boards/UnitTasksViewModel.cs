using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// The Tasks tab of a unit: the tasks linked to the unit as a small board, one column per column type. Cards are moved
/// and opened as on the Boards page, and Add Task starts a task already linked to the unit. It is a child of the
/// Equipment Manager page and has no reference to it (D52): the page gives it the dialog manager and where toasts go.
/// </summary>
public sealed partial class UnitTasksViewModel : ViewModelBase
{
    private const string What = "the unit's tasks";

    private readonly DialogManager _dialog;
    private readonly Action<string, string, bool> _notify;
    private Units? _unit;
    private int? _tasksUnitId;
    private List<TaskBoard> _boards = new();

    private static User CurrentUser => GlobalConfig.currentUser ?? new User();

    public UnitTasksViewModel(DialogManager dialog, bool readOnly, Action<string, string, bool> notify)
    {
        _dialog = dialog;
        _notify = notify;
        IsReadOnly = readOnly;
        Board.IsReadOnly = readOnly;
        Board.Move = MoveCard;
        if (!readOnly) dialog.Register<TaskEditorView, TaskEditorViewModel>();
    }

    /// <summary>The tab has no toasts of its own: they go to the page that hosts it.</summary>
    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    /// <summary>Raised after a task of the unit is added, moved or changed (the unit's work state may change).</summary>
    public event Action? Changed;

    public bool IsReadOnly { get; }
    public bool CanEdit => !IsReadOnly;

    /// <summary>True once the tasks of the selected unit have been read since it was selected.</summary>
    public bool IsLoaded { get; private set; }

    public BoardViewModel Board { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoTasks))] private int _taskCount;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoTasks))] private bool _unitSelected;

    public bool ShowNoTasks => UnitSelected && TaskCount == 0;

    /// <summary>Shows <paramref name="unit"/> (null for none) without reading its tasks yet. Another unit's tasks never stay on screen.</summary>
    public void SetUnit(Units? unit)
    {
        _unit = unit;
        UnitSelected = unit is not null;
        IsLoaded = false;
        var unitId = unit?.id;
        var otherUnit = _tasksUnitId != unitId;
        if (otherUnit)
        {
            _tasksUnitId = unitId;
            Board.Show(Array.Empty<BoardColumnViewModel>());
            TaskCount = 0;
        }

        if (otherUnit || unitId is null) Loading.Forget(What);
    }

    /// <summary>Shows <paramref name="unit"/> and reads its tasks now.</summary>
    public void Load(Units? unit)
    {
        SetUnit(unit);
        Read();
    }

    /// <summary>Reads the selected unit's tasks unless they have been read since it was selected.</summary>
    public void EnsureLoaded()
    {
        if (!IsLoaded) Read();
    }

    private void Read()
    {
        if (_unit?.id is not { } unitId) return;
        _ = Loading.Run(What, () => (Boards: TaskBoardManager.GetBoards(includeClosed: true), Tasks: CalendarTaskRepository.GetTasksForUnit(unitId, DateTime.Now),
                Pending: PendingSync.Load()),
            data =>
            {
                if (_unit?.id != unitId) return;   // Retry runs this later: only the unit still selected is shown
                _boards = data.Boards;
                PendingSync.Use(data.Pending);
                var user = CurrentUser;
                Board.Show(TaskCards.ByType(data.Tasks, task => TaskCards.Create(task, user, showBoard: true, OpenCardCommand, null, showLink: false,
                    notSynced: PendingSync.IsPending("CalendarTasks", task.Id))));
                TaskCount = data.Tasks.Count;
                IsLoaded = true;
            });
    }

    private bool MoveCard(BoardCardViewModel card, BoardColumnViewModel column, int index)
    {
        if (IsReadOnly || card.Tag is not CalendarTask task) return false;
        var columnId = TaskCards.TargetColumnId(column, task, _boards);
        if (columnId == 0)
        {
            NotifyUser("Tasks", $"\"{task.BoardName}\" has no {column.Name} column", false);
            return false;
        }

        if (columnId == task.ColumnId) return false;
        CalendarTaskRepository.MoveResult? result = null;
        if (!Try("Tasks", () => result = CalendarTaskRepository.MoveTask(task.Id, columnId, -1, CurrentUser), failure: "Could not move the task.")) return false;
        if (result is not { Moved: true })
        {
            NotifyUser("Tasks", result?.Refusal ?? "The task could not be moved.", false);
            return false;
        }

        Read();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Starts a task linked to the unit, with no date yet, assigned to the signed-in account. Nothing is saved until Add task.</summary>
    [RelayCommand]
    private void AddTask()
    {
        if (IsReadOnly || _unit?.id is not { } unitId) return;
        var user = CurrentUser;
        var draft = new CalendarTask
        {
            StartAt = AccountPreferences.Work().StartOn(DateTime.Today), EndAt = AccountPreferences.Work().StartOn(DateTime.Today).AddHours(1), IsScheduled = false,
            AssignedUserId = user.UserId ?? 0, AssignedUserName = user.DisplayName, UnitId = unitId,
        };
        OpenEditor(null, draft, "Task added");
    }

    [RelayCommand]
    private void OpenCard(BoardCardViewModel? card)
    {
        if (!IsReadOnly && card?.Tag is CalendarTask task) OpenEditor(task, null, "Task updated");
    }

    private void OpenEditor(CalendarTask? task, CalendarTask? draft, string successMessage)
    {
        var editor = new TaskEditorViewModel(task, DateTime.Today, _dialog, draft, 0, false);
        _dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                Read();
                Changed?.Invoke();
                NotifyUser("Tasks", successMessage);
            })
            .Show();
    }
}

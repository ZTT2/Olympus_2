using System;
using Avalonia.Threading;

namespace Olympus_2.Services;

/// <summary>
/// Where a jump to Boards lands (Boards is where planning happens): a week shown on the week strip, a task opened in the
/// side sheet, and whether Plan Week opens for that week. Build one with <see cref="Week"/>, <see cref="Plan"/> or
/// <see cref="Task"/>.
/// </summary>
public sealed record BoardsRequest(DateTime? Day = null, int? TaskId = null, bool PlanWeek = false)
{
    /// <summary>The board on the week of <paramref name="day"/>.</summary>
    public static BoardsRequest Week(DateTime day) => new(day);

    /// <summary>Plan Week, starting on the week of <paramref name="day"/> when it is one Plan Week offers (else next week).</summary>
    public static BoardsRequest Plan(DateTime? day = null) => new(day, null, true);

    /// <summary>A task in the Boards side sheet, on its own board.</summary>
    public static BoardsRequest Task(int taskId) => new(null, taskId);
}

/// <summary>
/// Opens Boards from another page (the Dashboard's schedule, a notification): the shell (<c>HomeViewModel</c>) sets
/// <see cref="OpenHandler"/>, goes to Boards and hands it the request (<c>BoardsViewModel.Show</c>). Until a shell listens the
/// handler is null and a call does nothing; callers hide their link while <see cref="IsAvailable"/> is false. The same
/// pattern as <see cref="SiteWorkspaceNavigator"/>.
/// </summary>
public static class BoardsNavigator
{
    /// <summary>Called on the UI thread with the request; set by the shell.</summary>
    public static Action<BoardsRequest>? OpenHandler { get; set; }

    public static bool IsAvailable => OpenHandler is not null;

    /// <summary>Boards on the week of <paramref name="day"/>.</summary>
    public static void OpenWeek(DateTime day) => Open(BoardsRequest.Week(day));

    /// <summary>Boards with Plan Week open (on the week of <paramref name="day"/> when given).</summary>
    public static void PlanWeek(DateTime? day = null) => Open(BoardsRequest.Plan(day));

    /// <summary>Boards with the task open in the side sheet.</summary>
    public static void OpenTask(int taskId) => Open(BoardsRequest.Task(taskId));

    /// <summary>Asks the shell to open Boards where <paramref name="request"/> says; may be called from any thread.</summary>
    public static void Open(BoardsRequest request)
    {
        if (Dispatcher.UIThread.CheckAccess()) OpenHandler?.Invoke(request);
        else Dispatcher.UIThread.Post(() => OpenHandler?.Invoke(request));
    }
}

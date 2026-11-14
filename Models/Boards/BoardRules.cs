using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Boards;

/// <summary>What moving a task between columns does to the task itself.</summary>
public enum MoveEffect
{
    /// <summary>Only the column changes.</summary>
    None,

    /// <summary>The task becomes completed (it entered a Done column).</summary>
    Complete,

    /// <summary>The task is open again (it left a Done column); completion and approval are cleared.</summary>
    Reopen
}

/// <summary>Whether a move is allowed, what it does, and the sentence to show when it is refused.</summary>
public readonly record struct MovePlan(bool Allowed, MoveEffect Effect, string? Refusal)
{
    public static MovePlan Allow(MoveEffect effect) => new(true, effect, null);
    public static MovePlan Refuse(string why) => new(false, MoveEffect.None, why);
}

/// <summary>
/// The rules of task boards, with no database or UI: who may move a task, what a column type does to it, when a
/// finished task counts as archived, and what a valid set of columns is.
/// </summary>
public static class BoardRules
{
    public const string ClientRefusal = "Client accounts can't change tasks.";
    public const string NotYoursRefusal = "You can move only the tasks assigned to you.";
    public const string ApprovedRefusal = "This task is approved. Only an administrator can re-open it.";

    /// <summary>The on-screen name of a column type.</summary>
    public static string TypeText(BoardColumnType type) => type switch
    {
        BoardColumnType.ToDo => "To do",
        BoardColumnType.InProgress => "In progress",
        BoardColumnType.Review => "Review",
        _ => "Done"
    };

    /// <summary>What a column type does, in one sentence (shown in Edit columns).</summary>
    public static string TypeHelp(BoardColumnType type) => type switch
    {
        BoardColumnType.ToDo => "Not started. Tasks with no date can wait here.",
        BoardColumnType.InProgress => "Being worked on.",
        BoardColumnType.Review => "Work finished, waiting for a check before it counts as done.",
        _ => "Moving a task here completes it. An administrator approves it here."
    };

    public static IReadOnlyList<BoardColumnType> Types { get; } =
        new[] { BoardColumnType.ToDo, BoardColumnType.InProgress, BoardColumnType.Review, BoardColumnType.Done };

    /// <summary>The stored name of a column type.</summary>
    public static string TypeKey(BoardColumnType type) => type.ToString();

    /// <summary>The column type stored as <paramref name="key"/>; an unknown or empty value reads as To do.</summary>
    public static BoardColumnType ParseType(string? key) =>
        Enum.TryParse<BoardColumnType>(key, ignoreCase: true, out var type) && Enum.IsDefined(type) ? type : BoardColumnType.ToDo;

    /// <summary>
    /// True when <paramref name="actor"/> may move, schedule or edit a task assigned to <paramref name="assignedUserId"/>:
    /// administrators any task, physicists their own, client accounts none.
    /// </summary>
    public static bool CanChange(User actor, int assignedUserId) =>
        ClientAccess.CanEdit(actor) && (actor.IsAdministrator || actor.UserId == assignedUserId);

    /// <summary>What moving a task into a column of type <paramref name="to"/> does, or why it is refused.</summary>
    public static MovePlan PlanMove(User actor, int assignedUserId, bool isCompleted, bool isApproved, BoardColumnType to)
    {
        if (!ClientAccess.CanEdit(actor)) return MovePlan.Refuse(ClientRefusal);
        if (!CanChange(actor, assignedUserId)) return MovePlan.Refuse(NotYoursRefusal);

        var toDone = to == BoardColumnType.Done;
        if (toDone && !isCompleted) return MovePlan.Allow(MoveEffect.Complete);
        if (!toDone && isCompleted)
            return isApproved && !actor.IsAdministrator ? MovePlan.Refuse(ApprovedRefusal) : MovePlan.Allow(MoveEffect.Reopen);
        return MovePlan.Allow(MoveEffect.None);
    }

    /// <summary>When a task was finished: the later of its completion and its approval; null while either is missing.</summary>
    public static DateTime? FinishedAt(bool isCompleted, bool isApproved, DateTime? completedAt, DateTime? approvedAt)
    {
        if (!isCompleted || !isApproved) return null;
        if (completedAt is null) return approvedAt;
        if (approvedAt is null) return completedAt;
        return completedAt > approvedAt ? completedAt : approvedAt;
    }

    /// <summary>
    /// A task is archived once it is completed and approved and <paramref name="archiveAfterDays"/> days have passed
    /// since the later of the two. Derived, never stored, so two installations cannot disagree about it.
    /// </summary>
    public static bool IsArchived(bool isCompleted, bool isApproved, DateTime? completedAt, DateTime? approvedAt,
        int archiveAfterDays, DateTime now) =>
        FinishedAt(isCompleted, isApproved, completedAt, approvedAt) is { } finished
        && finished.AddDays(Math.Max(0, archiveAfterDays)) <= now;

    /// <summary>The day a finished task will be archived; null while it is not completed and approved.</summary>
    public static DateTime? ArchivesOn(bool isCompleted, bool isApproved, DateTime? completedAt, DateTime? approvedAt, int archiveAfterDays) =>
        FinishedAt(isCompleted, isApproved, completedAt, approvedAt)?.AddDays(Math.Max(0, archiveAfterDays));

    /// <summary>True when the column has a task limit and holds that many tasks or more.</summary>
    public static bool LimitReached(TaskBoardColumn column, int taskCount) =>
        column.TaskLimit is { } limit && taskCount >= limit;

    /// <summary>The count shown in a column header: "3", or "3 of 4" when the column has a task limit.</summary>
    public static string CountText(TaskBoardColumn column, int taskCount) =>
        column.TaskLimit is { } limit ? $"{taskCount} of {limit}" : taskCount.ToString(System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>The sentence that says what is wrong with a board's name or archive period; null when both are fine.</summary>
    public static string? ValidateBoard(string? name, int archiveAfterDays)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Give the board a name.";
        if (name.Trim().Length > 60) return "A board name can have at most 60 characters.";
        if (archiveAfterDays is < 0 or > 3650) return "Archive approved tasks after 0 to 3650 days.";
        return null;
    }

    /// <summary>The sentence that says what is wrong with a set of columns; null when the set is valid.</summary>
    public static string? ValidateColumns(IReadOnlyList<TaskBoardColumn> columns)
    {
        if (columns.Any(c => string.IsNullOrWhiteSpace(c.Name))) return "Give every column a name.";
        if (columns.Any(c => c.Name.Trim().Length > 40)) return "A column name can have at most 40 characters.";
        var duplicate = columns.GroupBy(c => c.Name.Trim(), StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null) return $"Two columns are named \"{duplicate.Key}\". Give each column its own name.";
        if (columns.Any(c => c.TaskLimit is < 1 or > 999)) return "A task limit is a whole number from 1 to 999, or empty for no limit.";
        if (columns.All(c => c.Type != BoardColumnType.ToDo) || columns.All(c => c.Type != BoardColumnType.Done))
            return "A board needs at least one To do and one Done column.";
        return null;
    }

    /// <summary>
    /// The dates of a task moved to <paramref name="day"/>: a dated task keeps its time of day and its length; a task
    /// with no date becomes an all-day task on that day.
    /// </summary>
    public static (DateTime Start, DateTime End) MoveToDay(bool isScheduled, DateTime startAt, DateTime endAt, DateTime day)
    {
        if (!isScheduled || endAt <= startAt) return (day.Date, day.Date.AddDays(1));
        var start = day.Date + startAt.TimeOfDay;
        return (start, start + (endAt - startAt));
    }

    /// <summary>The columns a new board starts with.</summary>
    public static List<TaskBoardColumn> StarterColumns() => new()
    {
        new TaskBoardColumn { Name = "To do", Type = BoardColumnType.ToDo, SortOrder = 0 },
        new TaskBoardColumn { Name = "In progress", Type = BoardColumnType.InProgress, SortOrder = 1 },
        new TaskBoardColumn { Name = "Done", Type = BoardColumnType.Done, SortOrder = 2 },
    };
}

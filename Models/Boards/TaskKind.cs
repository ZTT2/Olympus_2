using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Boards;

/// <summary>
/// What a piece of planned work is (BRD-02, glossary: Task kind). Stored in <c>CalendarTasks.Kind</c> as the enum name;
/// a task with no kind (older rows, other pages' tasks) is a plain <see cref="Task"/>.
/// </summary>
public enum TaskKind
{
    /// <summary>Any other piece of work ("Order toner").</summary>
    Task,

    /// <summary>A visit to a site to test some of its units (the units are the task's visit units).</summary>
    Visit,

    /// <summary>A retest of a unit that failed, linked to the unit and usually to its follow-up.</summary>
    Retest,

    /// <summary>A unit's routine test that is due, linked to the unit.</summary>
    TestDue,

    /// <summary>A person away (leave, training, a day off): their days are shaded on the Timeline and count as no capacity (BRD.14).</summary>
    Away
}

/// <summary>Words and storage for <see cref="TaskKind"/>.</summary>
public static class TaskKinds
{
    /// <summary>The kinds in the order the New menu offers them.</summary>
    public static IReadOnlyList<TaskKind> All { get; } = new[] { TaskKind.Visit, TaskKind.Retest, TaskKind.TestDue, TaskKind.Task, TaskKind.Away };

    /// <summary>The kind as the card's pill and the New menu say it.</summary>
    public static string Text(TaskKind kind) => kind switch
    {
        TaskKind.Visit => "Visit",
        TaskKind.Retest => "Retest",
        TaskKind.TestDue => "Test due",
        TaskKind.Away => "Away",
        _ => "Task"
    };

    /// <summary>The stored value: null for a plain task, so older installations read nothing new.</summary>
    public static string? Store(TaskKind kind) => kind == TaskKind.Task ? null : kind.ToString();

    /// <summary>The stored value read back; anything unknown is a plain task.</summary>
    public static TaskKind Parse(string? stored) =>
        Enum.TryParse<TaskKind>(stored, ignoreCase: true, out var kind) && Enum.IsDefined(kind) ? kind : TaskKind.Task;

    /// <summary>The kind a task linked to a unit should have when it is created from a due unit or a follow-up.</summary>
    public static TaskKind ForUnitWork(bool fromFollowUp) => fromFollowUp ? TaskKind.Retest : TaskKind.TestDue;

    /// <summary>"3 of 5 units tested", or null when a visit lists no units.</summary>
    public static string? VisitProgressText(int tested, int total) =>
        total <= 0 ? null : $"{tested} of {total} {(total == 1 ? "unit" : "units")} tested";
}

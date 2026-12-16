using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Records;

namespace Olympus_2.Models;

/// <summary>
/// The planning side of calendar tasks (ideas wave BRD): inserting a task row, repeating a task when it is approved (BRD.02),
/// copying one (BRD.09), and the waiting-on rule (BRD.13).
/// </summary>
public static partial class CalendarTaskRepository
{
    /// <summary>The sentence shown when a task that waits on another is given a date.</summary>
    public static string WaitingRefusal(string? name) =>
        $"This task waits on \"{name ?? "another task"}\". It can get a date when that task is completed.";

    /// <summary>
    /// Inserts <paramref name="task"/> (a new row) in its column, or in the column <see cref="ColumnForNewTask"/> picks, with its
    /// visit units, and records it in the audit trail (<paramref name="note"/> after the name, for a copy or a repeat).
    /// </summary>
    private static void InsertTaskRow(SqliteTransaction transaction, CalendarTask task, int actingUserId, string? note, string? uid = null)
    {
        var (boardId, columnId) = ColumnForNewTask(transaction, task.ColumnId);
        task.BoardId = boardId;
        task.ColumnId = columnId;
        task.CardOrder = (int)Db.ScalarLong(transaction, "SELECT COALESCE(MAX(CardOrder), -1) + 1 FROM CalendarTasks WHERE ColumnID = $c", ("$c", columnId));
        task.Id = (int)Db.Insert(transaction, $"""
                                              INSERT INTO CalendarTasks
                                                  (Name, Description, StartAt, EndAt, Notes, AssignedUserID, CreatedByUserID, CreatedAt,
                                                   IsScheduled, UnitID, SiteID, FollowUpID, BoardID, ColumnID, CardOrder, Kind,
                                                   Checklist, RepeatMonths, BlockedReason, BlockedNote, EstimateHours, WaitingOnTaskID, ColumnSince{(uid is null ? "" : ", Uid")})
                                              VALUES
                                                  ($name, $description, $startAt, $endAt, $notes, $assignedUserId, $createdBy, $createdAt,
                                                   $isScheduled, $unitId, $siteId, $followUpId, $boardId, $columnId, $cardOrder, $kind,
                                                   $checklist, $repeat, $blocked, $blockedNote, $estimate, $waitingOn, $createdAt{(uid is null ? "" : ", $uid")})
                                              """,
            [.. TaskFieldParameters(task), .. uid is null ? System.Array.Empty<(string, object?)>() : [("$uid", uid)], ("$boardId", boardId), ("$columnId", columnId), ("$cardOrder", task.CardOrder),
             ("$createdBy", actingUserId), ("$createdAt", Iso(DateTime.Now))]);
        if (!string.IsNullOrWhiteSpace(task.Labels)) RecordTags.Set(transaction, TaskLabels.Entity, task.Id, RecordTags.Split(task.Labels));
        var created = ReadAuditFields(transaction, task.Id);
        AuditTrail.Record(transaction, Entity, TaskKey(task.Id), AuditTrail.Created, null, null,
            $"{created.Name}, assigned to {created.AssignedTo}{(note is null ? "" : $" ({note})")}");
    }

    /// <summary>
    /// The waiting-on rule (BRD.13): a task waits on another existing task, never on itself or on a task that (through others)
    /// waits on it, and has no date while that task is not completed.
    /// </summary>
    private static void CheckWaitingOn(SqliteTransaction transaction, CalendarTask task)
    {
        if (task.WaitingOnTaskId is not { } waitingOn) return;
        if (waitingOn == task.Id) throw new InvalidOperationException("A task can't wait on itself.");
        var target = Db.Query(transaction, "SELECT Name, IsCompleted FROM CalendarTasks WHERE ID = $id",
            r => (Name: r.Str(0), Done: (r.Int(1) ?? 0) == 1), ("$id", waitingOn));
        if (target.Count == 0) throw new InvalidOperationException("The task this one waits on no longer exists.");

        var next = (int?)waitingOn;
        for (var step = 0; step < 100 && next is { } id; step++)
        {
            next = Db.Query(transaction, "SELECT WaitingOnTaskID FROM CalendarTasks WHERE ID = $id", r => r.Int(0), ("$id", id)).FirstOrDefault();
            if (task.Id != 0 && next == task.Id)
                throw new InvalidOperationException($"\"{target[0].Name}\" already waits on this task, so this task can't wait on it.");
        }

        if (task.IsScheduled && !target[0].Done) throw new InvalidOperationException(WaitingRefusal(target[0].Name));
    }

    /// <summary>A task that waits on a task not completed yet can't be given a date (BRD.13).</summary>
    private static void RefuseWhileWaiting(SqliteTransaction transaction, int taskId)
    {
        var waiting = Db.Query(transaction, """
                                            SELECT w.Name FROM CalendarTasks t JOIN CalendarTasks w ON w.ID = t.WaitingOnTaskID
                                            WHERE t.ID = $id AND w.IsCompleted = 0
                                            """, r => r.Str(0), ("$id", taskId));
        if (waiting.Count > 0) throw new InvalidOperationException(WaitingRefusal(waiting[0]));
    }

    /// <summary>
    /// Runs the board rules (BRD.15) for a card that entered <paramref name="columnId"/>, in the move's transaction. Returns what
    /// the rules did ("Rule: added task Write report"), empty when nothing ran. A rule's changes never run other rules.
    /// </summary>
    private static List<string> RunBoardRules(SqliteTransaction transaction, int taskId, int boardId, int columnId, BoardColumnType type, User actor)
    {
        var done = new List<string>();
        var rules = BoardAutomation.Matching(BoardAutomation.GetRules(transaction, boardId), columnId, type);
        if (rules.Count == 0 || ReadTaskIn(transaction, taskId) is not { } task) return done;
        foreach (var rule in rules)
        {
            // A rule pulled from another installation skips the editor's checks: an add-task or add-label rule without text does nothing.
            if (rule.Action is RuleAction.AddTask or RuleAction.AddLabel && string.IsNullOrWhiteSpace(rule.Text)) continue;
            switch (rule.Action)
            {
                case RuleAction.AddTask:
                    var next = new CalendarTask
                    {
                        Name = rule.Text!.Trim(), AssignedUserId = task.AssignedUserId, AssignedUserName = task.AssignedUserName,
                        SiteId = task.SiteId, UnitId = task.UnitId, FollowUpId = task.FollowUpId, ColumnId = rule.TargetColumnId ?? 0,
                        IsScheduled = false, StartAt = DateTime.Now, EndAt = DateTime.Now,
                        Description = $"Added by a board rule when \"{task.Name}\" moved."
                    };
                    InsertTaskRow(transaction, next, actor.UserId ?? 0, $"board rule after task {TaskKey(taskId)}");
                    done.Add($"added task \"{next.Name}\"");
                    break;
                case RuleAction.AddLabel:
                    var labels = RecordTags.Get(transaction, TaskLabels.Entity, taskId).ToList();
                    if (labels.Contains(rule.Text!.Trim(), StringComparer.CurrentCultureIgnoreCase)) break;
                    labels.Add(rule.Text!.Trim());
                    if (RecordTags.Set(transaction, TaskLabels.Entity, taskId, labels))
                    {
                        AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Labels", null, $"{rule.Text!.Trim()} (board rule)");
                        done.Add($"added label \"{rule.Text!.Trim()}\"");
                    }

                    break;
                case RuleAction.ClearBlocked when task.IsBlocked:
                    Db.Execute(transaction, "UPDATE CalendarTasks SET BlockedReason = NULL, BlockedNote = NULL WHERE ID = $id", ("$id", taskId));
                    AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Blocked", task.BlockedText, "No (board rule)");
                    done.Add("cleared Blocked");
                    break;
            }
        }

        return done;
    }

    private static CalendarTask? ReadTaskIn(SqliteTransaction transaction, int taskId) =>
        Db.Query(transaction, $"{SelectTaskColumns} WHERE t.ID = $id", ReadTask, ("$id", taskId)).FirstOrDefault();

    /// <summary>
    /// A new card made from <paramref name="source"/>: the same text, kind, links, visit units, labels and estimate, its checklist
    /// started again, open, not blocked and waiting on nothing.
    /// </summary>
    private static CalendarTask CopyOf(CalendarTask source, IReadOnlyList<int> visitUnits) => new(source)
    {
        Id = 0,
        IsCompleted = false, CompletedAt = null, IsApproved = false, ApprovedByUserId = null, ApprovedAt = null,
        Checklist = TaskChecklist.Reset(source.Checklist),
        BlockedReason = null, BlockedNote = null,
        WaitingOnTaskId = null,
        VisitUnitIds = visitUnits.ToList(),
    };

    /// <summary>
    /// The next card of a task that repeats (BRD.02), made when the task is approved: on the same board, in its first To do column,
    /// moved on by the repeat interval (an undated task stays undated). The repeat moves to the new card, so approving the old one
    /// again never makes a second. Null when the task does not repeat.
    /// </summary>
    private static int? CreateRepeat(SqliteTransaction transaction, int taskId, User actor)
    {
        if (ReadTaskIn(transaction, taskId) is not { RepeatMonths: > 0 } source) return null;
        var months = source.RepeatMonths!.Value;
        var next = CopyOf(source, GetVisitUnits(transaction, taskId));
        next.FollowUpId = null;   // a follow-up is one finding: the next round is about the unit, not it
        if (TaskRepeat.NextDates(source.IsScheduled, source.StartAt, source.EndAt, months) is { } dates)
            (next.StartAt, next.EndAt) = dates;
        else
        {
            next.IsScheduled = false;
            next.StartAt = next.EndAt = DateTime.Now;
        }

        InsertTaskRow(transaction, next, actor.UserId ?? 0, $"repeats task {TaskKey(taskId)}");
        if (next.VisitUnitIds is { Count: > 0 } units) WriteVisitUnits(transaction, next.Id, units);
        Db.Execute(transaction, "UPDATE CalendarTasks SET RepeatMonths = NULL WHERE ID = $id", ("$id", taskId));
        AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Repeats", TaskRepeat.Text(months), "Moved to the next card");
        return next.Id;
    }

    private static List<int> GetVisitUnits(SqliteTransaction transaction, int taskId) =>
        Db.Query(transaction, "SELECT UnitID FROM CalendarTaskUnits WHERE TaskID = $id ORDER BY UnitID", r => r.Int(0) ?? 0, ("$id", taskId));

    /// <summary>
    /// Copies a task (BRD.09): Duplicate (<paramref name="shiftDays"/> 0) or Copy to Next Week (7). The copy has the task's text,
    /// links, visit units, labels, estimate and checklist (started again); it goes in the same column (a Done column: the board's
    /// first To do column) and is assigned to the same person, or to <paramref name="actor"/> when they may not assign others.
    /// Returns the copy's ID.
    /// </summary>
    public static int DuplicateTask(int taskId, int shiftDays, User actor)
    {
        if (!ClientAccess.CanEdit(actor)) throw new UnauthorizedAccessException(BoardRules.ClientRefusal);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var source = ReadTaskIn(transaction, taskId) ?? throw new InvalidOperationException(TaskGone);
        var copy = CopyOf(source, GetVisitUnits(transaction, taskId));
        copy.RepeatMonths = null;   // one card of a series repeats, never two
        if (!actor.IsAdministrator && copy.AssignedUserId != actor.UserId)
        {
            copy.AssignedUserId = actor.UserId ?? 0;
            copy.AssignedUserName = actor.DisplayName;
        }

        if (copy.IsScheduled && shiftDays != 0)
        {
            copy.StartAt = copy.StartAt.AddDays(shiftDays);
            copy.EndAt = copy.EndAt.AddDays(shiftDays);
        }

        if (!copy.IsScheduled) copy.StartAt = copy.EndAt = DateTime.Now;
        InsertTaskRow(transaction, copy, actor.UserId ?? 0, shiftDays == 0 ? $"copy of task {TaskKey(taskId)}" : $"task {TaskKey(taskId)} a week on");
        if (copy.VisitUnitIds is { Count: > 0 } units) WriteVisitUnits(transaction, copy.Id, units);
        transaction.Commit();
        return copy.Id;
    }

    /// <summary>The open tasks of a board (not completed), by name: the choices for Waiting on (BRD.13).</summary>
    public static List<CalendarTask> GetOpenBoardTasks(int boardId) =>
        QueryTasks("WHERE t.BoardID = $board AND t.IsCompleted = 0 ORDER BY t.Name COLLATE NOCASE, t.ID", ("$board", boardId));

    /// <summary>
    /// A board's tasks for its flow metrics (BRD.16): every task created or completed on or after <paramref name="since"/>, and
    /// every open one, archived or not.
    /// </summary>
    public static List<CalendarTask> GetBoardTasksSince(int boardId, DateTime since) =>
        QueryTasks("WHERE t.BoardID = $board AND (t.IsCompleted = 0 OR t.CompletedAt >= $since OR t.CreatedAt >= $since) ORDER BY t.ID",
            ("$board", boardId), ("$since", Iso(since)));

    /// <summary>The tasks with these IDs, in ID order.</summary>
    public static List<CalendarTask> GetTasks(IEnumerable<int> ids)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return new List<CalendarTask>();
        return QueryTasks($"WHERE t.ID IN ({string.Join(",", list.Select(i => i.ToString(CultureInfo.InvariantCulture)))}) ORDER BY t.ID");
    }

    /// <summary>
    /// Marks a task blocked with a reason and note (BRD.07), or clears it (null <paramref name="reason"/>). Only the assignee or
    /// an administrator may; the change is in the audit trail.
    /// </summary>
    public static void SetBlocked(int taskId, string? reason, string? note, User actor)
    {
        if (reason is not null && !BlockedReasons.All.Contains(reason)) throw new ArgumentException("Choose a reason from the list.", nameof(reason));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RefuseOthersTask(transaction, taskId, actor);
        var was = ReadAuditFields(transaction, taskId);
        Db.Execute(transaction, "UPDATE CalendarTasks SET BlockedReason = $r, BlockedNote = $n WHERE ID = $id",
            ("$r", reason), ("$n", reason is null ? null : note.NullIfBlank()), ("$id", taskId));
        var now = ReadAuditFields(transaction, taskId);
        AuditTrail.RecordChanges(transaction, Entity, TaskKey(taskId), new (string, string?, string?)[] { ("Blocked", was.Plan.Blocked, now.Plan.Blocked) });
        transaction.Commit();
    }

    /// <summary>Adds (or with <paramref name="remove"/> removes) one task label on each task (BRD.11 bulk action); returns the count changed.</summary>
    public static int SetLabel(IEnumerable<int> taskIds, string label, bool remove, User actor)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var changed = 0;
        foreach (var id in taskIds.Distinct())
        {
            RefuseOthersTask(transaction, id, actor);
            var tags = RecordTags.Get(transaction, TaskLabels.Entity, id);
            var before = string.Join(";", tags);
            if (remove) tags.RemoveAll(t => string.Equals(t, label, StringComparison.CurrentCultureIgnoreCase));
            else tags.Add(label);
            if (!RecordTags.Set(transaction, TaskLabels.Entity, id, tags)) continue;
            AuditTrail.Record(transaction, Entity, TaskKey(id), AuditTrail.Changed, "Labels", before.NullIfBlank(),
                string.Join(";", RecordTags.Get(transaction, TaskLabels.Entity, id)).NullIfBlank());
            changed++;
        }

        transaction.Commit();
        return changed;
    }

    /// <summary>Refuses a client account, and a physicist changing a task that is not theirs.</summary>
    private static void RefuseOthersTask(SqliteTransaction transaction, int taskId, User actor)
    {
        if (!ClientAccess.CanEdit(actor)) throw new UnauthorizedAccessException(BoardRules.ClientRefusal);
        var owner = Db.Query(transaction, "SELECT AssignedUserID FROM CalendarTasks WHERE ID = $id", r => r.Int(0), ("$id", taskId));
        if (owner.Count == 0) throw new InvalidOperationException(TaskGone);
        if (!actor.IsAdministrator && owner[0] != actor.UserId) throw new UnauthorizedAccessException(OthersTasksRefusal);
    }
}

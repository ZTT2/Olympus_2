using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Boards;

namespace Olympus_2.Models;

/// <summary>The board side of calendar tasks: moving cards, scheduling, the board and archive lists, links and deleted accounts.</summary>
public static partial class CalendarTaskRepository
{
    // ------------------------------------------------------------------ boards

    /// <summary>What <see cref="MoveTask"/> did: whether the card moved, the sentence to show when it did not, and its effect on the task.</summary>
    public sealed record MoveResult(bool Moved, string? Refusal, MoveEffect Effect, IReadOnlyList<string>? RulesDone = null);

    /// <summary>
    /// Moves a task's card to position <paramref name="index"/> of a column (a negative index means the end, except in
    /// a Done column, where 0 or less puts the newest card on top), on the same board or another. Entering a Done column completes the task; leaving one re-opens it and clears its
    /// approval. Who may move what is decided by <see cref="BoardRules.PlanMove"/>; a refused move changes nothing.
    /// </summary>
    public static MoveResult MoveTask(int taskId, int columnId, int index, User actor, bool runRules = true)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var tasks = Db.Query(transaction, """
                                          SELECT t.AssignedUserID, t.IsCompleted, t.IsApproved, t.ColumnID, c.Name
                                          FROM CalendarTasks t LEFT JOIN TaskBoardColumns c ON c.ID = t.ColumnID
                                          WHERE t.ID = $id
                                          """,
            r => (Assigned: r.GetInt32(0), Completed: r.GetInt32(1) == 1, Approved: r.GetInt32(2) == 1, Column: r.Int(3), ColumnName: r.Str(4)),
            ("$id", taskId));
        if (tasks.Count == 0) return new MoveResult(false, "That task no longer exists.", MoveEffect.None);
        var targets = Db.Query(transaction, """
                                            SELECT c.BoardID, c.Name, c.ColumnType, b.IsClosed, b.Name
                                            FROM TaskBoardColumns c JOIN TaskBoards b ON b.ID = c.BoardID WHERE c.ID = $id
                                            """,
            r => (Board: r.GetInt32(0), Name: r.GetString(1), Type: BoardRules.ParseType(r.Str(2)), Closed: r.Bool(3) ?? false, BoardName: r.Str(4)),
            ("$id", columnId));
        if (targets.Count == 0) return new MoveResult(false, "That column no longer exists.", MoveEffect.None);

        var task = tasks[0];
        var target = targets[0];
        // A closed board is hidden: a card moved onto it would be on no board anyone can see.
        if (target.Closed) return new MoveResult(false, $"The board \"{target.BoardName}\" is closed.", MoveEffect.None);
        var plan = BoardRules.PlanMove(actor, task.Assigned, task.Completed, task.Approved, target.Type);
        if (!plan.Allowed) return new MoveResult(false, plan.Refusal, MoveEffect.None);

        var now = Iso(DateTime.Now);
        var effectSql = plan.Effect switch
        {
            MoveEffect.Complete => ", IsCompleted = 1, CompletedAt = $now",
            MoveEffect.Reopen => ", IsCompleted = 0, CompletedAt = NULL, IsApproved = 0, ApprovedByUserID = NULL, ApprovedAt = NULL",
            _ => string.Empty
        };
        // The card's age (BRD.08) starts again when it enters another column (the right-hand sides read the old row).
        Db.Execute(transaction,
            $"UPDATE CalendarTasks SET ColumnSince = CASE WHEN ColumnID = $column THEN ColumnSince ELSE $now END, BoardID = $board, ColumnID = $column{effectSql} WHERE ID = $id",
            ("$board", target.Board), ("$column", columnId), ("$now", now), ("$id", taskId));

        if (target.Type == BoardColumnType.Done && index <= 0)
        {
            // A Done column keeps every finished task, so it is never renumbered: the newest goes on top.
            Db.Execute(transaction, """
                                    UPDATE CalendarTasks
                                    SET CardOrder = COALESCE((SELECT MIN(x.CardOrder) - 1 FROM CalendarTasks x WHERE x.ColumnID = $column AND x.ID <> $id), 0)
                                    WHERE ID = $id
                                    """, ("$column", columnId), ("$id", taskId));
        }
        else
        {
            var order = Db.Query(transaction, $"""
                                               SELECT t.ID FROM CalendarTasks t LEFT JOIN TaskBoards b ON b.ID = t.BoardID
                                               WHERE t.ColumnID = $column AND t.ID <> $id AND NOT {ArchivedSql}
                                               ORDER BY t.CardOrder, t.ID
                                               """, r => r.GetInt32(0), ("$column", columnId), ("$id", taskId), ("$now", now));
            order.Insert(index < 0 || index > order.Count ? order.Count : index, taskId);
            var start = (int)Db.ScalarLong(transaction, $"""
                                                         SELECT COALESCE(MIN(t.CardOrder), 0) FROM CalendarTasks t LEFT JOIN TaskBoards b ON b.ID = t.BoardID
                                                         WHERE t.ColumnID = $column AND t.ID <> $id AND NOT {ArchivedSql}
                                                         """, ("$column", columnId), ("$id", taskId), ("$now", now));
            for (var i = 0; i < order.Count; i++)
                Db.Execute(transaction, "UPDATE CalendarTasks SET CardOrder = $order WHERE ID = $id AND CardOrder <> $order",
                    ("$order", start + i), ("$id", order[i]));
        }

        if (task.Column != columnId)
            AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Column", task.ColumnName, target.Name);
        if (plan.Effect == MoveEffect.Complete)
            AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Completed", "No", "Yes");
        if (plan.Effect == MoveEffect.Reopen)
        {
            AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Completed", "Yes", "No");
            if (task.Approved) AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Approved", "Yes", "No");
        }

        // Board rules (BRD.15) run when the card enters another column.
        var rulesDone = runRules && task.Column != columnId ? RunBoardRules(transaction, taskId, target.Board, columnId, target.Type, actor) : new List<string>();

        transaction.Commit();
        return new MoveResult(true, null, plan.Effect, rulesDone);
    }

    /// <summary>
    /// Gives a task its dates, or with both null takes them away (the task then sits on its board only). The same
    /// accounts that may move a task may schedule it.
    /// </summary>
    public static void SetSchedule(int taskId, DateTime? startAt, DateTime? endAt, User actor)
    {
        if ((startAt is null) != (endAt is null)) throw new ArgumentException("Give both a start and an end, or neither.");
        if (startAt is { } s && endAt is { } e && e <= s) throw new ArgumentException("A task must end after it starts.");

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var assigned = Db.Query(transaction, "SELECT AssignedUserID FROM CalendarTasks WHERE ID = $id", r => r.GetInt32(0), ("$id", taskId));
        if (assigned.Count == 0) throw new InvalidOperationException("That task no longer exists.");
        if (!BoardRules.CanChange(actor, assigned[0]))
            throw new UnauthorizedAccessException(ClientAccess.CanEdit(actor) ? "You can schedule only the tasks assigned to you." : BoardRules.ClientRefusal);

        if (startAt is not null) RefuseWhileWaiting(transaction, taskId);
        var was = ReadAuditFields(transaction, taskId);
        if (startAt is { } start && endAt is { } end)
            Db.Execute(transaction, "UPDATE CalendarTasks SET StartAt = $s, EndAt = $e, IsScheduled = 1 WHERE ID = $id",
                ("$s", Iso(start)), ("$e", Iso(end)), ("$id", taskId));
        else
            Db.Execute(transaction, "UPDATE CalendarTasks SET IsScheduled = 0 WHERE ID = $id", ("$id", taskId));
        var now = ReadAuditFields(transaction, taskId);
        AuditTrail.RecordChanges(transaction, Entity, TaskKey(taskId), new (string, string?, string?)[]
        {
            ("StartAt", was.StartAt, now.StartAt), ("EndAt", was.EndAt, now.EndAt), ("Scheduled", was.Scheduled, now.Scheduled),
        });
        transaction.Commit();
    }

    private static List<CalendarTask> QueryTasks(string tail, params (string Name, object? Value)[] parameters) =>
        Db.Query($"{SelectTaskColumns} {tail}", ReadTask, parameters);

    /// <summary>Every task on a board that is not archived, in card order. Physicists see all of a shared board's tasks.</summary>
    public static List<CalendarTask> GetBoardTasks(int boardId, DateTime now) =>
        QueryTasks($"WHERE t.BoardID = $board AND {InUseSql} AND NOT {ArchivedSql} ORDER BY t.CardOrder, t.ID", ("$board", boardId), ("$now", Iso(now)));

    /// <summary>One account's tasks on every open board that are not archived (the My tasks tab).</summary>
    public static List<CalendarTask> GetTasksAssignedTo(int userId, DateTime now) =>
        QueryTasks($"WHERE t.AssignedUserID = $user AND COALESCE(b.IsClosed, 0) = 0 AND {InUseSql} AND NOT {ArchivedSql} ORDER BY t.CardOrder, t.ID",
            ("$user", userId), ("$now", Iso(now)));

    /// <summary>The most archived tasks <see cref="GetArchivedTasks"/> returns unless asked for fewer or more.</summary>
    public const int DefaultArchiveLimit = 500;

    /// <summary>Archived tasks, newest first, of one board or of all, optionally those whose text contains <paramref name="search"/>.</summary>
    public static List<CalendarTask> GetArchivedTasks(int? boardId, string? search, DateTime now, int limit = DefaultArchiveLimit)
    {
        var like = string.IsNullOrWhiteSpace(search) ? null : "%" + search.Trim().Replace("%", "").Replace("_", "") + "%";
        return QueryTasks($"""
                           WHERE {ArchivedSql} AND ($board IS NULL OR t.BoardID = $board)
                             AND ($q IS NULL OR t.Name LIKE $q OR t.Description LIKE $q OR t.Notes LIKE $q OR lu.SerialNumber LIKE $q
                                  OR ls.SiteName LIKE $q OR us.SiteName LIKE $q)
                           ORDER BY MAX(COALESCE(t.CompletedAt, t.ApprovedAt), COALESCE(t.ApprovedAt, t.CompletedAt)) DESC, t.ID DESC
                           LIMIT $limit
                           """, ("$board", boardId), ("$q", like), ("$now", Iso(now)), ("$limit", limit));
    }

    /// <summary>The calendar's tasks that overlap [firstDay, lastDay], with the same visibility as <see cref="GetTasksForDay"/>.</summary>
    public static List<CalendarTask> GetTasksInRange(DateTime firstDay, DateTime lastDay, User viewer) =>
        QueryTasks($"""
                    WHERE t.StartAt < $rangeEnd AND t.EndAt > $rangeStart AND {OnCalendarSql}
                      AND ($viewerId IS NULL OR t.AssignedUserID = $viewerId)
                    ORDER BY t.StartAt, t.ID
                    """, ("$rangeStart", Iso(firstDay.Date)), ("$rangeEnd", Iso(lastDay.Date.AddDays(1))), ("$viewerId", ViewerFilter(viewer)));

    /// <summary>Open tasks with no date that the viewer would see on the calendar if they had one.</summary>
    public static int CountUnscheduled(User viewer) =>
        (int)Db.Query($"SELECT COUNT(*) FROM CalendarTasks t WHERE t.IsScheduled = 0 AND t.IsCompleted = 0 AND {InUseSql} AND ($viewerId IS NULL OR t.AssignedUserID = $viewerId)",
            r => r.GetInt64(0), ("$viewerId", ViewerFilter(viewer))).FirstOrDefault();

    /// <summary>Finished tasks an administrator has not approved yet (the sidebar's Boards count, SHL.07).</summary>
    public static int CountAwaitingApproval() =>
        (int)Db.Query($"SELECT COUNT(*) FROM CalendarTasks t WHERE t.IsCompleted = 1 AND t.IsApproved = 0 AND {InUseSql}", r => r.GetInt64(0)).FirstOrDefault();

    /// <summary>The tasks linked to a unit that are not archived, in card order.</summary>
    public static List<CalendarTask> GetTasksForUnit(int unitId, DateTime now) =>
        QueryTasks($"WHERE t.UnitID = $unit AND NOT {ArchivedSql} ORDER BY t.IsCompleted, t.StartAt, t.ID", ("$unit", unitId), ("$now", Iso(now)));

    /// <summary>Every open task that is linked to a unit, earliest first (the unit pipeline shows a unit's first).</summary>
    public static List<CalendarTask> GetOpenUnitTasks() =>
        QueryTasks($"WHERE t.UnitID IS NOT NULL AND t.IsCompleted = 0 AND {InUseSql} ORDER BY t.IsScheduled DESC, t.StartAt, t.ID");

    /// <summary>The units that have an open task linked to them.</summary>
    public static HashSet<int> OpenTaskUnitIds()
    {
        try
        {
            return Db.Query("SELECT DISTINCT UnitID FROM CalendarTasks WHERE IsCompleted = 0 AND UnitID IS NOT NULL", r => r.GetInt32(0)).ToHashSet();
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return new HashSet<int>();   // no calendar tables in this database yet
        }
    }

    private static bool HasBoardColumns(SqliteConnection connection) =>
        Db.TableExists(connection, "CalendarTasks") && Db.HasColumn(connection, "CalendarTasks", "ColumnID")
                                                    && Db.TableExists(connection, "TaskBoards");

    /// <summary>
    /// Clears the unit, site and follow-up links that point at a row that no longer exists. Called in the transaction
    /// that deleted the unit, site or follow-up: the tasks stay, only the link goes.
    /// </summary>
    public static void ClearDanglingLinks(SqliteTransaction transaction)
    {
        if (!HasBoardColumns(transaction.Connection!)) return;
        Db.Execute(transaction, "UPDATE CalendarTasks SET UnitID = NULL WHERE UnitID IS NOT NULL AND UnitID NOT IN (SELECT ID FROM Units)");
        Db.Execute(transaction, "UPDATE CalendarTasks SET SiteID = NULL WHERE SiteID IS NOT NULL AND SiteID NOT IN (SELECT ID FROM Sites)");
        Db.Execute(transaction, "UPDATE CalendarTasks SET FollowUpID = NULL WHERE FollowUpID IS NOT NULL AND FollowUpID NOT IN (SELECT ID FROM TestIssues)");
        if (Db.TableExists(transaction.Connection!, "CalendarTaskUnits"))
            Db.Execute(transaction, "DELETE FROM CalendarTaskUnits WHERE UnitID NOT IN (SELECT ID FROM Units)");
    }

    /// <summary>
    /// The tasks that stop an account from being deleted: those it is assigned to, created or approved that are not
    /// archived yet. Archived tasks do not count; <see cref="ForgetUser"/> keeps them readable.
    /// </summary>
    public static long CountTasksBlockingUserDeletion(SqliteTransaction transaction, int userId)
    {
        const string refersToUser = "(t.AssignedUserID = $id OR t.CreatedByUserID = $id OR t.ApprovedByUserID = $id)";
        if (!HasBoardColumns(transaction.Connection!))
            return Db.ScalarLong(transaction, $"SELECT COUNT(*) FROM CalendarTasks t WHERE {refersToUser}", ("$id", userId));
        return Db.ScalarLong(transaction, $"""
                                           SELECT COUNT(*) FROM CalendarTasks t LEFT JOIN TaskBoards b ON b.ID = t.BoardID
                                           WHERE {refersToUser} AND NOT {ArchivedSql}
                                           """, ("$id", userId), ("$now", Iso(DateTime.Now)));
    }

    /// <summary>
    /// Detaches an account that is being deleted from the (archived) tasks that still name it. The assignee's name is
    /// kept as text in <c>AssignedUserName</c>, which then shows instead of the account's name, and the task passes to
    /// <paramref name="heirUserId"/> (the administrator who deletes the account), because <c>AssignedUserID</c> must
    /// point at an account. Who created and approved the tasks is not rewritten. Called in the transaction that deletes
    /// the account, before the delete.
    /// </summary>
    public static void ForgetUser(SqliteTransaction transaction, int userId, int? heirUserId)
    {
        if (!HasBoardColumns(transaction.Connection!)) return;
        var heir = heirUserId is { } given && given != userId
            ? given
            : (int)Db.ScalarLong(transaction, "SELECT COALESCE(MIN(ID), 0) FROM Users WHERE ID <> $id AND AccessLevel = $admin",
                ("$id", userId), ("$admin", AccessLevels.Administrator));
        if (heir == 0) return;   // no other account: nothing can take the tasks, and the delete is refused elsewhere
        var names = Db.Query(transaction, "SELECT ID, Username FROM Users WHERE ID IN ($id, $heir)", r => (Id: r.GetInt32(0), Name: r.Str(1)),
            ("$id", userId), ("$heir", heir));
        var was = names.FirstOrDefault(n => n.Id == userId).Name;
        var now = names.FirstOrDefault(n => n.Id == heir).Name;
        foreach (var taskId in Db.Query(transaction, "SELECT ID FROM CalendarTasks WHERE AssignedUserID = $id", r => r.GetInt32(0), ("$id", userId)))
            AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "AssignedTo (account deleted)", was, now);
        Db.Execute(transaction, """
                                UPDATE CalendarTasks
                                SET AssignedUserName = COALESCE(AssignedUserName,
                                        (SELECT COALESCE(NULLIF(TRIM(COALESCE(FirstName, '') || ' ' || COALESCE(LastName, '')), ''), Username)
                                         FROM Users WHERE ID = $id)),
                                    AssignedUserID = $heir
                                WHERE AssignedUserID = $id
                                """, ("$id", userId), ("$heir", heir));
        // CreatedByUserID and ApprovedByUserID stay as stored (A05-07): who created and approved a finished task is part
        // of its record. User IDs are never reused (AUTOINCREMENT), so they name the deleted account and nobody else.
    }
}

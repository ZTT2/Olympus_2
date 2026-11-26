using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Boards;

namespace Olympus_2.Models;

/// <summary>
/// Data access for calendar tasks (the cards of task boards and the entries of the dashboard calendar) and their
/// image attachments. A task always sits in one column of one board; the board tables belong to
/// <see cref="TaskBoardManager"/>.
/// Dates are stored as ISO-8601 local time text ("yyyy-MM-ddTHH:mm:ss"), which sorts and
/// compares correctly as plain strings in SQLite.
/// </summary>
public static partial class CalendarTaskRepository
{
    private const string IsoFormat = "s";

    /// <summary>
    /// Creates the task tables if they are missing. <see cref="Olympus_2.Data.DatabaseSchema.EnsureCreated(bool)"/>
    /// calls it before the sync schema, which needs these tables to give them a Uid.
    /// </summary>
    public static void EnsureTables()
    {
        const string createTasks = """
            CREATE TABLE IF NOT EXISTS CalendarTasks (
                ID                INTEGER PRIMARY KEY AUTOINCREMENT,
                Name              TEXT NOT NULL,
                Description       TEXT,
                StartAt           TEXT NOT NULL,
                EndAt             TEXT NOT NULL,
                Notes             TEXT,
                AssignedUserID    INTEGER NOT NULL REFERENCES Users(ID),
                CreatedByUserID   INTEGER NOT NULL,
                CreatedAt         TEXT NOT NULL,
                IsCompleted       INTEGER NOT NULL DEFAULT 0,
                CompletedAt       TEXT,
                IsApproved        INTEGER NOT NULL DEFAULT 0,
                ApprovedByUserID  INTEGER,
                ApprovedAt        TEXT);
            """;

        const string createAttachments = """
            CREATE TABLE IF NOT EXISTS CalendarTaskAttachments (
                ID           INTEGER PRIMARY KEY AUTOINCREMENT,
                TaskID       INTEGER NOT NULL REFERENCES CalendarTasks(ID),
                FileName     TEXT NOT NULL,
                ContentType  TEXT NOT NULL,
                Data         BLOB NOT NULL,
                AddedAt      TEXT NOT NULL);
            """;

        using var connection = Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = createTasks;
        command.ExecuteNonQuery();
        command.CommandText = createAttachments;
        command.ExecuteNonQuery();

        // Boards (additive): where the card sits, whether it has a date, what it is linked to, and the assignee's
        // name kept for a finished task whose account was deleted later.
        foreach (var (column, definition) in new[]
                 {
                     ("BoardID", "INTEGER"), ("ColumnID", "INTEGER"), ("CardOrder", "INTEGER NOT NULL DEFAULT 0"),
                     ("IsScheduled", "INTEGER NOT NULL DEFAULT 1"), ("UnitID", "INTEGER"), ("SiteID", "INTEGER"),
                     ("FollowUpID", "INTEGER"), ("AssignedUserName", "TEXT"),
                 })
            if (!Db.HasColumn(connection, "CalendarTasks", column))
                Db.Execute(connection, $"ALTER TABLE CalendarTasks ADD COLUMN {column} {definition}");

        // The board tables, the default board, and a column for every task that has none yet.
        TaskBoardManager.CreateTables();
    }

    /// <summary>Accounts a task can be assigned to: administrators and physicists (client accounts are excluded).</summary>
    public static List<User> GetUsers()
    {
        var users = new List<User>();
        using var connection = Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT ID, FirstName, LastName, Username, Title
            FROM Users
            WHERE AccessLevel IS NULL OR AccessLevel < 2
            ORDER BY LastName COLLATE NOCASE, FirstName COLLATE NOCASE, Username COLLATE NOCASE
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            users.Add(new User
            {
                UserId = reader.GetInt32(0),
                FirstName = reader.IsDBNull(1) ? null : reader.GetString(1),
                LastName = reader.IsDBNull(2) ? null : reader.GetString(2),
                Username = reader.IsDBNull(3) ? null : reader.GetString(3),
                Title = reader.IsDBNull(4) ? null : reader.GetString(4),
            });
        }
        return users;
    }

    /// <summary>
    /// Tasks whose time span overlaps the given day. Admins see every user's tasks;
    /// other users see only the tasks assigned to them. With <paramref name="boardId"/>, only that board's tasks.
    /// </summary>
    public static List<CalendarTask> GetTasksForDay(DateTime day, User viewer, int? boardId = null)
    {
        var dayStart = day.Date;
        var dayEnd = dayStart.AddDays(1);

        var tasks = new List<CalendarTask>();
        using var connection = Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            {SelectTaskColumns}
            WHERE t.StartAt < $dayEnd
              AND t.EndAt > $dayStart
              AND {OnCalendarSql}
              AND ($viewerId IS NULL OR t.AssignedUserID = $viewerId)
              AND ($boardId IS NULL OR t.BoardID = $boardId)
            ORDER BY t.StartAt
            """;
        command.Parameters.AddWithValue("$boardId", (object?)boardId ?? DBNull.Value);
        command.Parameters.AddWithValue("$dayStart", dayStart.ToString(IsoFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$dayEnd", dayEnd.ToString(IsoFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$viewerId", ViewerFilter(viewer));

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            tasks.Add(ReadTask(reader));
        }
        return tasks;
    }

    /// <summary>
    /// Every day in [firstDay, lastDay] that has at least one task visible to the viewer.
    /// A task ending exactly at midnight does not mark the following day, matching GetTasksForDay.
    /// </summary>
    public static HashSet<DateTime> GetTaskDays(DateTime firstDay, DateTime lastDay, User viewer) =>
        new(GetTaskCountsByDay(firstDay, lastDay, viewer).Keys);

    /// <summary>
    /// Number of tasks visible to the viewer on each day in [firstDay, lastDay] (days without tasks are absent).
    /// A multi-day task counts on every day it overlaps. Used by the dashboard's month grid.
    /// </summary>
    public static Dictionary<DateTime, int> GetTaskCountsByDay(DateTime firstDay, DateTime lastDay, User viewer, int? boardId = null)
    {
        var rangeStart = firstDay.Date;
        var rangeEnd = lastDay.Date.AddDays(1);
        var counts = new Dictionary<DateTime, int>();

        using var connection = Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT t.StartAt, t.EndAt
            FROM CalendarTasks t
            WHERE t.StartAt < $rangeEnd
              AND t.EndAt > $rangeStart
              AND {OnCalendarSql}
              AND ($viewerId IS NULL OR t.AssignedUserID = $viewerId)
              AND ($boardId IS NULL OR t.BoardID = $boardId)
            """;
        command.Parameters.AddWithValue("$boardId", (object?)boardId ?? DBNull.Value);
        command.Parameters.AddWithValue("$rangeStart", rangeStart.ToString(IsoFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$rangeEnd", rangeEnd.ToString(IsoFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$viewerId", ViewerFilter(viewer));

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var start = ParseDate(reader.GetString(0));
            var end = ParseDate(reader.GetString(1));
            var first = start.Date > rangeStart ? start.Date : rangeStart;
            for (var day = first; day < rangeEnd && day < end; day = day.AddDays(1))
            {
                counts[day] = counts.TryGetValue(day, out var n) ? n + 1 : 1;
            }
        }
        return counts;
    }

    public static CalendarTask? GetTask(int taskId)
    {
        using var connection = Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"{SelectTaskColumns} WHERE t.ID = $id";
        command.Parameters.AddWithValue("$id", taskId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadTask(reader) : null;
    }

    public static List<TaskAttachment> GetAttachments(int taskId)
    {
        var attachments = new List<TaskAttachment>();
        using var connection = Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT ID, TaskID, FileName, ContentType, Data, AddedAt
            FROM CalendarTaskAttachments
            WHERE TaskID = $taskId
            ORDER BY ID
            """;
        command.Parameters.AddWithValue("$taskId", taskId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var attachment = new TaskAttachment
            {
                Id = reader.GetInt32(0),
                TaskId = reader.GetInt32(1),
                FileName = reader.GetString(2),
                ContentType = reader.GetString(3),
                Data = (byte[])reader.GetValue(4),
                AddedAt = DateTime.ParseExact(reader.GetString(5), IsoFormat, CultureInfo.InvariantCulture),
            };
            attachment.LoadThumbnail();
            attachments.Add(attachment);
        }
        return attachments;
    }

    /// <summary>
    /// Inserts or updates a task together with its attachment changes, in one transaction.
    /// Completion and approval flags and the column are never touched here; they have their own methods
    /// (<see cref="MarkComplete"/>, <see cref="Approve"/>, <see cref="MoveTask"/>). A new task goes in
    /// <see cref="CalendarTask.ColumnId"/>, or in the default board's first To do column when that is 0.
    /// Physicists may add and edit only tasks assigned to themselves; client accounts may not write at all.
    /// A new task gets its <see cref="CalendarTask.Id"/> only when the save is committed: after a failure it is 0 again,
    /// so retrying the same task inserts it. Each added attachment gets its <see cref="TaskAttachment.Id"/> (and
    /// <see cref="TaskAttachment.TaskId"/>) only after the commit too, so a caller that saves again (after a failed card move)
    /// does not add it twice, and one that retries after a failure adds it once.
    /// </summary>
    public static int SaveTask(CalendarTask task, IEnumerable<TaskAttachment> addedAttachments,
        IEnumerable<int> removedAttachmentIds, User actor)
    {
        if (!ClientAccess.CanEdit(actor)) throw new UnauthorizedAccessException(BoardRules.ClientRefusal);
        if (!actor.IsAdministrator && task.AssignedUserId != actor.UserId)
        {
            throw new UnauthorizedAccessException(OthersTasksRefusal);
        }

        if (!task.IsScheduled)
        {
            // A task with no date keeps valid date text in the NOT NULL columns; no calendar query reads it.
            task.StartAt = task.EndAt = DateTime.Now;
        }

        var isNew = task.Id == 0;
        try
        {
            return SaveTaskInTransaction(task, addedAttachments, removedAttachmentIds, actor);
        }
        catch
        {
            if (isNew) task.Id = 0;   // the insert was rolled back
            throw;
        }
    }

    private static int SaveTaskInTransaction(CalendarTask task, IEnumerable<TaskAttachment> addedAttachments,
        IEnumerable<int> removedAttachmentIds, User actor)
    {
        var actingUserId = actor.UserId ?? 0;
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        AuditFields? before = null;
        if (task.Id != 0 && !actor.IsAdministrator
            && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM CalendarTasks WHERE ID = $id AND AssignedUserID = $user",
                ("$id", task.Id), ("$user", actor.UserId)) == 0)
        {
            throw new UnauthorizedAccessException(OthersTasksRefusal);
        }

        if (task.Id == 0)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            var (boardId, columnId) = ColumnForNewTask(transaction, task.ColumnId);
            task.BoardId = boardId;
            task.ColumnId = columnId;
            task.CardOrder = (int)Db.ScalarLong(transaction, "SELECT COALESCE(MAX(CardOrder), -1) + 1 FROM CalendarTasks WHERE ColumnID = $c", ("$c", columnId));
            insert.CommandText = """
                INSERT INTO CalendarTasks
                    (Name, Description, StartAt, EndAt, Notes, AssignedUserID, CreatedByUserID, CreatedAt,
                     IsScheduled, UnitID, SiteID, FollowUpID, BoardID, ColumnID, CardOrder)
                VALUES
                    ($name, $description, $startAt, $endAt, $notes, $assignedUserId, $createdBy, $createdAt,
                     $isScheduled, $unitId, $siteId, $followUpId, $boardId, $columnId, $cardOrder)
                """;
            BindTaskFields(insert, task);
            insert.Parameters.AddWithValue("$boardId", boardId);
            insert.Parameters.AddWithValue("$columnId", columnId);
            insert.Parameters.AddWithValue("$cardOrder", task.CardOrder);
            insert.Parameters.AddWithValue("$createdBy", actingUserId);
            insert.Parameters.AddWithValue("$createdAt", DateTime.Now.ToString(IsoFormat, CultureInfo.InvariantCulture));
            insert.ExecuteNonQuery();

            using var lastId = connection.CreateCommand();
            lastId.Transaction = transaction;
            lastId.CommandText = "SELECT last_insert_rowid()";
            task.Id = Convert.ToInt32(lastId.ExecuteScalar(), CultureInfo.InvariantCulture);
            var created = ReadAuditFields(transaction, task.Id);
            AuditTrail.Record(transaction, Entity, TaskKey(task.Id), AuditTrail.Created, null, null,
                $"{created.Name}, assigned to {created.AssignedTo}");
        }
        else
        {
            before = ReadAuditFields(transaction, task.Id);
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE CalendarTasks
                SET Name = $name, Description = $description, StartAt = $startAt, EndAt = $endAt,
                    Notes = $notes,
                    AssignedUserName = CASE WHEN AssignedUserID = $assignedUserId THEN AssignedUserName ELSE NULL END,
                    AssignedUserID = $assignedUserId,
                    IsScheduled = $isScheduled, UnitID = $unitId, SiteID = $siteId, FollowUpID = $followUpId
                WHERE ID = $id
                """;
            BindTaskFields(update, task);
            update.Parameters.AddWithValue("$id", task.Id);
            if (update.ExecuteNonQuery() == 0)
                throw new InvalidOperationException("This task no longer exists. Close the dialog and open the calendar again.");
        }

        if (before is { } was)
        {
            var now = ReadAuditFields(transaction, task.Id);
            AuditTrail.RecordChanges(transaction, Entity, TaskKey(task.Id), new (string, string?, string?)[]
            {
                ("Name", was.Name, now.Name),
                ("Description", was.Description, now.Description),
                ("StartAt", was.StartAt, now.StartAt),
                ("EndAt", was.EndAt, now.EndAt),
                ("Notes", was.Notes, now.Notes),
                ("AssignedTo", was.AssignedTo, now.AssignedTo),
                ("Scheduled", was.Scheduled, now.Scheduled),
                ("Unit", was.Unit, now.Unit),
                ("Site", was.Site, now.Site),
                ("Follow-up", was.FollowUp, now.FollowUp),
            });
        }

        foreach (var attachmentId in removedAttachmentIds)
        {
            var removedName = Db.Query(transaction, "SELECT FileName FROM CalendarTaskAttachments WHERE ID = $id AND TaskID = $taskId",
                r => r.Str(0), ("$id", attachmentId), ("$taskId", task.Id));
            if (removedName.Count > 0)
                AuditTrail.Record(transaction, Entity, TaskKey(task.Id), AuditTrail.Changed, "Attachment removed", removedName[0], null);
            using var delete = connection.CreateCommand();
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM CalendarTaskAttachments WHERE ID = $id AND TaskID = $taskId";
            delete.Parameters.AddWithValue("$id", attachmentId);
            delete.Parameters.AddWithValue("$taskId", task.Id);
            delete.ExecuteNonQuery();
        }

        var insertedAttachments = new List<(TaskAttachment Attachment, int Id)>();
        foreach (var attachment in addedAttachments)
        {
            using var insertAttachment = connection.CreateCommand();
            insertAttachment.Transaction = transaction;
            insertAttachment.CommandText = """
                INSERT INTO CalendarTaskAttachments (TaskID, FileName, ContentType, Data, AddedAt)
                VALUES ($taskId, $fileName, $contentType, $data, $addedAt)
                """;
            insertAttachment.Parameters.AddWithValue("$taskId", task.Id);
            insertAttachment.Parameters.AddWithValue("$fileName", attachment.FileName);
            insertAttachment.Parameters.AddWithValue("$contentType", attachment.ContentType);
            insertAttachment.Parameters.AddWithValue("$data", attachment.Data);
            insertAttachment.Parameters.AddWithValue("$addedAt", DateTime.Now.ToString(IsoFormat, CultureInfo.InvariantCulture));
            insertAttachment.ExecuteNonQuery();
            insertedAttachments.Add((attachment, (int)Db.ScalarLong(transaction, "SELECT last_insert_rowid()")));
            AuditTrail.Record(transaction, Entity, TaskKey(task.Id), AuditTrail.Changed, "Attachment added", null, attachment.FileName);
        }

        transaction.Commit();
        foreach (var (attachment, id) in insertedAttachments)
        {
            attachment.Id = id;
            attachment.TaskId = task.Id;
        }
        return task.Id;
    }

    /// <summary>Deletes a task and its attachments. Administrators only.</summary>
    public static void DeleteTask(int taskId, User actor)
    {
        if (!actor.IsAdministrator)
        {
            throw new UnauthorizedAccessException("Only admins can delete tasks.");
        }

        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        var existing = ReadAuditFields(transaction, taskId);
        foreach (var sql in new[]
                 {
                     "DELETE FROM CalendarTaskAttachments WHERE TaskID = $id",
                     "DELETE FROM CalendarTasks WHERE ID = $id",
                 })
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            command.Parameters.AddWithValue("$id", taskId);
            command.ExecuteNonQuery();
        }
        if (existing.Name is not null)
            AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Deleted, "Task", $"{existing.Name}, assigned to {existing.AssignedTo}", null);
        transaction.Commit();
    }

    /// <summary>The audit trail's name for a calendar task.</summary>
    public const string Entity = "CalendarTask";

    private static string TaskKey(int taskId) => taskId.ToString(CultureInfo.InvariantCulture);

    /// <summary>What the audit trail shows of a task: text only, the assigned account by user name (never by row ID).</summary>
    private readonly record struct AuditFields(string? Name, string? Description, string? StartAt, string? EndAt, string? Notes, string? AssignedTo,
        string? Scheduled, string? Unit, string? Site, string? FollowUp);

    private static AuditFields ReadAuditFields(SqliteTransaction transaction, int taskId) =>
        Db.Query(transaction, """
                              SELECT t.Name, t.Description,
                                     CASE WHEN t.IsScheduled = 1 THEN t.StartAt END, CASE WHEN t.IsScheduled = 1 THEN t.EndAt END,
                                     t.Notes, COALESCE(t.AssignedUserName, u.Username),
                                     CASE WHEN t.IsScheduled = 1 THEN 'Yes' ELSE 'No' END,
                                     CASE WHEN lu.ID IS NOT NULL THEN 'S/N ' || lu.SerialNumber END, ls.SiteName, fi.TestName
                              FROM CalendarTasks t
                              LEFT JOIN Users u ON u.ID = t.AssignedUserID
                              LEFT JOIN Units lu ON lu.ID = t.UnitID
                              LEFT JOIN Sites ls ON ls.ID = t.SiteID
                              LEFT JOIN TestIssues fi ON fi.ID = t.FollowUpID
                              WHERE t.ID = $id
                              """,
            r => new AuditFields(r.Str(0), r.Str(1), r.Str(2), r.Str(3), r.Str(4), r.Str(5), r.Str(6), r.Str(7), r.Str(8), r.Str(9)),
            ("$id", taskId)) is [var row, ..]
            ? row
            : default;

    /// <summary>
    /// Marks a task complete and puts it at the top of its board's first Done column. Only the assigned user can do
    /// this here; the check lives in the WHERE clause (an administrator completes someone else's task by moving its
    /// card, <see cref="MoveTask"/>). Returns true if the task is now finished (completed and approved) and so has
    /// left the calendar.
    /// </summary>
    public static bool MarkComplete(int taskId, int assignedUserId)
    {
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        var columns = Db.Query(transaction, """
                                            SELECT c.Name, (SELECT d.Name FROM TaskBoardColumns d WHERE d.BoardID = t.BoardID AND d.ColumnType = 'Done'
                                                            ORDER BY d.SortOrder, d.ID LIMIT 1)
                                            FROM CalendarTasks t LEFT JOIN TaskBoardColumns c ON c.ID = t.ColumnID WHERE t.ID = $id
                                            """, r => (From: r.Str(0), Done: r.Str(1)), ("$id", taskId)).FirstOrDefault();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE CalendarTasks
            SET IsCompleted = 1, CompletedAt = $now,
                CardOrder = COALESCE((SELECT MIN(x.CardOrder) - 1 FROM CalendarTasks x WHERE x.ColumnID = (
                                SELECT c.ID FROM TaskBoardColumns c WHERE c.BoardID = CalendarTasks.BoardID AND c.ColumnType = 'Done'
                                ORDER BY c.SortOrder, c.ID LIMIT 1)), CardOrder),
                ColumnID = COALESCE((SELECT c.ID FROM TaskBoardColumns c WHERE c.BoardID = CalendarTasks.BoardID AND c.ColumnType = 'Done'
                                     ORDER BY c.SortOrder, c.ID LIMIT 1), ColumnID)
            WHERE ID = $id AND AssignedUserID = $userId AND IsCompleted = 0
            """;
        command.Parameters.AddWithValue("$now", DateTime.Now.ToString(IsoFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$id", taskId);
        command.Parameters.AddWithValue("$userId", assignedUserId);
        var completed = command.ExecuteNonQuery() > 0;
        if (completed)
        {
            AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Completed", "No", "Yes");
            if (columns.Done is not null && columns.Done != columns.From)
                AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Column", columns.From, columns.Done);
        }

        var finished = IsFinished(transaction, taskId);
        transaction.Commit();
        return finished;
    }

    /// <summary>
    /// Records an administrator's sign-off. Only completed, unapproved tasks can be approved, and only by an administrator
    /// who may edit (<see cref="BoardRules.ClientRefusal"/> for a client, <see cref="ApproveRefusal"/> for anyone else):
    /// the check is here, not only in the screens. The approval is stored under <paramref name="actor"/>.
    /// Returns true if the task is now finished (completed and approved) and so has left the calendar. It stays in
    /// its Done column and counts as archived after the board's archive period.
    /// </summary>
    public static bool Approve(int taskId, User actor)
    {
        if (actor is null) throw new UnauthorizedAccessException(ApproveRefusal);
        if (!ClientAccess.CanEdit(actor)) throw new UnauthorizedAccessException(BoardRules.ClientRefusal);
        if (!actor.IsAdministrator) throw new UnauthorizedAccessException(ApproveRefusal);
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE CalendarTasks
            SET IsApproved = 1, ApprovedByUserID = $adminId, ApprovedAt = $now
            WHERE ID = $id AND IsCompleted = 1 AND IsApproved = 0
            """;
        command.Parameters.AddWithValue("$now", DateTime.Now.ToString(IsoFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$id", taskId);
        command.Parameters.AddWithValue("$adminId", actor.UserId);
        var approved = command.ExecuteNonQuery() > 0;
        if (approved)
            AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Approved", "No", "Yes");

        var finished = IsFinished(transaction, taskId);
        transaction.Commit();
        return finished;
    }

    public const string ApproveRefusal = "Only an administrator can approve a task.";

    public const string OthersTasksRefusal = "Only admins can edit other users' tasks or assign tasks to other users.";

    /// <summary>On the calendar: the task has a date and is not finished (completed and approved).</summary>
    private const string OnCalendarSql = "t.IsScheduled = 1 AND NOT (t.IsCompleted = 1 AND t.IsApproved = 1)";

    /// <summary>
    /// Archived, as <see cref="BoardRules.IsArchived"/> defines it: completed, approved, and the board's archive period
    /// has passed since the later of the two. Needs the alias <c>b</c> for <c>TaskBoards</c> and the parameter <c>$now</c>.
    /// </summary>
    private const string ArchivedSql =
        "COALESCE(t.IsCompleted = 1 AND t.IsApproved = 1 AND julianday($now) - julianday(MAX(COALESCE(t.CompletedAt, t.ApprovedAt), " +
        "COALESCE(t.ApprovedAt, t.CompletedAt))) >= COALESCE(b.ArchiveAfterDays, 14), 0)";

    private static bool IsFinished(SqliteTransaction transaction, int taskId) =>
        Db.ScalarLong(transaction, "SELECT COUNT(*) FROM CalendarTasks WHERE ID = $id AND IsCompleted = 1 AND IsApproved = 1", ("$id", taskId)) > 0;

    private static string Iso(DateTime value) => value.ToString(IsoFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Where a new task goes: the column asked for, or (asked for none, or for a Done column, which a new task cannot
    /// start in) the first To do column of that board, or of the default board.
    /// </summary>
    private static (int BoardId, int ColumnId) ColumnForNewTask(SqliteTransaction transaction, int requestedColumnId)
    {
        int? boardId = null;
        if (requestedColumnId != 0)
        {
            var asked = Db.Query(transaction, "SELECT BoardID, ColumnType FROM TaskBoardColumns WHERE ID = $id",
                r => (Board: r.GetInt32(0), Type: BoardRules.ParseType(r.Str(1))), ("$id", requestedColumnId));
            if (asked.Count > 0 && asked[0].Type != BoardColumnType.Done) return (asked[0].Board, requestedColumnId);
            if (asked.Count > 0) boardId = asked[0].Board;
        }

        var first = Db.Query(transaction, """
                                          SELECT c.BoardID, c.ID
                                          FROM TaskBoardColumns c JOIN TaskBoards b ON b.ID = c.BoardID
                                          WHERE (b.ID = $board OR ($board IS NULL AND b.IsDefault = 1)) AND c.ColumnType <> 'Done'
                                          ORDER BY CASE c.ColumnType WHEN 'ToDo' THEN 0 ELSE 1 END, c.SortOrder, c.ID
                                          LIMIT 1
                                          """, r => (Board: r.GetInt32(0), Column: r.GetInt32(1)), ("$board", boardId));
        if (first.Count == 0) throw new InvalidOperationException("There is no board column to put the task in.");
        return first[0];
    }

    /// <summary>Every column of a task, with the names behind its board, column and links.</summary>
    private const string SelectTaskColumns = """
        SELECT t.ID, t.Name, t.Description, t.StartAt, t.EndAt, t.Notes,
               t.AssignedUserID, COALESCE(t.AssignedUserName, u.FirstName || ' ' || u.LastName, u.Username, ''),
               t.CreatedByUserID, t.IsCompleted, t.CompletedAt,
               t.IsApproved, t.ApprovedByUserID, t.ApprovedAt,
               t.BoardID, t.ColumnID, t.CardOrder, t.IsScheduled, t.UnitID, t.SiteID, t.FollowUpID,
               b.Name, c.Name, c.ColumnType, b.ArchiveAfterDays,
               lu.SerialNumber, lu.Modality, COALESCE(ls.SiteName, us.SiteName), fi.TestName, fi.Severity
        FROM CalendarTasks t
        LEFT JOIN Users u ON u.ID = t.AssignedUserID
        LEFT JOIN TaskBoards b ON b.ID = t.BoardID
        LEFT JOIN TaskBoardColumns c ON c.ID = t.ColumnID
        LEFT JOIN Units lu ON lu.ID = t.UnitID
        LEFT JOIN Sites us ON us.ID = CAST(lu.SiteID AS INTEGER)
        LEFT JOIN Sites ls ON ls.ID = t.SiteID
        LEFT JOIN TestIssues fi ON fi.ID = t.FollowUpID
        """;

    private static CalendarTask ReadTask(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Name = reader.GetString(1),
        Description = reader.IsDBNull(2) ? null : reader.GetString(2),
        StartAt = ParseDate(reader.GetString(3)),
        EndAt = ParseDate(reader.GetString(4)),
        Notes = reader.IsDBNull(5) ? null : reader.GetString(5),
        AssignedUserId = reader.GetInt32(6),
        AssignedUserName = reader.GetString(7).Trim(),
        CreatedByUserId = reader.GetInt32(8),
        IsCompleted = reader.GetInt32(9) == 1,
        CompletedAt = reader.IsDBNull(10) ? null : ParseDate(reader.GetString(10)),
        IsApproved = reader.GetInt32(11) == 1,
        ApprovedByUserId = reader.IsDBNull(12) ? null : reader.GetInt32(12),
        ApprovedAt = reader.IsDBNull(13) ? null : ParseDate(reader.GetString(13)),
        BoardId = reader.Int(14) ?? 0,
        ColumnId = reader.Int(15) ?? 0,
        CardOrder = reader.Int(16) ?? 0,
        IsScheduled = (reader.Int(17) ?? 1) == 1,
        UnitId = reader.Int(18),
        SiteId = reader.Int(19),
        FollowUpId = reader.Int(20),
        BoardName = reader.Str(21) ?? string.Empty,
        ColumnName = reader.Str(22) ?? string.Empty,
        ColumnType = BoardRules.ParseType(reader.Str(23)),
        ArchiveAfterDays = reader.Int(24) ?? TaskBoard.DefaultArchiveAfterDays,
        UnitSerialNumber = reader.Str(25),
        UnitModality = reader.Str(26),
        SiteName = reader.Str(27),
        FollowUpName = reader.Str(28),
        FollowUpSeverity = reader.Str(29),
    };

    private static void BindTaskFields(SqliteCommand command, CalendarTask task)
    {
        command.Parameters.AddWithValue("$name", task.Name);
        command.Parameters.AddWithValue("$description", (object?)task.Description ?? DBNull.Value);
        command.Parameters.AddWithValue("$startAt", task.StartAt.ToString(IsoFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$endAt", task.EndAt.ToString(IsoFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$notes", (object?)task.Notes ?? DBNull.Value);
        command.Parameters.AddWithValue("$assignedUserId", task.AssignedUserId);
        command.Parameters.AddWithValue("$isScheduled", task.IsScheduled ? 1 : 0);
        command.Parameters.AddWithValue("$unitId", (object?)task.UnitId ?? DBNull.Value);
        command.Parameters.AddWithValue("$siteId", (object?)task.SiteId ?? DBNull.Value);
        command.Parameters.AddWithValue("$followUpId", (object?)task.FollowUpId ?? DBNull.Value);
    }

    /// <summary>Admins pass NULL, which disables the per-user filter in the SQL.</summary>
    private static object ViewerFilter(User viewer) =>
        viewer.IsAdministrator ? DBNull.Value : (viewer.UserId ?? -1);

    private static DateTime ParseDate(string text) =>
        DateTime.ParseExact(text, IsoFormat, CultureInfo.InvariantCulture);

}

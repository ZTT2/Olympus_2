using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// Data access for dashboard calendar tasks and their image attachments.
/// Dates are stored as ISO-8601 local time text ("yyyy-MM-ddTHH:mm:ss"), which sorts and
/// compares correctly as plain strings in SQLite.
/// </summary>
public static class CalendarTaskRepository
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

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = createTasks;
        command.ExecuteNonQuery();
        command.CommandText = createAttachments;
        command.ExecuteNonQuery();
    }

    /// <summary>Accounts a task can be assigned to: administrators and physicists (client accounts are excluded).</summary>
    public static List<User> GetUsers()
    {
        var users = new List<User>();
        using var connection = Open();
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
    /// other users see only the tasks assigned to them.
    /// </summary>
    public static List<CalendarTask> GetTasksForDay(DateTime day, User viewer)
    {
        var dayStart = day.Date;
        var dayEnd = dayStart.AddDays(1);

        var tasks = new List<CalendarTask>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            {SelectTaskColumns}
            WHERE t.StartAt < $dayEnd
              AND t.EndAt > $dayStart
              AND ($viewerId IS NULL OR t.AssignedUserID = $viewerId)
            ORDER BY t.StartAt
            """;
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
    public static Dictionary<DateTime, int> GetTaskCountsByDay(DateTime firstDay, DateTime lastDay, User viewer)
    {
        var rangeStart = firstDay.Date;
        var rangeEnd = lastDay.Date.AddDays(1);
        var counts = new Dictionary<DateTime, int>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT t.StartAt, t.EndAt
            FROM CalendarTasks t
            WHERE t.StartAt < $rangeEnd
              AND t.EndAt > $rangeStart
              AND ($viewerId IS NULL OR t.AssignedUserID = $viewerId)
            """;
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
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"{SelectTaskColumns} WHERE t.ID = $id";
        command.Parameters.AddWithValue("$id", taskId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadTask(reader) : null;
    }

    public static List<TaskAttachment> GetAttachments(int taskId)
    {
        var attachments = new List<TaskAttachment>();
        using var connection = Open();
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
    /// Completion and approval flags are never touched here; they have their own methods.
    /// Non-admins may only create tasks assigned to themselves; editing is admin-only.
    /// </summary>
    public static int SaveTask(CalendarTask task, IEnumerable<TaskAttachment> addedAttachments,
        IEnumerable<int> removedAttachmentIds, User actor)
    {
        if (!actor.IsAdministrator && (task.Id != 0 || task.AssignedUserId != actor.UserId))
        {
            throw new UnauthorizedAccessException("Only admins can edit tasks or assign them to other users.");
        }

        var actingUserId = actor.UserId ?? 0;
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        AuditFields? before = null;

        if (task.Id == 0)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO CalendarTasks
                    (Name, Description, StartAt, EndAt, Notes, AssignedUserID, CreatedByUserID, CreatedAt)
                VALUES
                    ($name, $description, $startAt, $endAt, $notes, $assignedUserId, $createdBy, $createdAt)
                """;
            BindTaskFields(insert, task);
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
                    Notes = $notes, AssignedUserID = $assignedUserId
                WHERE ID = $id
                """;
            BindTaskFields(update, task);
            update.Parameters.AddWithValue("$id", task.Id);
            update.ExecuteNonQuery();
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
            AuditTrail.Record(transaction, Entity, TaskKey(task.Id), AuditTrail.Changed, "Attachment added", null, attachment.FileName);
        }

        transaction.Commit();
        return task.Id;
    }

    /// <summary>Deletes a task and its attachments. Administrators only.</summary>
    public static void DeleteTask(int taskId, User actor)
    {
        if (!actor.IsAdministrator)
        {
            throw new UnauthorizedAccessException("Only admins can delete tasks.");
        }

        using var connection = Open();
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
    private readonly record struct AuditFields(string? Name, string? Description, string? StartAt, string? EndAt, string? Notes, string? AssignedTo);

    private static AuditFields ReadAuditFields(SqliteTransaction transaction, int taskId) =>
        Db.Query(transaction, """
                              SELECT t.Name, t.Description, t.StartAt, t.EndAt, t.Notes, u.Username
                              FROM CalendarTasks t LEFT JOIN Users u ON u.ID = t.AssignedUserID WHERE t.ID = $id
                              """,
            r => new AuditFields(r.Str(0), r.Str(1), r.Str(2), r.Str(3), r.Str(4), r.Str(5)), ("$id", taskId)) is [var row, ..]
            ? row
            : default;

    /// <summary>
    /// Marks a task complete. Only the assigned user can do this; the check lives in the WHERE clause.
    /// Returns true if the task was deleted as a result (it was already approved).
    /// </summary>
    public static bool MarkComplete(int taskId, int assignedUserId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE CalendarTasks
            SET IsCompleted = 1, CompletedAt = $now
            WHERE ID = $id AND AssignedUserID = $userId AND IsCompleted = 0
            """;
        command.Parameters.AddWithValue("$now", DateTime.Now.ToString(IsoFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$id", taskId);
        command.Parameters.AddWithValue("$userId", assignedUserId);
        var completed = command.ExecuteNonQuery() > 0;
        if (completed)
            AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Completed", "No", "Yes");

        var deleted = DeleteIfFinished(connection, transaction, taskId);
        transaction.Commit();
        return deleted;
    }

    /// <summary>
    /// Records an admin's sign-off. Only completed, unapproved tasks can be approved.
    /// Returns true if the task was deleted as a result (it was already complete).
    /// </summary>
    public static bool Approve(int taskId, int adminUserId)
    {
        using var connection = Open();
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
        command.Parameters.AddWithValue("$adminId", adminUserId);
        var approved = command.ExecuteNonQuery() > 0;
        if (approved)
            AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Changed, "Approved", "No", "Yes");

        var deleted = DeleteIfFinished(connection, transaction, taskId);
        transaction.Commit();
        return deleted;
    }

    /// <summary>
    /// The lifecycle rule: a task (and its attachments) is removed once it is both
    /// completed by the assigned user and approved by an admin. Called after either step.
    /// </summary>
    private static bool DeleteIfFinished(SqliteConnection connection, SqliteTransaction transaction, int taskId)
    {
        using (var check = connection.CreateCommand())
        {
            check.Transaction = transaction;
            check.CommandText = "SELECT IsCompleted, IsApproved FROM CalendarTasks WHERE ID = $id";
            check.Parameters.AddWithValue("$id", taskId);
            using var reader = check.ExecuteReader();
            if (!reader.Read() || reader.GetInt32(0) != 1 || reader.GetInt32(1) != 1)
            {
                return false;
            }
        }

        var finished = ReadAuditFields(transaction, taskId);
        using (var deleteAttachments = connection.CreateCommand())
        {
            deleteAttachments.Transaction = transaction;
            deleteAttachments.CommandText = "DELETE FROM CalendarTaskAttachments WHERE TaskID = $id";
            deleteAttachments.Parameters.AddWithValue("$id", taskId);
            deleteAttachments.ExecuteNonQuery();
        }

        using var deleteTask = connection.CreateCommand();
        deleteTask.Transaction = transaction;
        deleteTask.CommandText = "DELETE FROM CalendarTasks WHERE ID = $id";
        deleteTask.Parameters.AddWithValue("$id", taskId);
        deleteTask.ExecuteNonQuery();
        AuditTrail.Record(transaction, Entity, TaskKey(taskId), AuditTrail.Deleted, "Task",
            $"{finished.Name}, assigned to {finished.AssignedTo} (completed and approved)", null);
        return true;
    }

    private const string SelectTaskColumns = """
        SELECT t.ID, t.Name, t.Description, t.StartAt, t.EndAt, t.Notes,
               t.AssignedUserID, COALESCE(u.FirstName || ' ' || u.LastName, u.Username, ''),
               t.CreatedByUserID, t.IsCompleted, t.CompletedAt,
               t.IsApproved, t.ApprovedByUserID, t.ApprovedAt
        FROM CalendarTasks t
        LEFT JOIN Users u ON u.ID = t.AssignedUserID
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
    };

    private static void BindTaskFields(SqliteCommand command, CalendarTask task)
    {
        command.Parameters.AddWithValue("$name", task.Name);
        command.Parameters.AddWithValue("$description", (object?)task.Description ?? DBNull.Value);
        command.Parameters.AddWithValue("$startAt", task.StartAt.ToString(IsoFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$endAt", task.EndAt.ToString(IsoFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$notes", (object?)task.Notes ?? DBNull.Value);
        command.Parameters.AddWithValue("$assignedUserId", task.AssignedUserId);
    }

    /// <summary>Admins pass NULL, which disables the per-user filter in the SQL.</summary>
    private static object ViewerFilter(User viewer) =>
        viewer.IsAdministrator ? DBNull.Value : (viewer.UserId ?? -1);

    private static DateTime ParseDate(string text) =>
        DateTime.ParseExact(text, IsoFormat, CultureInfo.InvariantCulture);

    private static SqliteConnection Open()
    {
        var connection = new SqliteConnection($"DataSource={GlobalConfig.currentDBPath}");
        connection.Open();
        return connection;
    }
}

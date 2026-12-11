using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Boards;

/// <summary>
/// Owns the task board tables (<c>TaskBoards</c>, <c>TaskBoardColumns</c>): the default board every database starts
/// with, and the administrator-only changes to boards and their columns. The tasks themselves belong to
/// <see cref="CalendarTaskRepository"/>.
/// </summary>
public static class TaskBoardManager
{
    /// <summary>The audit trail's name for a task board.</summary>
    public const string Entity = "TaskBoard";

    /// <summary>The key of the default board's deterministic Uid; its seeded columns use "default:" plus their seed key.</summary>
    public const string DefaultBoardKey = "default";

    public const string AdministratorRefusal = "Only an administrator can change boards and their columns.";

    private const string IsoFormat = "s";

    /// <summary>
    /// Creates the board tables, seeds the default board and puts every task that has no column yet on it. Runs at
    /// every start-up after <see cref="CalendarTaskRepository.EnsureTables"/> and before the sync schema. Idempotent.
    /// </summary>
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TaskBoards (
                                   ID                INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Name              TEXT NOT NULL,
                                   SortOrder         INTEGER NOT NULL DEFAULT 0,
                                   ArchiveAfterDays  INTEGER NOT NULL DEFAULT 14,
                                   IsClosed          INTEGER NOT NULL DEFAULT 0,
                                   IsDefault         INTEGER NOT NULL DEFAULT 0,
                                   CreatedByUserID   INTEGER,
                                   CreatedAt         TEXT NOT NULL);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TaskBoardColumns (
                                   ID          INTEGER PRIMARY KEY AUTOINCREMENT,
                                   BoardID     INTEGER NOT NULL,
                                   Name        TEXT NOT NULL,
                                   ColumnType  TEXT NOT NULL,
                                   SortOrder   INTEGER NOT NULL DEFAULT 0,
                                   TaskLimit   INTEGER,
                                   SeedKey     TEXT);
                               """);
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_TaskBoardColumns_Board ON TaskBoardColumns(BoardID)");
        // A board's task labels (BRD.10, NULL = the starter labels) and a column's age limit in days (BRD.08).
        Db.EnsureColumns(connection, "TaskBoards", ("Labels", "TEXT"));
        Db.EnsureColumns(connection, "TaskBoardColumns", ("AgeLimitDays", "INTEGER"));

        using var transaction = Db.BeginWrite(connection);
        SeedDefaultBoard(transaction);
        if (Db.TableExists(connection, "CalendarTasks") && Db.HasColumn(connection, "CalendarTasks", "ColumnID"))
        {
            Db.Execute(transaction, "CREATE INDEX IF NOT EXISTS IX_CalendarTasks_Column ON CalendarTasks(ColumnID)");
            PlaceUnplacedTasks(transaction);
        }

        transaction.Commit();
    }

    /// <summary>The Uid every installation computes for the default board.</summary>
    public static string DefaultBoardUid() => SyncStore.Seeded("TaskBoards", DefaultBoardKey);

    /// <summary>The Uid every installation computes for a seeded column of the default board.</summary>
    public static string SeededColumnUid(string seedKey) => SyncStore.Seeded("TaskBoardColumns", $"{DefaultBoardKey}:{seedKey}");

    private static readonly (string SeedKey, string Name, BoardColumnType Type)[] SeededColumns =
    {
        ("todo", "To do", BoardColumnType.ToDo),
        ("inprogress", "In progress", BoardColumnType.InProgress),
        ("done", "Done", BoardColumnType.Done),
    };

    private static void SeedDefaultBoard(SqliteTransaction transaction)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TaskBoards WHERE IsDefault = 1") > 0) return;
        // A joining database gets the server's default board (same Uid) with its first pull; a seed made here first would
        // be pushed before that pull and win over the server's board, renamed or not (D166).
        if (SyncStore.IsJoinPending(transaction)) return;

        var connection = transaction.Connection!;
        var now = DateTime.Now.ToString(IsoFormat, CultureInfo.InvariantCulture);
        // The Uid column comes from the sync schema, which runs after this on a first start and backfills the
        // computed Uids (SyncStore.BackfillDeterministic). When the column is already there, write them here.
        if (Db.HasColumn(connection, "TaskBoards", SyncSchemaUid))
            Db.Execute(transaction, "INSERT INTO TaskBoards (Name, SortOrder, ArchiveAfterDays, IsDefault, CreatedAt, Uid) VALUES ($n, 0, $d, 1, $at, $uid)",
                ("$n", TaskBoard.DefaultName), ("$d", TaskBoard.DefaultArchiveAfterDays), ("$at", now), ("$uid", DefaultBoardUid()));
        else
            Db.Execute(transaction, "INSERT INTO TaskBoards (Name, SortOrder, ArchiveAfterDays, IsDefault, CreatedAt) VALUES ($n, 0, $d, 1, $at)",
                ("$n", TaskBoard.DefaultName), ("$d", TaskBoard.DefaultArchiveAfterDays), ("$at", now));
        var boardId = Db.ScalarLong(transaction, "SELECT ID FROM TaskBoards WHERE IsDefault = 1 ORDER BY ID LIMIT 1");

        var columnsHaveUid = Db.HasColumn(connection, "TaskBoardColumns", SyncSchemaUid);
        for (var i = 0; i < SeededColumns.Length; i++)
        {
            var (seedKey, name, type) = SeededColumns[i];
            if (columnsHaveUid)
                Db.Execute(transaction, "INSERT INTO TaskBoardColumns (BoardID, Name, ColumnType, SortOrder, SeedKey, Uid) VALUES ($b, $n, $t, $o, $k, $uid)",
                    ("$b", boardId), ("$n", name), ("$t", BoardRules.TypeKey(type)), ("$o", i), ("$k", seedKey), ("$uid", SeededColumnUid(seedKey)));
            else
                Db.Execute(transaction, "INSERT INTO TaskBoardColumns (BoardID, Name, ColumnType, SortOrder, SeedKey) VALUES ($b, $n, $t, $o, $k)",
                    ("$b", boardId), ("$n", name), ("$t", BoardRules.TypeKey(type)), ("$o", i), ("$k", seedKey));
        }
    }

    private const string SyncSchemaUid = "Uid";

    /// <summary>
    /// Tasks with no column (made before boards existed, or by an older version on another laptop) go on the default
    /// board: completed ones in its first Done column, the rest in its first To do column.
    /// </summary>
    private static void PlaceUnplacedTasks(SqliteTransaction transaction)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM CalendarTasks WHERE ColumnID IS NULL") == 0) return;
        var board = ReadBoards(transaction, "WHERE b.IsDefault = 1").FirstOrDefault();
        if (board is null) return;
        var toDo = board.FirstOf(BoardColumnType.ToDo) ?? board.Columns.FirstOrDefault();
        var done = board.FirstOf(BoardColumnType.Done) ?? toDo;
        if (toDo is null || done is null) return;
        Db.Execute(transaction, """
                                UPDATE CalendarTasks
                                SET BoardID = $board, ColumnID = CASE WHEN IsCompleted = 1 THEN $done ELSE $todo END, CardOrder = ID
                                WHERE ColumnID IS NULL
                                """, ("$board", board.Id), ("$done", done.Id), ("$todo", toDo.Id));
    }

    // ------------------------------------------------------------------ reading

    /// <summary>The boards in display order, each with its columns. Closed boards only when asked for.</summary>
    public static List<TaskBoard> GetBoards(bool includeClosed = false)
    {
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        return ReadBoards(transaction, includeClosed ? "" : "WHERE b.IsClosed = 0");
    }

    public static TaskBoard? GetBoard(int boardId)
    {
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        return ReadBoards(transaction, "WHERE b.ID = $id", ("$id", boardId)).FirstOrDefault();
    }

    /// <summary>The board every database starts with; it takes tasks that are added without a board.</summary>
    public static TaskBoard? GetDefaultBoard()
    {
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        return ReadBoards(transaction, "WHERE b.IsDefault = 1").FirstOrDefault();
    }

    private static List<TaskBoard> ReadBoards(SqliteTransaction transaction, string where, params (string Name, object? Value)[] parameters)
    {
        var boards = Db.Query(transaction, $"""
                                            SELECT b.ID, b.Name, b.SortOrder, b.ArchiveAfterDays, b.IsClosed, b.IsDefault, b.Labels
                                            FROM TaskBoards b {where}
                                            ORDER BY b.IsDefault DESC, b.SortOrder, b.ID
                                            """,
            r => new TaskBoard
            {
                Id = r.GetInt32(0), Name = r.GetString(1), SortOrder = r.Int(2) ?? 0,
                ArchiveAfterDays = r.Int(3) ?? TaskBoard.DefaultArchiveAfterDays, IsClosed = r.Bool(4) ?? false, IsDefault = r.Bool(5) ?? false,
                Labels = r.Str(6)
            }, parameters);
        if (boards.Count == 0) return boards;

        var byId = boards.ToDictionary(b => b.Id);
        foreach (var column in Db.Query(transaction, "SELECT ID, BoardID, Name, ColumnType, SortOrder, TaskLimit, AgeLimitDays FROM TaskBoardColumns ORDER BY SortOrder, ID",
                     r => new TaskBoardColumn
                     {
                         Id = r.GetInt32(0), BoardId = r.GetInt32(1), Name = r.GetString(2), Type = BoardRules.ParseType(r.Str(3)),
                         SortOrder = r.Int(4) ?? 0, TaskLimit = r.Int(5), AgeLimitDays = r.Int(6)
                     }))
            if (byId.TryGetValue(column.BoardId, out var board)) board.Columns.Add(column);
        return boards;
    }

    // ------------------------------------------------------------------ writing (administrators only)

    /// <summary>
    /// Adds a board or saves its name, archive period and columns in one transaction. The list in
    /// <see cref="TaskBoard.Columns"/> is the whole set, in display order: a column missing from it is removed, which
    /// is refused while it still holds tasks. A column that holds tasks cannot change between Done and another type,
    /// because that would complete or re-open its tasks behind the user's back.
    /// </summary>
    public static int SaveBoard(TaskBoard board, User actor)
    {
        if (!actor.IsAdministrator) throw new UnauthorizedAccessException(AdministratorRefusal);
        if (BoardRules.ValidateBoard(board.Name, board.ArchiveAfterDays) is { } boardProblem) throw new ArgumentException(boardProblem);
        if (BoardRules.ValidateColumns(board.Columns) is { } columnProblem) throw new ArgumentException(columnProblem);

        var name = board.Name.Trim();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        // The ids and sort orders written onto the caller's objects below are put back if the save does not commit, so a
        // dialog that stays open and saves again starts from the same state as the first attempt.
        var boardIdBefore = board.Id;
        var columnsBefore = board.Columns.Select(c => (Column: c, c.Id, c.BoardId, c.SortOrder)).ToList();
        var committed = false;
        try
        {
            // A closed board's name is free again; opening that board again is refused while another board has taken it.
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TaskBoards WHERE Name = $n COLLATE NOCASE AND ID <> $id AND IsClosed = 0", ("$n", name), ("$id", board.Id)) > 0)
                throw new ArgumentException($"There is already a board named \"{name}\".");

            if (board.Id == 0)
            {
                var order = Db.ScalarLong(transaction, "SELECT COALESCE(MAX(SortOrder), 0) + 1 FROM TaskBoards");
                board.Id = (int)Db.Insert(transaction, "INSERT INTO TaskBoards (Name, SortOrder, ArchiveAfterDays, IsClosed, IsDefault, CreatedByUserID, CreatedAt, Labels) VALUES ($n, $o, $d, 0, 0, $by, $at, $labels)",
                    ("$labels", board.Labels), ("$n", name), ("$o", order), ("$d", board.ArchiveAfterDays), ("$by", actor.UserId),
                    ("$at", DateTime.Now.ToString(IsoFormat, CultureInfo.InvariantCulture)));
                AuditTrail.Record(transaction, Entity, Key(board.Id), AuditTrail.Created, null, null, name);
            }
            else
            {
                var before = Db.Query(transaction, "SELECT Name, ArchiveAfterDays, Labels FROM TaskBoards WHERE ID = $id",
                    r => (Name: r.Str(0), Days: r.Int(1), Labels: r.Str(2)), ("$id", board.Id));
                if (before.Count == 0) throw new InvalidOperationException("That board no longer exists.");
                Db.Execute(transaction, "UPDATE TaskBoards SET Name = $n, ArchiveAfterDays = $d, Labels = $labels WHERE ID = $id",
                    ("$labels", board.Labels), ("$n", name), ("$d", board.ArchiveAfterDays), ("$id", board.Id));
                AuditTrail.RecordChanges(transaction, Entity, Key(board.Id), new (string, string?, string?)[]
                {
                    ("Name", before[0].Name, name),
                    ("ArchiveAfterDays", Text(before[0].Days), Text(board.ArchiveAfterDays)),
                    ("Labels", before[0].Labels, board.Labels),
                });
            }

            SaveColumns(transaction, board, name);
            transaction.Commit();
            committed = true;
            return board.Id;
        }
        finally
        {
            if (!committed)
            {
                board.Id = boardIdBefore;
                foreach (var (column, id, boardId, sortOrder) in columnsBefore) { column.Id = id; column.BoardId = boardId; column.SortOrder = sortOrder; }
            }
        }
    }

    private static void SaveColumns(SqliteTransaction transaction, TaskBoard board, string boardName)
    {
        var stored = Db.Query(transaction, "SELECT ID, Name, ColumnType, TaskLimit, AgeLimitDays FROM TaskBoardColumns WHERE BoardID = $b",
            r => (Id: r.GetInt32(0), Name: r.GetString(1), Type: BoardRules.ParseType(r.Str(2)), Limit: r.Int(3), Age: r.Int(4)), ("$b", board.Id));
        var storedById = stored.ToDictionary(c => c.Id);
        var kept = board.Columns.Where(c => c.Id != 0).Select(c => c.Id).ToHashSet();

        foreach (var removed in stored.Where(c => !kept.Contains(c.Id)))
        {
            var tasks = TaskCount(transaction, removed.Id);
            if (tasks > 0)
                throw new InvalidOperationException(
                    $"\"{removed.Name}\" still holds {tasks.Plural("task")}. Move {(tasks == 1 ? "it" : "them")} to another column first, then remove the column.");
            BoardAutomation.ForgetColumn(transaction, removed.Id);
            Db.Execute(transaction, "DELETE FROM TaskBoardColumns WHERE ID = $id", ("$id", removed.Id));
            AuditTrail.Record(transaction, Entity, Key(board.Id), AuditTrail.Changed, "Column removed", removed.Name, null);
        }

        for (var i = 0; i < board.Columns.Count; i++)
        {
            var column = board.Columns[i];
            var columnName = column.Name.Trim();
            column.BoardId = board.Id;
            column.SortOrder = i;
            if (column.Id == 0)
            {
                column.Id = (int)Db.Insert(transaction, "INSERT INTO TaskBoardColumns (BoardID, Name, ColumnType, SortOrder, TaskLimit, AgeLimitDays) VALUES ($b, $n, $t, $o, $l, $age)",
                    ("$b", board.Id), ("$n", columnName), ("$t", BoardRules.TypeKey(column.Type)), ("$o", i), ("$l", column.TaskLimit), ("$age", column.AgeLimitDays));
                AuditTrail.Record(transaction, Entity, Key(board.Id), AuditTrail.Changed, "Column added", null, columnName);
                continue;
            }

            if (!storedById.TryGetValue(column.Id, out var was))
                throw new InvalidOperationException($"The column \"{columnName}\" does not belong to the board \"{boardName}\".");
            var doneChanged = (was.Type == BoardColumnType.Done) != (column.Type == BoardColumnType.Done);
            if (doneChanged && TaskCount(transaction, column.Id) > 0)
                throw new InvalidOperationException(
                    $"\"{was.Name}\" holds tasks, so it can't change between Done and another type. Move its tasks out first.");
            Db.Execute(transaction, "UPDATE TaskBoardColumns SET Name = $n, ColumnType = $t, SortOrder = $o, TaskLimit = $l, AgeLimitDays = $age WHERE ID = $id",
                ("$n", columnName), ("$t", BoardRules.TypeKey(column.Type)), ("$o", i), ("$l", column.TaskLimit), ("$age", column.AgeLimitDays), ("$id", column.Id));
            AuditTrail.RecordChanges(transaction, Entity, Key(board.Id), new (string, string?, string?)[]
            {
                ($"Column \"{was.Name}\" name", was.Name, columnName),
                ($"Column \"{was.Name}\" type", BoardRules.TypeText(was.Type), BoardRules.TypeText(column.Type)),
                ($"Column \"{was.Name}\" task limit", Text(was.Limit), Text(column.TaskLimit)),
                ($"Column \"{was.Name}\" age limit", Text(was.Age), Text(column.AgeLimitDays)),
            });
        }
    }

    /// <summary>
    /// Closes a board (hides it from the Boards page) or opens it again. The default board cannot be closed, and a
    /// board is not closed while it holds a task that is not finished (completed and approved): on a hidden board
    /// nobody could finish it. A board opens again only while no other open board has its name.
    /// </summary>
    public static void SetClosed(int boardId, bool closed, User actor)
    {
        if (!actor.IsAdministrator) throw new UnauthorizedAccessException(AdministratorRefusal);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var rows = Db.Query(transaction, "SELECT Name, IsDefault, IsClosed FROM TaskBoards WHERE ID = $id",
            r => (Name: r.GetString(0), IsDefault: r.Bool(1) ?? false, IsClosed: r.Bool(2) ?? false), ("$id", boardId));
        if (rows.Count == 0) throw new InvalidOperationException("That board no longer exists.");
        var board = rows[0];
        if (board.IsClosed == closed) return;
        if (closed)
        {
            if (board.IsDefault) throw new InvalidOperationException($"\"{board.Name}\" is the board new tasks go to, so it can't be closed.");
            var open = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM CalendarTasks WHERE BoardID = $id AND NOT (IsCompleted = 1 AND IsApproved = 1)", ("$id", boardId));
            if (open > 0)
                throw new InvalidOperationException(
                    $"\"{board.Name}\" still has {open.Plural("task that is", "tasks that are")} open or not approved yet. Finish and approve {(open == 1 ? "it" : "them")}, or move {(open == 1 ? "it" : "them")} to another board, then close the board.");
        }
        else if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TaskBoards WHERE Name = $n COLLATE NOCASE AND ID <> $id AND IsClosed = 0",
                     ("$n", board.Name), ("$id", boardId)) > 0)
        {
            throw new InvalidOperationException($"Another board is now named \"{board.Name}\". Rename that board first, then open this one again.");
        }

        Db.Execute(transaction, "UPDATE TaskBoards SET IsClosed = $c WHERE ID = $id", ("$c", closed ? 1 : 0), ("$id", boardId));
        AuditTrail.Record(transaction, Entity, Key(boardId), AuditTrail.Changed, "Closed", closed ? "No" : "Yes", closed ? "Yes" : "No");
        transaction.Commit();
    }

    private static long TaskCount(SqliteTransaction transaction, int columnId) =>
        Db.ScalarLong(transaction, "SELECT COUNT(*) FROM CalendarTasks WHERE ColumnID = $id", ("$id", columnId));

    private static string Key(int boardId) => boardId.ToString(CultureInfo.InvariantCulture);

    private static string? Text(int? value) => value?.ToString(CultureInfo.InvariantCulture);
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Boards;

namespace Olympus_2.Models;

/// <summary>
/// Task kinds (BRD-02): a visit's units (<c>CalendarTaskUnits</c>, a synced child of the task) and how many of them have
/// been tested since the visit's day, read from the units' test sessions.
/// </summary>
public static partial class CalendarTaskRepository
{
    /// <summary>Replaces a visit's units in the save's transaction.</summary>
    private static void WriteVisitUnits(SqliteTransaction transaction, int taskId, IEnumerable<int> unitIds)
    {
        Db.Execute(transaction, "DELETE FROM CalendarTaskUnits WHERE TaskID = $id", ("$id", taskId));
        foreach (var unitId in unitIds.Distinct())
            Db.Execute(transaction, "INSERT INTO CalendarTaskUnits (TaskID, UnitID) VALUES ($t, $u)", ("$t", taskId), ("$u", unitId));
    }

    /// <summary>
    /// Reads the units of every visit among <paramref name="tasks"/> into <see cref="CalendarTask.VisitUnitIds"/>, and how many of
    /// them have a test (not a draft) dated on or after the visit's day (an undated visit: since it was created) into
    /// <see cref="CalendarTask.VisitUnitsTested"/>. Other kinds are left alone. One query for all of them. Every planned task also
    /// gets the site's newest visit answer (<see cref="CalendarTask.SiteAnswer"/>, BRD.17).
    /// </summary>
    public static void FillVisitUnits(IReadOnlyList<CalendarTask> tasks)
    {
        var answers = VisitAnswers.Latest(tasks.Where(t => t.Id != 0 && t.IsScheduled).Select(t => t.Id));
        foreach (var task in tasks) task.SiteAnswer = answers.GetValueOrDefault(task.Id);
        var visits = tasks.Where(t => t.Kind == TaskKind.Visit && t.Id != 0).ToList();
        if (visits.Count == 0) return;
        var ids = string.Join(",", visits.Select(t => t.Id.ToString(CultureInfo.InvariantCulture)));
        var rows = Db.Query($"""
                             SELECT tu.TaskID, tu.UnitID,
                                    EXISTS (SELECT 1 FROM TestSessions s
                                            WHERE s.UnitID = tu.UnitID AND COALESCE(s.Status, '') NOT IN ('Draft', 'Imported')
                                              AND substr(s.TestDate, 1, 10) >= substr(CASE WHEN t.IsScheduled = 1 THEN t.StartAt ELSE t.CreatedAt END, 1, 10))
                             FROM CalendarTaskUnits tu
                             JOIN CalendarTasks t ON t.ID = tu.TaskID
                             WHERE tu.TaskID IN ({ids})
                             ORDER BY tu.TaskID, tu.UnitID
                             """, r => (Task: r.Int(0) ?? 0, Unit: r.Int(1) ?? 0, Tested: (r.Int(2) ?? 0) == 1));
        var byTask = rows.ToLookup(r => r.Task);
        foreach (var visit in visits)
        {
            visit.VisitUnitIds = byTask[visit.Id].Select(r => r.Unit).ToList();
            visit.VisitUnitsTested = byTask[visit.Id].Count(r => r.Tested);
        }
    }

    /// <summary>
    /// The open tasks with no date on open boards that <paramref name="viewer"/> may see (every one for an administrator, else their
    /// own), oldest first: the Needs planning tray's Undated group (BRD-03).
    /// </summary>
    public static List<CalendarTask> GetUndatedTasks(User viewer) =>
        QueryTasks($"WHERE {InUseSql} AND t.IsScheduled = 0 AND t.IsCompleted = 0 AND COALESCE(b.IsClosed, 0) = 0 AND ($viewerId IS NULL OR t.AssignedUserID = $viewerId) " +
                   // A task waiting on another that is not completed (BRD.13) is not ready to plan yet.
                   "AND NOT (t.WaitingOnTaskID IS NOT NULL AND COALESCE(wt.IsCompleted, 1) = 0) ORDER BY t.ID",
            ("$viewerId", ViewerFilter(viewer)));

    /// <summary>
    /// The Boards tab counts (BRD-01): open tasks on board <paramref name="boardId"/>, open tasks of <paramref name="userId"/> on open
    /// boards, and the archived tasks.
    /// </summary>
    public static (int Board, int Mine, int Archived) CountForTabs(int? boardId, int userId, DateTime now)
    {
        using var connection = Db.Open();
        int Count(string sql, params (string Name, object? Value)[] parameters) =>
            (int)Db.Query(connection, sql, r => r.GetInt64(0), parameters).FirstOrDefault();
        return (
            boardId is null ? 0 : Count($"SELECT COUNT(*) FROM CalendarTasks t WHERE t.BoardID = $b AND t.IsCompleted = 0 AND {InUseSql}", ("$b", boardId)),
            Count($"SELECT COUNT(*) FROM CalendarTasks t LEFT JOIN TaskBoards b ON b.ID = t.BoardID WHERE t.AssignedUserID = $u AND t.IsCompleted = 0 AND {InUseSql} AND COALESCE(b.IsClosed, 0) = 0",
                ("$u", userId)),
            Count($"SELECT COUNT(*) FROM CalendarTasks t LEFT JOIN TaskBoards b ON b.ID = t.BoardID WHERE {ArchivedSql}", ("$now", Iso(now))));
    }

    /// <summary>One visit's units (empty for none).</summary>
    public static List<int> GetVisitUnits(int taskId) =>
        Db.Query("SELECT UnitID FROM CalendarTaskUnits WHERE TaskID = $id ORDER BY UnitID", r => r.Int(0) ?? 0, ("$id", taskId));
}

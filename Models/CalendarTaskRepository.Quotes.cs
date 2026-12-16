using Microsoft.Data.Sqlite;

namespace Olympus_2.Models;

/// <summary>Planned work that comes from an accepted quote (Q92).</summary>
public static partial class CalendarTaskRepository
{
    /// <summary>
    /// Adds a task without a date under a Uid that the caller worked out, so the same work planned on two computers is one task. The caller checks
    /// the Uid and the account, and commits.
    /// </summary>
    internal static void AddPlannedWork(SqliteTransaction transaction, CalendarTask task, string uid, string note, int actingUserId) => InsertTaskRow(transaction, task, actingUserId, note, uid);
}

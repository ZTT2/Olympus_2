using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>A visit or task moved on this computer that is not where the move put it, with where it is now.</summary>
public sealed record LostMove(string ConflictUid, string Name, bool IsVisit, DateTime StartAt, string Person);

/// <summary>
/// The moves that lost (Reschedule Day, Q15): a task moved here to another day or person, and changed later on another computer, so the
/// sync service kept the other version. Read from the account's sync conflicts; the audit trail says that the move was made here, and not
/// only that the two versions differ. An entry goes when the conflict is settled or the task is where the move wanted it.
/// </summary>
public static class LostMoves
{
    public static IReadOnlyList<LostMove> For(User? user)
    {
        if (user is null || !ClientAccess.CanEdit(user)) return [];
        var conflicts = SyncConflictList.For(GlobalConfig.ConnectionString, user.Username, user.IsAdministrator)
            .Where(c => c is { TableName: "CalendarTasks", LocalPayload: not null, ServerPayload: not null }).ToList();
        if (conflicts.Count == 0) return [];
        using var connection = Db.Open();
        return conflicts.Select(c => Read(connection, c)).OfType<LostMove>().GroupBy(m => (m.Name, m.StartAt)).Select(g => g.First()).ToList();
    }

    private static LostMove? Read(SqliteConnection connection, SyncConflictEntry conflict)
    {
        if (SyncConflictList.RowOf(conflict.LocalPayload) is not { } wanted) return null;
        var start = Date(wanted["StartAt"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var text) ? text : null);
        var person = SyncPayload.LinkUid(wanted, "AssignedUserID");
        var now = Db.Query(connection, """
                                       SELECT t.ID, t.Name, t.Kind, t.StartAt, u.Uid, u.FirstName, u.LastName, u.Username
                                       FROM CalendarTasks t LEFT JOIN Users u ON u.ID = t.AssignedUserID
                                       WHERE t.Uid = $u AND t.IsScheduled = 1 AND t.IsCompleted = 0
                                       """,
            r => (Id: r.GetInt32(0), Name: r.Str(1), Kind: r.Str(2), Start: r.Date(3), UserUid: r.Str(4), Person: ClientWrites.DisplayName(r.Str(5), r.Str(6), r.Str(7))),
            ("$u", conflict.RowUid)).FirstOrDefault();
        if (now.Id == 0 || now.Start is not { } at) return null;
        var day = start is { } s && s != at && MovedHere(connection, now.Id, "StartAt", v => Date(v) == s);
        var who = person is not null && person != now.UserUid && Db.Query(connection, "SELECT Username FROM Users WHERE Uid = $u", r => r.Str(0), ("$u", person)).FirstOrDefault()
            is { } login && MovedHere(connection, now.Id, "AssignedTo", v => string.Equals(v, login, StringComparison.OrdinalIgnoreCase));
        return day || who ? new LostMove(conflict.Uid, now.Name.TextOr("Task"), Models.Boards.TaskKinds.Parse(now.Kind) == Models.Boards.TaskKind.Visit, at, now.Person) : null;
    }

    /// <summary>The audit trail of this computer has the move: the field was changed here to the value that lost.</summary>
    private static bool MovedHere(SqliteConnection connection, int taskId, string field, Func<string?, bool> isWanted) =>
        Db.Query(connection, "SELECT NewValue FROM AuditLog WHERE Entity = $e AND EntityID = $id AND Field = $f", r => r.Str(0),
            ("$e", CalendarTaskRepository.Entity), ("$id", taskId.ToString(CultureInfo.InvariantCulture)), ("$f", field)).Any(isWanted);

    private static DateTime? Date(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : null;
}

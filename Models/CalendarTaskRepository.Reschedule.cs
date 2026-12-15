using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Boards;

namespace Olympus_2.Models;

/// <summary>A task's place in the calendar: who has it and when.</summary>
public sealed record TaskPlace(int TaskId, int UserId, DateTime StartAt, DateTime EndAt);

// Reschedule Day (Q15): several tasks move together, to another day, another person, or both.
public static partial class CalendarTaskRepository
{
    public const string ChangedSince = "One of these tasks changed since the preview. Open Reschedule Day again.";

    /// <summary>
    /// Moves each task from its first place to its second in one transaction: all of them or none. Refused when a task is no longer at its
    /// first place, is completed, or is not the account's to change. A physicist may give away only their own tasks; an administrator may move
    /// anyone's. Undo is the same call with the places swapped, which is why <paramref name="undo"/> lets the person who gave a day away
    /// take it back. <paramref name="also"/> runs in the same transaction, after the moves (the colleague's notice).
    /// </summary>
    public static void MovePlaces(IReadOnlyList<(TaskPlace From, TaskPlace To)> moves, User actor, bool undo = false,
        Action<Microsoft.Data.Sqlite.SqliteTransaction>? also = null)
    {
        if (!ClientAccess.CanEdit(actor)) throw new UnauthorizedAccessException(BoardRules.ClientRefusal);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var (from, to) in moves)
        {
            if (from.TaskId != to.TaskId) throw new ArgumentException("A move is about one task.", nameof(moves));
            if (to.EndAt <= to.StartAt) throw new ArgumentException("A task must end after it starts.", nameof(moves));
            if (!actor.IsAdministrator && actor.UserId != (undo ? to.UserId : from.UserId)) throw new UnauthorizedAccessException(OthersTasksRefusal);
            if (Db.ScalarLong(transaction, """
                                           SELECT COUNT(*) FROM CalendarTasks
                                           WHERE ID = $id AND AssignedUserID = $user AND StartAt = $s AND EndAt = $e AND IsScheduled = 1 AND IsCompleted = 0
                                           """, ("$id", from.TaskId), ("$user", from.UserId), ("$s", Iso(from.StartAt)), ("$e", Iso(from.EndAt))) == 0)
                throw new InvalidOperationException(ChangedSince);
            if (to.UserId != from.UserId && Db.ScalarLong(transaction,
                    "SELECT COUNT(*) FROM Users WHERE ID = $id AND (AccessLevel IS NULL OR AccessLevel < $client) AND SuspendedDate IS NULL",
                    ("$id", to.UserId), ("$client", AccessLevels.Client)) == 0)
                throw new InvalidOperationException("Choose a colleague with a staff account.");
            if (!undo) RefuseWhileWaiting(transaction, from.TaskId);

            var was = ReadAuditFields(transaction, from.TaskId);
            Db.Execute(transaction, "UPDATE CalendarTasks SET AssignedUserID = $user, StartAt = $s, EndAt = $e WHERE ID = $id",
                ("$user", to.UserId), ("$s", Iso(to.StartAt)), ("$e", Iso(to.EndAt)), ("$id", from.TaskId));
            var now = ReadAuditFields(transaction, from.TaskId);
            AuditTrail.RecordChanges(transaction, Entity, TaskKey(from.TaskId), new (string, string?, string?)[]
            {
                ("AssignedTo", was.AssignedTo, now.AssignedTo), ("StartAt", was.StartAt, now.StartAt), ("EndAt", was.EndAt, now.EndAt),
            });
        }

        also?.Invoke(transaction);
        transaction.Commit();
    }

    /// <summary>The open scheduled tasks of one person that touch a day, for Reschedule Day's preview and clashes.</summary>
    public static List<CalendarTask> OpenTasksOn(int userId, DateTime day)
    {
        var tasks = QueryTasks("WHERE t.AssignedUserID = $user AND t.IsScheduled = 1 AND t.IsCompleted = 0 AND t.StartAt < $next AND t.EndAt > $day ORDER BY t.StartAt, t.ID",
            ("$user", userId), ("$day", Iso(day.Date)), ("$next", Iso(day.Date.AddDays(1))));
        FillVisitUnits(tasks);
        return tasks;
    }
}

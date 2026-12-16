using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// A site's visit answer to a planned visit (BRD.17): Confirmed, or Asked to move with preferred days and a note. Written by a
/// client account on the Client Dashboard; staff see the newest one on the Boards card and in Messages.
/// </summary>
public sealed record VisitAnswer(int Id, int TaskId, string Answer, DateTime? PreferredFrom, DateTime? PreferredTo, string? Note,
    int? AnsweredByUserId, string? AnsweredByName, DateTime AnsweredDate)
{
    public bool IsConfirmed => Answer == ClientWrites.VisitConfirmed;

    /// <summary>"Site confirmed" or "Site asks to move" (the pill on a Boards card).</summary>
    public string ShortText => IsConfirmed ? "Site confirmed" : "Site asks to move";

    /// <summary>"Your answer: Confirmed" or "Your answer: Asked to move" (the client's own row).</summary>
    public string ClientText => IsConfirmed ? "You confirmed" : "You asked to move it";

    /// <summary>Confirmed is good news (Ok); a move to plan needs the practice (Warn).</summary>
    public string Tone => IsConfirmed ? "Ok" : "Warn";

    /// <summary>"Preferred 2026-12-14 to 2026-12-18", or null when no days were given.</summary>
    public string? PreferredText => (PreferredFrom, PreferredTo) switch
    {
        ({ } from, { } to) when to.Date != from.Date => $"Preferred {from.ToIsoDay()} to {to.ToIsoDay()}",
        ({ } from, _) => $"Preferred {from.ToIsoDay()}",
        (null, { } to) => $"Preferred by {to.ToIsoDay()}",
        _ => null
    };

    /// <summary>"Jo Bloggs confirmed the visit on 2026-12-12" or "Jo Bloggs asked to move the visit on 2026-12-12 · Preferred … · note".</summary>
    public string Text => string.Join(" · ", new[]
    {
        $"{AnsweredByName ?? "The site"} {(IsConfirmed ? "confirmed" : "asked to move")} the visit on {AnsweredDate.ToIsoDay()}",
        PreferredText,
        Note.NullIfBlank()
    }.Where(s => s is not null));
}

/// <summary>
/// Visit answers (BRD.17, table <c>VisitAnswers</c>, synced): a client account answers a planned visit of its own sites with
/// Confirm or Ask to Move. Insert only; the newest answer of a task is the one shown. Allowed by the client-writes allow-list
/// (<see cref="ClientWrites"/>, D305) and checked again by the sync service. Each answer is in the audit trail (entity CalendarTask).
/// </summary>
public static class VisitAnswers
{
    internal static void CreateTables(SqliteConnection connection) =>
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS VisitAnswers (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   TaskID  INTEGER NOT NULL,
                                   VisitDate  TEXT,
                                   Answer  TEXT NOT NULL,
                                   PreferredFrom  TEXT,
                                   PreferredTo  TEXT,
                                   Note  TEXT,
                                   AnsweredByUserID  INTEGER,
                                   AnsweredByName  TEXT,
                                   AnsweredDate  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_VisitAnswers_Task ON VisitAnswers(TaskID);
                               """);

    /// <summary>
    /// The signed-in client account answers the planned visits <paramref name="taskIds"/> (one visit day may hold several tasks):
    /// each must be an open scheduled task of one of its own sites. Ask to Move may give preferred days (from today on, the last
    /// not before the first) and a note; Confirm gives neither days nor note. Returns how many answers were added.
    /// </summary>
    public static int Answer(IReadOnlyCollection<int> taskIds, string answer, DateTime? preferredFrom, DateTime? preferredTo, string? note, DateTime now)
    {
        if (answer is not (ClientWrites.VisitConfirmed or ClientWrites.VisitMoveAsked)) throw new ArgumentException("Confirm the visit or ask to move it.", nameof(answer));
        if (answer == ClientWrites.VisitConfirmed && (preferredFrom is not null || preferredTo is not null))
            throw new ArgumentException("A confirmation has no preferred dates.", nameof(preferredFrom));
        if (preferredFrom is { } from && from.Date < now.Date) throw new ArgumentException("The preferred dates can't be in the past.", nameof(preferredFrom));
        if (preferredFrom is { } a && preferredTo is { } b && b.Date < a.Date)
            throw new ArgumentException("The last preferred date can't be before the first.", nameof(preferredTo));
        var text = answer == ClientWrites.VisitConfirmed ? null : note.NullIfBlank();
        if (text is { Length: > ClientWrites.MaxNoteLength }) throw new ArgumentException($"Keep the note under {ClientWrites.MaxNoteLength} characters.", nameof(note));
        if (taskIds.Count == 0) throw new ArgumentException("Choose the visit to answer.", nameof(taskIds));

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var added = 0;
        foreach (var taskId in taskIds.Distinct())
        {
            var task = Db.Query(transaction, """
                                             SELECT COALESCE(t.SiteID, u.SiteID), t.IsScheduled, t.IsCompleted, t.StartAt FROM CalendarTasks t
                                             LEFT JOIN Units u ON u.ID = t.UnitID WHERE t.ID = $id
                                             """, r => (Site: r.Int(0), Scheduled: r.Bool(1) == true, Completed: r.Bool(2) == true, Start: r.Str(3)), ("$id", taskId))
                .FirstOrDefault();
            var user = ClientAccess.EnsureClientOfSite(transaction, task.Site);
            if (ClientAccess.AreaRowsOf(user) is { } area && !area.Shows(connection, "CalendarTasks", taskId))   // Q77
                throw new UnauthorizedAccessException(ClientAccess.OtherModalityMessage);
            if (!ClientDashboard.IsPlannedVisit(task.Scheduled, task.Completed))
                throw new InvalidOperationException("That visit is no longer planned.");
            Db.Insert(transaction, """
                                   INSERT INTO VisitAnswers (TaskID, VisitDate, Answer, PreferredFrom, PreferredTo, Note, AnsweredByUserID, AnsweredByName, AnsweredDate)
                                   VALUES ($t, $visit, $a, $from, $to, $note, $u, $name, $now)
                                   """, ("$t", taskId), ("$visit", task.Start), ("$a", answer), ("$from", preferredFrom?.ToIsoDay()), ("$to", preferredTo?.ToIsoDay()),
                ("$note", text), ("$u", user.UserId), ("$name", user.DisplayName), ("$now", ClientWrites.Stamp(now)));
            AuditTrail.Record(transaction, CalendarTaskRepository.Entity, taskId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "VisitAnswer",
                null, answer);
            added++;
        }
        transaction.Commit();
        return added;
    }

    /// <summary>
    /// The newest answer of each of <paramref name="taskIds"/> that has one, counting only answers to the task's current start: an
    /// answer to a visit since moved is not shown (BRD.17). Empty when the table does not exist yet.
    /// </summary>
    public static Dictionary<int, VisitAnswer> Latest(IEnumerable<int> taskIds)
    {
        var wanted = taskIds.ToHashSet();
        if (wanted.Count == 0) return new Dictionary<int, VisitAnswer>();
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "VisitAnswers")) return new Dictionary<int, VisitAnswer>();
        var ids = string.Join(",", wanted.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        return Db.Query(connection, $"""
                                     SELECT a.ID, a.TaskID, a.Answer, a.PreferredFrom, a.PreferredTo, a.Note, a.AnsweredByUserID, a.AnsweredByName,
                                            a.AnsweredDate, a.VisitDate, t.StartAt
                                     FROM VisitAnswers a JOIN CalendarTasks t ON t.ID = a.TaskID WHERE a.TaskID IN ({ids})
                                     """,
                r => (Answer: new VisitAnswer(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? ClientWrites.VisitConfirmed, r.Date(3), r.Date(4), r.Str(5),
                    r.Int(6), r.Str(7), Local(r.Date(8)) ?? DateTime.MinValue), Current: SameStart(r.Str(9), r.Str(10))))
            .Where(x => x.Current).Select(x => x.Answer)
            .GroupBy(a => a.TaskId).ToDictionary(g => g.Key, g => g.OrderBy(a => a.AnsweredDate).ThenBy(a => a.Id).Last());
    }

    /// <summary>True when an answer's visit date is the task's start as it is now.</summary>
    private static bool SameStart(string? visitDate, string? startAt) =>
        ClientWrites.ParseDate(visitDate) is { } answered && ClientWrites.ParseDate(startAt) is { } current && answered == current;

    /// <summary>A stamped (UTC) date on this computer's clock.</summary>
    internal static DateTime? Local(DateTime? date) => date is { Kind: DateTimeKind.Utc } utc ? utc.ToLocalTime() : date;

    /// <summary>The newest answer among <paramref name="taskIds"/> (a visit day of several tasks), or null.</summary>
    public static VisitAnswer? NewestOf(IReadOnlyDictionary<int, VisitAnswer> answers, IEnumerable<int> taskIds) =>
        taskIds.Select(id => answers.GetValueOrDefault(id)).OfType<VisitAnswer>()
            .OrderBy(a => a.AnsweredDate).ThenBy(a => a.Id).LastOrDefault();

    /// <summary>Removes a task's answers inside the caller's transaction (the task's delete takes them along).</summary>
    internal static void DeleteForTask(SqliteTransaction transaction, int taskId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'VisitAnswers'") == 0) return;
        Db.Execute(transaction, "DELETE FROM VisitAnswers WHERE TaskID = $id", ("$id", taskId));
    }
}

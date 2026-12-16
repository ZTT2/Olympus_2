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
/// What a service engineer answered through an expiring link about one follow-up (Q91). Everything here comes from outside the practice and
/// is plain text; it is a proposal until a physicist accepts or dismisses it.
/// </summary>
public sealed record EngineerAnswer(int Id, int IssueId, int UnitId, int SiteId, string FollowUp, string UnitLabel, string? Problem, string? AskedBy, string EngineerName,
    string? Company, string WorkDone, string? Parts, DateTime? FixDate, string? FileName, DateTime Received, string State, string? DecidedBy, DateTime? DecidedDate, string? Note)
{
    public bool IsWaiting => State == EngineerFixes.New;

    /// <summary>"Sam Rivera, ScanFix".</summary>
    public string Who => Company is null ? EngineerName : $"{EngineerName}, {Company}";

    /// <summary>The vendor the service call gets: the company, else the engineer.</summary>
    public string Vendor => Company ?? EngineerName;

    public string FixDay => FixDate?.ToIsoDay() ?? "no date";
}

/// <summary>
/// The service engineers' answers (table <c>EngineerFixes</c>, synced, staff only). Only the sync service adds a row
/// (<see cref="EngineerFixes"/>). Staff accept one into the unit's service log, or dismiss it; the answer itself never changes.
/// </summary>
public static class EngineerAnswers
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS EngineerFixes (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   TestIssueUid  TEXT,
                                   UnitUid  TEXT,
                                   LinkUid  TEXT,
                                   FollowUp  TEXT,
                                   UnitLabel  TEXT,
                                   ProblemText  TEXT,
                                   AskedBy  TEXT,
                                   EngineerName  TEXT,
                                   Company  TEXT,
                                   WorkDone  TEXT,
                                   Parts  TEXT,
                                   FixDate  TEXT,
                                   FileName  TEXT,
                                   ReceivedDate  TEXT,
                                   State  TEXT,
                                   DecidedBy  TEXT,
                                   DecidedDate  TEXT,
                                   DecisionNote  TEXT,
                                   ServiceCallUid  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_EngineerFixes_Issue ON EngineerFixes(TestIssueUid);
                               """);
    }

    private const string Select = """
                                  SELECT e.ID, i.ID, u.ID, u.SiteID, e.FollowUp, e.UnitLabel, e.ProblemText, e.AskedBy, e.EngineerName, e.Company, e.WorkDone, e.Parts, e.FixDate,
                                         e.FileName, e.ReceivedDate, e.State, e.DecidedBy, e.DecidedDate, e.DecisionNote
                                  FROM EngineerFixes e LEFT JOIN TestIssues i ON i.Uid = e.TestIssueUid
                                  LEFT JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL LEFT JOIN ShieldingVerifications v ON v.ID = i.VerificationID
                                  LEFT JOIN QcRecords q ON q.ID = i.QcRecordID LEFT JOIN Units u ON u.ID = COALESCE(s.UnitID, v.UnitID, q.UnitID, i.UnitID)
                                  """;

    private static EngineerAnswer Read(SqliteDataReader r) => new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2) ?? 0, r.Int(3) ?? 0, r.Str(4) ?? "Follow-up", r.Str(5) ?? string.Empty, r.Str(6).NullIfBlank(), r.Str(7).NullIfBlank(),
        r.Str(8).NullIfBlank() ?? "No name", r.Str(9).NullIfBlank(), r.Str(10) ?? string.Empty, r.Str(11).NullIfBlank(), r.Date(12), r.Str(13).NullIfBlank(), r.Date(14)?.ToLocalTime() ?? DateTime.MinValue,
        r.Str(15) ?? EngineerFixes.New, r.Str(16).NullIfBlank(), r.Date(17)?.ToLocalTime(), r.Str(18).NullIfBlank());

    private static bool CanRead => GlobalConfig.currentUser is { CanUsePhysicistApplications: true };

    /// <summary>The answers about one follow-up, newest first; none for an account that is not staff.</summary>
    public static List<EngineerAnswer> For(int issueId) =>
        !CanRead ? [] : Db.Query($"{Select} WHERE i.ID = $i ORDER BY e.ReceivedDate DESC, e.ID DESC", Read, ("$i", issueId));

    /// <summary>The answers nobody has accepted or dismissed yet, newest first.</summary>
    public static List<EngineerAnswer> Waiting()
    {
        using var connection = Db.Open();
        return !CanRead || !Db.TableExists(connection, "EngineerFixes") ? [] : Db.Query(connection, $"{Select} WHERE e.State = $s ORDER BY e.ReceivedDate DESC, e.ID DESC", Read, ("$s", EngineerFixes.New));
    }

    /// <summary>The file that came with an answer, or null.</summary>
    public static RecordAttachment? FileOf(EngineerAnswer answer) => RecordAttachments.For(EngineerFixes.Table, answer.Id).FirstOrDefault();

    /// <summary>
    /// Accepts an answer into the record: the follow-up's open service call gets the work as a line and is closed on the day of the fix, or a
    /// new closed call is written. One transaction with the decision. Returns the call. The follow-up itself stays open until the retest.
    /// </summary>
    public static ServiceCall Accept(int id, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var answer = Undecided(transaction, id);
        if (answer.IssueId == 0 || answer.UnitId == 0) throw new InvalidOperationException("The follow-up of this answer no longer exists. Dismiss the answer.");
        var day = answer.FixDate is { } fix && fix.Date <= now.Date ? fix.Date : now.Date;
        var linked = Db.Query(transaction, "SELECT c.ID, c.OpenedDate, c.Vendor, c.Description FROM TestIssues i JOIN ServiceCalls c ON c.ID = i.ServiceCallID WHERE i.ID = $i AND c.ClosedDate IS NULL",
            r => (Id: r.GetInt32(0), Opened: r.Date(1) ?? day, Vendor: r.Str(2) ?? answer.Vendor, Text: r.Str(3)), ("$i", answer.IssueId));
        int callId;
        if (linked is [var call])
        {
            callId = call.Id;
            ServiceCalls.Update(transaction, callId, call.Opened, call.Opened.Date > day ? call.Opened.Date : day, call.Vendor, $"{call.Text.NullIfBlank()}\n{Entry(answer)}".Trim(), null);
        }
        else
            callId = ServiceCalls.Add(transaction, answer.UnitId, day, day, answer.Vendor, Entry(answer), [answer.IssueId]);

        var uid = Db.Query(transaction, "SELECT Uid FROM ServiceCalls WHERE ID = $c", r => r.Str(0), ("$c", callId)).FirstOrDefault();
        Decide(transaction, answer, EngineerFixes.Accepted, null, uid, now);
        transaction.Commit();
        return ServiceCalls.GetByIds([callId])[callId];
    }

    /// <summary>Dismisses an answer with an optional note. Nothing else changes; the answer stays readable.</summary>
    public static void Dismiss(int id, string? note, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        var text = note.NullIfBlank()?.Trim();
        if (text is { Length: > EngineerFixes.MaxNoteLength }) throw new ArgumentException($"Keep the note under {EngineerFixes.MaxNoteLength} characters.", nameof(note));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Decide(transaction, Undecided(transaction, id), EngineerFixes.Dismissed, text, null, now);
        transaction.Commit();
    }

    /// <summary>
    /// The text of the service call: who wrote it and that it came from outside, then what was done and the parts. Each line from outside
    /// starts with a quote mark, so that none of them reads as an entry of the practice.
    /// </summary>
    internal static string Entry(EngineerAnswer answer) =>
        $"{answer.FixDay}, written by {Line(answer.Who)} through a link:\n{Quoted(answer.WorkDone)}" + (answer.Parts is null ? "" : $"\nParts:\n{Quoted(answer.Parts)}");

    private static readonly string[] LineEnds = ["\r\n", "\n", "\r", "\v", "\f", "\u0085", "\u2028", "\u2029"];

    private static string Quoted(string text) => string.Join("\n", text.Split(LineEnds, StringSplitOptions.None).Select(l => ("> " + l).TrimEnd()));

    private static string Line(string text) => string.Join(" ", text.Split(LineEnds, StringSplitOptions.RemoveEmptyEntries));

    private static EngineerAnswer Undecided(SqliteTransaction transaction, int id)
    {
        var answer = Db.Query(transaction, $"{Select} WHERE e.ID = $id", Read, ("$id", id)).FirstOrDefault() ?? throw new InvalidOperationException("That answer no longer exists.");
        return answer.IsWaiting ? answer : throw new InvalidOperationException($"{answer.DecidedBy ?? "A colleague"} already decided this answer.");
    }

    private static void Decide(SqliteTransaction transaction, EngineerAnswer answer, string state, string? note, string? callUid, DateTime now)
    {
        Db.Execute(transaction, "UPDATE EngineerFixes SET State = $s, DecidedBy = $by, DecidedDate = $now, DecisionNote = $n, ServiceCallUid = $c WHERE ID = $id",
            ("$s", state), ("$by", AuditTrail.CurrentUserName), ("$now", ClientWrites.Stamp(now.ToUniversalTime())), ("$n", note), ("$c", callUid), ("$id", answer.Id));
        AuditTrail.Record(transaction, EngineerFixes.AuditEntity, answer.Id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "State", answer.State, note is null ? state : $"{state}: {note}");
    }
}

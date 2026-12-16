using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>A site's down mark on a unit (Down, Back), or the practice's answer to one (Confirmed, Not down, Returned) (Q76).</summary>
public sealed record UnitDownMark(int Id, int UnitId, string Kind, string? Note, int? MarkedByUserId, string? MarkedByName, DateTime MarkedDate, DateTime ReceivedDate)
{
    /// <summary>"Jo Bloggs" or "the site".</summary>
    public string By => MarkedByName.NullIfBlank() ?? "the site";

    private string On => MarkedDate.ToString("g", CultureInfo.CurrentCulture);

    /// <summary>"Reported down by the site (Jo Bloggs), 12/15/2026 9:12 AM: no X-rays".</summary>
    public string Text => Kind switch
    {
        SiteReportWrites.Down => $"Reported down by the site ({By}), {On}{Reason}",
        SiteReportWrites.Back => $"Reported back in use by the site ({By}), {On}{Reason}",
        SiteReportWrites.Confirmed => $"Out of service, confirmed by {By}, {On}{Reason}",
        SiteReportWrites.NotDown => $"Not down, checked by {By}, {On}{Reason}",
        _ => $"Back in service, confirmed by {By}, {On}{Reason}"
    };

    private string Reason => Note.NullIfBlank() is { } note ? $": {note}" : "";
}

/// <summary>Where a unit stands between the site's marks and the practice's answers.</summary>
public enum UnitDownState
{
    /// <summary>No mark, or every mark answered.</summary>
    None,

    /// <summary>The site says the unit is down; the practice has not answered. Its due dates still run.</summary>
    ReportedDown,

    /// <summary>The practice confirmed it: the unit is Out of service and its due date waits.</summary>
    ConfirmedDown,

    /// <summary>The site says the unit works again; the practice has not answered.</summary>
    ReportedBack,

    /// <summary>
    /// The practice answered Not down or Returned, but the unit is Out of service by an edit from before or near the answer (that edit won, or
    /// its time is not known): its due date waits, so staff say which is right.
    /// </summary>
    StillOutOfService
}

/// <summary>A unit's newest mark and the state it gives.</summary>
public sealed record UnitDownStatus(UnitDownState State, UnitDownMark Mark)
{
    /// <summary>Waits for the practice: confirm or dismiss the site's mark.</summary>
    public bool NeedsAnswer => State is UnitDownState.ReportedDown or UnitDownState.ReportedBack or UnitDownState.StillOutOfService;

    public string Short => State switch
    {
        UnitDownState.ReportedDown => "Reported down by the site",
        UnitDownState.ReportedBack => "Reported back by the site",
        UnitDownState.StillOutOfService => "Check: out of service?",
        UnitDownState.ConfirmedDown => UnitServiceStatus.OutOfService,
        _ => string.Empty
    };

    public string Tone => State == UnitDownState.ReportedDown ? "Bad" : State == UnitDownState.ReportedBack ? "Info" : State == UnitDownState.StillOutOfService ? "Warn" : "Neutral";
}

/// <summary>
/// Units that a site marks as down or back (Q76, table <c>UnitDownMarks</c>, synced, insert only). The mark shows at once, with who and when, but it
/// is only a report: the unit's service status and its due date change when staff confirm. So a site can't make an overdue test disappear by
/// marking the unit down. The sync service holds the same rules (<see cref="SiteReportWrites"/>).
/// </summary>
public static class UnitDownMarks
{
    private const string Entity = "UnitDownMark";

    /// <summary>The site reads the practice's answer to its mark for this many days.</summary>
    public const int AnswerDays = 14;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS UnitDownMarks (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   Note  TEXT,
                                   MarkedByUserID  INTEGER,
                                   MarkedByName  TEXT,
                                   MarkedDate  TEXT NOT NULL,
                                   ReceivedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_UnitDownMarks_Unit ON UnitDownMarks(UnitID);
                               """);
    }

    /// <summary>The next mark of a site on a unit: Back for one that is down or out of service, else Down.</summary>
    public static bool MarksBack(Units unit, UnitDownStatus? down) => down?.State switch
    {
        UnitDownState.ReportedDown or UnitDownState.ConfirmedDown => true,
        UnitDownState.ReportedBack => false,
        _ => !UnitServiceStatus.IsInService(unit.ServiceStatus)
    };

    private const string Columns = "ID, UnitID, Kind, Note, MarkedByUserID, MarkedByName, MarkedDate, ReceivedDate";

    private static UnitDownMark Read(SqliteDataReader r)
    {
        var marked = VisitAnswers.Local(r.Date(6)) ?? DateTime.MinValue;
        return new UnitDownMark(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? SiteReportWrites.NotDown, r.Str(3), r.Int(4), r.Str(5), marked, VisitAnswers.Local(r.Date(7)) ?? marked);
    }

    /// <summary>
    /// Every unit with a mark that still says something: reported down, confirmed down, or reported back; with <paramref name="answeredSince"/> the
    /// marks answered since then too (state None), so the site reads the practice's answer.
    /// </summary>
    public static Dictionary<int, UnitDownStatus> Current(DateTime? answeredSince = null)
    {
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "UnitDownMarks")) return new Dictionary<int, UnitDownStatus>();
        var inService = Db.Query(connection, "SELECT ID, ServiceStatus FROM Units WHERE ID IN (SELECT UnitID FROM UnitDownMarks)",
            r => (Id: r.Int(0) ?? 0, Status: r.Str(1))).ToDictionary(u => u.Id, u => u.Status);
        var area = ClientAccess.AreaRowsOf(GlobalConfig.currentUser);   // Q77
        var isClient = ClientAccess.IsClient(GlobalConfig.currentUser);
        return Db.Query(connection, $"SELECT {Columns} FROM UnitDownMarks", Read)
            .Where(m => inService.ContainsKey(m.UnitId) && (area is null || area.Shows(connection, "UnitDownMarks", m.Id)))
            .GroupBy(m => m.UnitId)
            .Select(g => Newest(g))
            .Select(m => new UnitDownStatus(StateOf(m.Kind, inService[m.UnitId]), m))
            .Select(s => s.State == UnitDownState.StillOutOfService && IsSetLater(Db.Query(connection, LastSetOut, SetAt, ("$u", s.Mark.UnitId)), s.Mark) ? s with { State = UnitDownState.None } : s)
            .Select(s => isClient && s.State == UnitDownState.StillOutOfService ? s with { State = UnitDownState.None } : s)   // the site reads its answer
            .Where(s => s.State != UnitDownState.None || (answeredSince is { } since && s.Mark.MarkedDate >= since && s.Mark.Kind is SiteReportWrites.NotDown or SiteReportWrites.Returned))
            .ToDictionary(s => s.Mark.UnitId);
    }

    /// <summary>The unit's marks and answers, newest first.</summary>
    public static List<UnitDownMark> For(int unitId) =>
        Db.Query($"SELECT {Columns} FROM UnitDownMarks WHERE UnitID = $u", Read, ("$u", unitId)).OrderByDescending(m => m.ReceivedDate).ThenByDescending(m => m.Id).ToList();

    /// <summary>The service status that the staff answer gave the unit, when an answer is its newest mark; else null.</summary>
    internal static string? AnsweredStatus(SqliteTransaction transaction, int unitId)
    {
        if (!Db.TableExists(transaction.Connection!, "UnitDownMarks")) return null;
        var marks = Db.Query(transaction, $"SELECT {Columns} FROM UnitDownMarks WHERE UnitID = $u", Read, ("$u", unitId));
        return marks.Count == 0 ? null : Newest(marks).Kind switch
        {
            SiteReportWrites.Confirmed => UnitServiceStatus.OutOfService,
            SiteReportWrites.NotDown or SiteReportWrites.Returned => UnitServiceStatus.InService,
            _ => null
        };
    }

    /// <summary>The newest mark by the time the service received it: a computer's own clock can't put a mark before an answer.</summary>
    private static UnitDownMark Newest(IEnumerable<UnitDownMark> marks) => marks.OrderBy(m => m.ReceivedDate).ThenBy(m => m.Id).Last();

    private static UnitDownState StateOf(string kind, string? serviceStatus) => kind switch
    {
        _ when UnitServiceStatus.IsRetired(serviceStatus) => UnitDownState.None,
        SiteReportWrites.Down => UnitDownState.ReportedDown,
        SiteReportWrites.Back => UnitDownState.ReportedBack,
        // Staff put the unit back with the unit editor or the register: the confirmed mark says nothing more.
        SiteReportWrites.Confirmed when !UnitServiceStatus.IsInService(serviceStatus) => UnitDownState.ConfirmedDown,
        SiteReportWrites.NotDown or SiteReportWrites.Returned when !UnitServiceStatus.IsInService(serviceStatus) => UnitDownState.StillOutOfService,
        _ => UnitDownState.None
    };

    /// <summary>Staff who set the unit Out of service this long after the answer knew the answer: that is a new fact, not an open question.</summary>
    private static readonly TimeSpan NearTheAnswer = TimeSpan.FromDays(1);

    /// <summary>When the audit trail, which all staff computers share, last says that the unit was set to a status other than In service.</summary>
    private const string LastSetOut = """
                                      SELECT At FROM AuditLog WHERE Entity = 'Unit' AND Field = 'ServiceStatus' AND COALESCE(NewValue, '') <> ''
                                        AND EntityUid = (SELECT Uid FROM Units WHERE ID = $u) ORDER BY At DESC LIMIT 1
                                      """;

    private static DateTime? SetAt(SqliteDataReader r) =>
        DateTime.TryParse(r.Str(0), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) ? at.ToLocalTime() : null;

    private static bool IsSetLater(List<DateTime?> setOut, UnitDownMark answer) => setOut is [{ } at] && at > answer.ReceivedDate + NearTheAnswer;

    /// <summary>
    /// A client account marks one of its site's units down (a reason is needed) or back in use. Only a report: nothing of the unit changes.
    /// Returns the mark's ID.
    /// </summary>
    public static int MarkAsClient(int unitId, string kind, string? note, DateTime now)
    {
        if (kind is not (SiteReportWrites.Down or SiteReportWrites.Back)) throw new ArgumentException("Mark the unit down or back in use.", nameof(kind));
        var text = note.NullIfBlank()?.Trim();
        if (kind == SiteReportWrites.Down && text is null) throw new ArgumentException("Say what is wrong with the unit.", nameof(note));
        if (text is { Length: > ClientWrites.MaxNoteLength }) throw new ArgumentException($"Keep the reason under {ClientWrites.MaxNoteLength} characters.", nameof(note));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var user = ClientAccess.EnsureClientOfSite(transaction, ClientAccess.SiteOfUnit(transaction, unitId));
        ClientAccess.EnsureInArea(transaction, user, unitId);
        var (state, outOfService) = StateIn(transaction, unitId);
        if (kind == SiteReportWrites.Down && state == UnitDownState.ReportedDown) throw new InvalidOperationException("This unit is already marked down.");
        if (kind == SiteReportWrites.Back && state == UnitDownState.ReportedBack) throw new InvalidOperationException("This unit is already marked back in use.");
        if (kind == SiteReportWrites.Back && state != UnitDownState.ReportedDown && !outOfService) throw new InvalidOperationException("This unit is not marked down.");
        var id = Insert(transaction, unitId, kind, text, user, now);
        transaction.Commit();
        return id;
    }

    /// <summary>
    /// The practice answers a site's mark (administrators and physicists): Confirmed sets the unit Out of service, so its due date waits; Not down
    /// dismisses the mark, and puts a unit that was confirmed down back in service (the undo); Returned puts the unit back in service. All in one
    /// transaction.
    /// </summary>
    public static int Answer(int unitId, string answer, string? note, User actor, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ClientAccess.EnsureCanEdit(actor);
        if (answer is not (SiteReportWrites.Confirmed or SiteReportWrites.NotDown or SiteReportWrites.Returned)) throw new ArgumentException("Not an answer to a down mark.", nameof(answer));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (StateIn(transaction, unitId).State == UnitDownState.None) throw new InvalidOperationException("That mark was answered meanwhile.");
        EquipmentManager.SetServiceStatus(transaction, unitId, answer == SiteReportWrites.Confirmed ? UnitServiceStatus.OutOfService : UnitServiceStatus.InService);
        var id = Insert(transaction, unitId, answer, note.NullIfBlank()?.Trim(), actor, now);
        transaction.Commit();
        return id;
    }

    private static (UnitDownState State, bool OutOfService) StateIn(SqliteTransaction transaction, int unitId)
    {
        var status = Db.Query(transaction, "SELECT ServiceStatus FROM Units WHERE ID = $u", r => r.Str(0), ("$u", unitId)).FirstOrDefault();
        if (UnitServiceStatus.IsRetired(status)) throw new InvalidOperationException("This unit is retired.");
        var marks = Db.Query(transaction, $"SELECT {Columns} FROM UnitDownMarks WHERE UnitID = $u", Read, ("$u", unitId));
        var state = marks.Count == 0 ? UnitDownState.None : StateOf(Newest(marks).Kind, status);
        if (state == UnitDownState.StillOutOfService && IsSetLater(Db.Query(transaction, LastSetOut, SetAt, ("$u", unitId)), Newest(marks))) state = UnitDownState.None;
        return (state, !UnitServiceStatus.IsInService(status));
    }

    private static int Insert(SqliteTransaction transaction, int unitId, string kind, string? note, User user, DateTime now)
    {
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO UnitDownMarks (UnitID, Kind, Note, MarkedByUserID, MarkedByName, MarkedDate, ReceivedDate)
                                             VALUES ($unit, $kind, $note, $user, $name, $now, $now)
                                             """, ("$unit", unitId), ("$kind", kind), ("$note", note), ("$user", user.UserId), ("$name", user.DisplayName), ("$now", ClientWrites.Stamp(now)));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Kind", null,
            $"{kind}, {AuditTrail.UnitLabel(transaction, unitId)}" + (note is null ? "" : $": {note}"));
        return id;
    }

    /// <summary>Removes a deleted unit's marks inside the caller's transaction.</summary>
    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'UnitDownMarks'") == 0) return;
        Db.Execute(transaction, "DELETE FROM UnitDownMarks WHERE UnitID = $u", ("$u", unitId));
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Qc;

/// <summary>A range of closed days of a unit (QC.08): down, on a service call or a holiday. Its daily checks are not missed then.</summary>
public sealed record QcClosedRange(int Id, int UnitId, DateTime From, DateTime To, string Kind, string? Note)
{
    public const string Holiday = "Holiday";
    public const string ServiceCall = "Service call";
    public const string Down = "Down";
    public static IReadOnlyList<string> Kinds { get; } = [Holiday, ServiceCall, Down];

    public bool Covers(DateTime day) => day.Date >= From.Date && day.Date <= To.Date;

    /// <summary>"2026-12-24 to 2026-12-26 · Holiday" (one day: "2026-12-24 · Holiday").</summary>
    public string Text => (From.Date == To.Date ? From.ToIsoDay() : $"{From.ToIsoDay()} to {To.ToIsoDay()}")
                          + $" · {Kind}{(string.IsNullOrWhiteSpace(Note) ? "" : " · " + Note.Trim())}";
}

/// <summary>A QC hold on a unit (QC.14): a physicist sets it after a serious fail, with a note; it shows on the QC page, Daily QC
/// and the Client Dashboard until staff clear it with a note.</summary>
public sealed record QcHold(int Id, int UnitId, DateTime SetDate, string? SetBy, string Note)
{
    /// <summary>"QC hold since 2026-12-08: CT number out of range, do not scan (A. Physicist)".</summary>
    public string Text => $"QC hold since {SetDate.ToIsoDay()}: {Note}{(string.IsNullOrWhiteSpace(SetBy) ? "" : $" ({SetBy})")}";
}

/// <summary>
/// The QC status of a unit beyond its checks: closed days (QC.08) and holds (QC.14), in the tables QcClosedDays and QcHolds
/// (synced, staff write, clients read their sites' rows). A cleared hold keeps its row, with who cleared it and why.
/// </summary>
public static class QcUnitStatus
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS QcClosedDays (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   FromDate  TEXT NOT NULL,
                                   ToDate  TEXT NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   Note  TEXT,
                                   CreatedBy  TEXT,
                                   CreatedDate  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_QcClosedDays_Unit ON QcClosedDays(UnitID, ToDate);
                               CREATE TABLE IF NOT EXISTS QcHolds (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   SetDate  TEXT NOT NULL,
                                   SetBy  TEXT,
                                   Note  TEXT NOT NULL,
                                   ClearedDate  TEXT,
                                   ClearedBy  TEXT,
                                   ClearNote  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_QcHolds_Unit ON QcHolds(UnitID, ClearedDate);
                               """);
    }

    private static string IdList(IEnumerable<int> ids) => string.Join(",", ids.Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)));

    // ------------------------------------------------------------------ closed days (QC.08)

    /// <summary>Each unit's closed ranges that end on or after <paramref name="from"/>, oldest first.</summary>
    public static ILookup<int, QcClosedRange> ClosedFor(IReadOnlyCollection<int> unitIds, DateTime from)
    {
        if (unitIds.Count == 0) return Array.Empty<QcClosedRange>().ToLookup(r => r.UnitId);
        return Db.Query($"SELECT ID, UnitID, FromDate, ToDate, Kind, Note FROM QcClosedDays WHERE UnitID IN ({IdList(unitIds)}) AND ToDate >= $from ORDER BY FromDate, ID",
                r => new QcClosedRange(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Date(2) ?? DateTime.MinValue, r.Date(3) ?? DateTime.MinValue, r.Str(4) ?? QcClosedRange.Down, r.Str(5)),
                ("$from", from.ToIsoDay()))
            .ToLookup(r => r.UnitId);
    }

    /// <summary>The days the ranges cover between <paramref name="from"/> and <paramref name="to"/> (both included).</summary>
    public static HashSet<DateTime> Days(IEnumerable<QcClosedRange> ranges, DateTime from, DateTime to)
    {
        var days = new HashSet<DateTime>();
        foreach (var range in ranges)
            for (var d = range.From.Date < from.Date ? from.Date : range.From.Date; d <= range.To.Date && d <= to.Date; d = d.AddDays(1))
                days.Add(d);
        return days;
    }

    /// <summary>Adds closed days to a unit (staff only, audited as entity "QcClosedDays").</summary>
    public static int AddClosed(int unitId, DateTime from, DateTime to, string kind, string? note, string? by)
    {
        ClientAccess.EnsureCanEdit();
        if (to.Date < from.Date) (from, to) = (to, from);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO QcClosedDays (UnitID, FromDate, ToDate, Kind, Note, CreatedBy, CreatedDate)
                                             VALUES ($u, $f, $t, $k, $n, $b, $c)
                                             """, ("$u", unitId), ("$f", from.ToIsoDay()), ("$t", to.ToIsoDay()), ("$k", kind), ("$n", note.NullIfBlank()),
            ("$b", by), ("$c", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
        AuditTrail.Record(transaction, "QcClosedDays", Id(id), AuditTrail.Created, "Range", null, $"{from.ToIsoDay()} to {to.ToIsoDay()} {kind}");
        transaction.Commit();
        return id;
    }

    /// <summary>Deletes closed days (staff only, audited with the range that was deleted).</summary>
    public static void DeleteClosed(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var old = Db.Query(transaction, "SELECT FromDate, ToDate, Kind FROM QcClosedDays WHERE ID = $id",
            r => $"{r.Str(0)} to {r.Str(1)} {r.Str(2)}", ("$id", id)).FirstOrDefault();
        Db.Execute(transaction, "DELETE FROM QcClosedDays WHERE ID = $id", ("$id", id));
        if (old is not null) AuditTrail.Record(transaction, "QcClosedDays", Id(id), AuditTrail.Deleted, "Range", old, null);
        transaction.Commit();
    }

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ holds (QC.14)

    /// <summary>Each unit's open hold (the newest when there are several).</summary>
    public static Dictionary<int, QcHold> HoldsFor(IReadOnlyCollection<int> unitIds)
    {
        if (unitIds.Count == 0) return [];
        return Db.Query($"SELECT ID, UnitID, SetDate, SetBy, Note FROM QcHolds WHERE ClearedDate IS NULL AND UnitID IN ({IdList(unitIds)}) ORDER BY ID",
                r => new QcHold(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Date(2) ?? DateTime.MinValue, r.Str(3), r.Str(4) ?? string.Empty))
            .GroupBy(h => h.UnitId).ToDictionary(g => g.Key, g => g.Last());
    }

    /// <summary>Sets a hold on the unit; a note is required.</summary>
    public static int SetHold(int unitId, string note, string? by, DateTime day)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(note)) throw new ArgumentException("A QC hold needs a note.", nameof(note));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = (int)Db.Insert(transaction, "INSERT INTO QcHolds (UnitID, SetDate, SetBy, Note) VALUES ($u, $d, $b, $n)",
            ("$u", unitId), ("$d", day.ToIsoDay()), ("$b", by), ("$n", note.Trim()));
        AuditTrail.Record(transaction, "QcHold", Id(id), AuditTrail.Created, "Note", null, note.Trim());
        transaction.Commit();
        return id;
    }

    /// <summary>Clears every open hold of the unit with one note (required).</summary>
    public static void ClearHold(int unitId, string note, string? by, DateTime day)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(note)) throw new ArgumentException("Clearing a QC hold needs a note.", nameof(note));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var open = Db.Query(transaction, "SELECT ID FROM QcHolds WHERE UnitID = $u AND ClearedDate IS NULL", r => r.Int(0) ?? 0, ("$u", unitId));
        Db.Execute(transaction, "UPDATE QcHolds SET ClearedDate = $d, ClearedBy = $b, ClearNote = $n WHERE UnitID = $u AND ClearedDate IS NULL",
            ("$u", unitId), ("$d", day.ToIsoDay()), ("$b", by), ("$n", note.Trim()));
        foreach (var id in open) AuditTrail.Record(transaction, "QcHold", Id(id), AuditTrail.Changed, "ClearNote", null, note.Trim());
        transaction.Commit();
    }
}

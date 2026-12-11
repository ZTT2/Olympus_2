using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing;

/// <summary>
/// One dated entry in an instrument's log, apart from its calibration: maintenance (battery change, zero check, sealed-source leak
/// test, service; TEQ.10) with an optional next-due date, a cross-check against a second instrument (TEQ.05), or a constancy reading
/// against the instrument's reference (TEQ.06). Table <c>InstrumentLogEntries</c> (staff only).
/// </summary>
public sealed record InstrumentLogEntry
{
    public const string BatteryChange = "Battery change";
    public const string ZeroCheck = "Zero check";
    public const string LeakTest = "Leak test";
    public const string Service = "Service";
    public const string CrossCheck = "Cross-check";
    public const string Constancy = "Constancy";

    /// <summary>The maintenance kinds (TEQ.10), in the order the Add Log Entry dialog lists them.</summary>
    public static readonly IReadOnlyList<string> MaintenanceKinds = new[] { BatteryChange, ZeroCheck, LeakTest, Service };

    /// <summary>Every kind, as the dialog lists them.</summary>
    public static readonly IReadOnlyList<string> Kinds = MaintenanceKinds.Concat(new[] { CrossCheck, Constancy }).ToList();

    public int? Id { get; init; }
    public int InstrumentId { get; init; }
    public string Kind { get; init; } = BatteryChange;
    public DateTime EntryDate { get; init; }

    /// <summary>This instrument's reading (cross-check, constancy; optional for a leak test: the wipe result).</summary>
    public double? Reading { get; init; }

    /// <summary>The second instrument's reading (cross-check) or the reference reading (constancy) it is compared with.</summary>
    public double? ReferenceReading { get; init; }

    public string? Unit { get; init; }

    /// <summary>The second instrument of a cross-check (<c>TestInstruments.ID</c>) and its name as it was.</summary>
    public int? OtherInstrumentId { get; init; }

    public string? OtherInstrumentName { get; init; }

    /// <summary>The allowed difference in percent (cross-check, constancy).</summary>
    public double? TolerancePercent { get; init; }

    /// <summary>Pass or fail as recorded (a leak test, a zero check); worked out from the readings for a cross-check or constancy.</summary>
    public bool? Passed { get; init; }

    /// <summary>When this kind of entry is next due (a leak test every six months, a battery change).</summary>
    public DateTime? NextDue { get; init; }

    public string? Notes { get; init; }
    public string? RecordedBy { get; init; }

    public bool IsComparison => Kind is CrossCheck or Constancy;

    /// <summary>(reading − reference) / reference in percent; null without both readings or with a zero reference.</summary>
    public double? PercentDifference => Reading is { } r && ReferenceReading is { } reference && reference != 0 ? (r - reference) / reference * 100 : null;

    /// <summary>"Pass", "Fail" or null when not known.</summary>
    public string? ResultText => Passed switch { true => "Pass", false => "Fail", _ => null };

    /// <summary>
    /// The log line seen from <paramref name="instrumentId"/>: "Cross-check with RadEye B: 10.2 vs 10.0 µSv/h (+2.0 %), Pass",
    /// "Constancy: 101.5 nC vs 100 nC (+1.5 %), Pass", "Leak test: Pass · next due 2027-06-01".
    /// </summary>
    public string SummaryFor(int instrumentId)
    {
        var c = CultureInfo.CurrentCulture;
        string N(double d) => TestInstrument.FormatNumber(d);
        var parts = new List<string>();
        var reversed = Kind == CrossCheck && OtherInstrumentId == instrumentId && InstrumentId != instrumentId;
        var mine = reversed ? ReferenceReading : Reading;
        var theirs = reversed ? Reading : ReferenceReading;
        var head = Kind == CrossCheck
            ? $"Cross-check with {(reversed ? "the other instrument" : OtherInstrumentName ?? "another instrument")}"
            : Kind;
        if (mine is { } m && theirs is { } t)
        {
            var diff = t != 0 ? (m - t) / t * 100 : (double?)null;
            parts.Add($"{N(m)} vs {N(t)} {Unit}".TrimEnd() + (diff is { } d ? $" ({CheckSourceConstancy.FormatPercent(d)})" : string.Empty));
        }
        else if (Reading is { } only) parts.Add($"{N(only)} {Unit}".TrimEnd());

        if (ResultText is { } result) parts.Add(result);
        var text = parts.Count == 0 ? head : $"{head}: {string.Join(", ", parts)}";
        if (NextDue is { } next) text += $" · next due {next.ToIsoDay()}";
        return text;
    }

    /// <summary>"2026-12-01 · Ann Lee".</summary>
    public string DateText => EntryDate.ToIsoDay() + (string.IsNullOrWhiteSpace(RecordedBy) ? string.Empty : $" · {RecordedBy}");
}

/// <summary>A next-due date from the log ("Leak test due 2027-06-01"), with whether it has passed.</summary>
public sealed record InstrumentLogDue(string Kind, DateTime Due, bool IsOverdue)
{
    public string Text => IsOverdue ? $"{Kind} overdue since {Due.ToIsoDay()}" : $"{Kind} due {Due.ToIsoDay()}";
}

/// <summary>Reads and records instrument log entries (<see cref="InstrumentLogEntry"/>).</summary>
public static class InstrumentLog
{
    /// <summary>The tolerance of a cross-check or constancy reading when none is set: ± 5 %.</summary>
    public const double DefaultTolerancePercent = 5;

    private const string Entity = "InstrumentLogEntry";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS InstrumentLogEntries (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   InstrumentID  INTEGER NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   EntryDate  TEXT NOT NULL,
                                   Reading  REAL,
                                   ReferenceReading  REAL,
                                   Unit  TEXT,
                                   OtherInstrumentID  INTEGER,
                                   OtherInstrumentName  TEXT,
                                   TolerancePercent  REAL,
                                   Passed  INTEGER,
                                   NextDue  TEXT,
                                   Notes  TEXT,
                                   RecordedBy  TEXT,
                                   CreatedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_InstrumentLogEntries_Instrument ON InstrumentLogEntries(InstrumentID);
                               """);
    }

    private const string Columns =
        "ID, InstrumentID, Kind, EntryDate, Reading, ReferenceReading, Unit, OtherInstrumentID, OtherInstrumentName, TolerancePercent, Passed, NextDue, Notes, RecordedBy";

    private static InstrumentLogEntry Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), InstrumentId = r.Int(1) ?? 0, Kind = r.Str(2) ?? InstrumentLogEntry.Service, EntryDate = r.Date(3) ?? DateTime.MinValue,
        Reading = r.Real(4), ReferenceReading = r.Real(5), Unit = r.Str(6), OtherInstrumentId = r.Int(7), OtherInstrumentName = r.Str(8),
        TolerancePercent = r.Real(9), Passed = r.Bool(10), NextDue = r.Date(11), Notes = r.Str(12), RecordedBy = r.Str(13)
    };

    /// <summary>The instrument's entries, its cross-checks as the second instrument included, newest first.</summary>
    public static List<InstrumentLogEntry> Of(int instrumentId) =>
        Db.Query($"SELECT {Columns} FROM InstrumentLogEntries WHERE InstrumentID = $id OR OtherInstrumentID = $id ORDER BY EntryDate DESC, ID DESC",
            Read, ("$id", instrumentId));

    /// <summary>Every entry (the Calibration Due lists of the page), newest first.</summary>
    public static List<InstrumentLogEntry> All() =>
        Db.Query($"SELECT {Columns} FROM InstrumentLogEntries ORDER BY EntryDate DESC, ID DESC", Read);

    /// <summary>Pass when |difference| ≤ tolerance; null without both readings.</summary>
    public static bool? Evaluate(double? reading, double? reference, double? tolerancePercent)
    {
        if (reading is not { } r || reference is not { } reference2 || reference2 == 0) return null;
        return Math.Abs((r - reference2) / reference2 * 100) <= (tolerancePercent ?? DefaultTolerancePercent) + 1e-9;
    }

    /// <summary>What is wrong with an entry before it is recorded, or null.</summary>
    public static string? Problem(InstrumentLogEntry entry)
    {
        if (!InstrumentLogEntry.Kinds.Contains(entry.Kind)) return $"Unknown log entry kind '{entry.Kind}'.";
        if (entry.EntryDate == default) return "Enter the date.";
        if (entry.NextDue is { } next && next.Date < entry.EntryDate.Date) return "The next due date is before the entry's date.";
        if (entry.TolerancePercent is { } tol && tol <= 0) return "The tolerance must be greater than zero.";
        if (entry.Kind == InstrumentLogEntry.CrossCheck)
        {
            if (entry.OtherInstrumentId is null) return "Choose the second instrument of the cross-check.";
            if (entry.OtherInstrumentId == entry.InstrumentId) return "Choose a different instrument to cross-check with.";
            if (entry.Reading is null || entry.ReferenceReading is null) return "Enter both readings of the cross-check.";
        }

        if (entry.Kind == InstrumentLogEntry.Constancy && (entry.Reading is null || entry.ReferenceReading is null))
            return "Enter the reading; the instrument needs a constancy reference (Edit) to compare it with.";
        if (entry.IsComparison && entry.ReferenceReading == 0) return "The reference reading can't be zero.";
        return null;
    }

    /// <summary>Records an entry (a cross-check or constancy reading gets Pass or Fail from its readings), audited.</summary>
    public static InstrumentLogEntry Record(InstrumentLogEntry entry)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(entry) is { } problem) throw new ArgumentException(problem);
        var stored = entry with
        {
            EntryDate = entry.EntryDate.Date, NextDue = entry.NextDue?.Date, Unit = entry.Unit.NullIfBlank(), Notes = entry.Notes.NullIfBlank(),
            TolerancePercent = entry.IsComparison ? entry.TolerancePercent ?? DefaultTolerancePercent : entry.TolerancePercent,
            Passed = entry.IsComparison ? Evaluate(entry.Reading, entry.ReferenceReading, entry.TolerancePercent) : entry.Passed,
            RecordedBy = entry.RecordedBy ?? GlobalConfig.currentUser?.DisplayName
        };
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var name = Db.Query(transaction, "SELECT Name FROM TestInstruments WHERE ID = $id", r => r.Str(0), ("$id", stored.InstrumentId)).FirstOrDefault()
                   ?? throw new InvalidOperationException("This instrument no longer exists, so the entry was not recorded.");
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO InstrumentLogEntries (InstrumentID, Kind, EntryDate, Reading, ReferenceReading, Unit, OtherInstrumentID,
                                                 OtherInstrumentName, TolerancePercent, Passed, NextDue, Notes, RecordedBy, CreatedDate)
                                             VALUES ($i, $kind, $date, $reading, $ref, $unit, $other, $otherName, $tol, $passed, $next, $notes, $by, $created)
                                             """,
            ("$i", stored.InstrumentId), ("$kind", stored.Kind), ("$date", stored.EntryDate), ("$reading", stored.Reading),
            ("$ref", stored.ReferenceReading), ("$unit", stored.Unit), ("$other", stored.OtherInstrumentId), ("$otherName", stored.OtherInstrumentName),
            ("$tol", stored.TolerancePercent), ("$passed", stored.Passed), ("$next", stored.NextDue), ("$notes", stored.Notes),
            ("$by", stored.RecordedBy), ("$created", DateTime.UtcNow));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Kind", null,
            $"{name}: {stored.Kind} {stored.EntryDate.ToIsoDay()}{(stored.ResultText is { } r ? ", " + r : string.Empty)}");
        transaction.Commit();
        return stored with { Id = id };
    }

    /// <summary>Deletes an entry (audited).</summary>
    public static void Delete(int entryId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var kind = Db.Query(transaction, "SELECT Kind || ' ' || EntryDate FROM InstrumentLogEntries WHERE ID = $id", r => r.Str(0), ("$id", entryId)).FirstOrDefault();
        Db.Execute(transaction, "DELETE FROM InstrumentLogEntries WHERE ID = $id", ("$id", entryId));
        if (kind is not null) AuditTrail.Record(transaction, Entity, entryId.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Kind", kind, null);
        transaction.Commit();
    }

    /// <summary>Removes a deleted instrument's entries, and the link from cross-checks of other instruments (inside its delete).</summary>
    internal static void ForgetInstrument(SqliteTransaction transaction, int instrumentId)
    {
        Db.Execute(transaction, "DELETE FROM InstrumentLogEntries WHERE InstrumentID = $id", ("$id", instrumentId));
        Db.Execute(transaction, "UPDATE InstrumentLogEntries SET OtherInstrumentID = NULL WHERE OtherInstrumentID = $id", ("$id", instrumentId));
    }

    /// <summary>
    /// The next-due date of each maintenance kind of the instrument (from its latest entry of that kind that has one), soonest first;
    /// overdue when it is before <paramref name="today"/>.
    /// </summary>
    public static List<InstrumentLogDue> DueDates(IEnumerable<InstrumentLogEntry> entries, int instrumentId, DateTime today) =>
        entries.Where(e => e.InstrumentId == instrumentId && InstrumentLogEntry.MaintenanceKinds.Contains(e.Kind))
            .GroupBy(e => e.Kind)
            .Select(g => g.OrderByDescending(e => e.EntryDate).ThenByDescending(e => e.Id ?? 0).First())
            .Where(e => e.NextDue is not null)
            .Select(e => new InstrumentLogDue(e.Kind, e.NextDue!.Value.Date, e.NextDue.Value.Date < today.Date))
            .OrderBy(d => d.Due)
            .ToList();

    /// <summary>The instrument's constancy readings (oldest first) as percent differences from the reference, for the sparkline.</summary>
    public static List<double> ConstancyTrend(IEnumerable<InstrumentLogEntry> entries, int instrumentId) =>
        entries.Where(e => e.InstrumentId == instrumentId && e.Kind == InstrumentLogEntry.Constancy && e.PercentDifference is not null)
            .OrderBy(e => e.EntryDate).ThenBy(e => e.Id ?? 0)
            .Select(e => e.PercentDifference!.Value).ToList();
}

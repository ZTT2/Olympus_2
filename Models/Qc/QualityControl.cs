using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Qc;

/// <summary>A routine check a technologist runs on a unit: the frequency, what is measured, and its acceptable range.</summary>
public sealed class QcCheck
{
    public const string Daily = "Daily";
    public const string Weekly = "Weekly";
    public static readonly IReadOnlyList<string> Frequencies = new[] { Daily, Weekly };

    public int? Id { get; set; }
    public int UnitId { get; set; }
    public string Frequency { get; set; } = Daily;
    public string Name { get; set; } = string.Empty;

    /// <summary>The acceptable range. Leave both blank for a check that is recorded but not judged (pass/fail is then "Recorded").</summary>
    public double? LowLimit { get; set; }
    public double? HighLimit { get; set; }
    public string? Units { get; set; }
    public DateTime CreatedDate { get; set; } = DateTime.Today;
    public bool Active { get; set; } = true;

    /// <summary>
    /// The days a daily check is done (<see cref="QcWorkingDays"/> mask, Monday to Friday by default); any other day is never
    /// due and never missed. Weekly checks ignore it and store every day.
    /// </summary>
    public int WorkingDays { get; set; } = QcWorkingDays.MondayToFriday;

    /// <summary>
    /// The check's procedure card (QC.13): how to do it, one step per line (phantom position, scan settings, ROI), shown where
    /// the value is recorded. Its reference photo is a <see cref="RecordAttachments"/> file on the check. Null when none.
    /// </summary>
    public string? Procedure { get; set; }

    /// <summary>The checklist library version the check came from (QC.06, <see cref="QcChecklistLibrary"/>); null for a check added by hand.</summary>
    public int? ChecklistVersionId { get; set; }

    /// <summary>The procedure's steps: its non-blank lines, trimmed, with a leading "1." or "-" taken off.</summary>
    public IReadOnlyList<string> ProcedureSteps => QcProcedure.Steps(Procedure);

    /// <summary>The mask as stored: the check's working days for a daily check, every day for a weekly one.</summary>
    public int StoredWorkingDays => Frequency == Daily ? WorkingDays & QcWorkingDays.EveryDay : QcWorkingDays.EveryDay;

    /// <summary>True when the day is one of the check's working days (always true for a weekly check).</summary>
    public bool IsWorkingDay(DateTime day) => QcWorkingDays.Includes(StoredWorkingDays, day.DayOfWeek);

    /// <summary>A copy with the same values (every property is a value).</summary>
    public QcCheck Copy() => (QcCheck)MemberwiseClone();

    public bool HasLimits => LowLimit is not null || HighLimit is not null;
    public string LimitText => (LowLimit, HighLimit) switch
    {
        (not null, not null) => $"{LowLimit} to {HighLimit} {Units}".Trim(),
        (not null, null) => $"at least {LowLimit} {Units}".Trim(),
        (null, not null) => $"at most {HighLimit} {Units}".Trim(),
        _ => "not judged"
    };
}

/// <summary>One performed check: when, by whom, the value, and whether it was within limits.</summary>
/// <summary>
/// One recorded check. <see cref="ReviewState"/> is null for a record staff made; for a site technologist's record (D305) it is
/// Awaiting review until a physicist reviews it, then the newest review's decision (Reviewed or Rejected, with
/// <see cref="ReviewNote"/>).
/// </summary>
public sealed record QcRecord(int Id, int CheckId, int UnitId, DateTime Performed, string? PerformedBy, double? Value, string Status, string? Notes,
    string? ReviewState = null, string? ReviewNote = null)
{
    public bool IsAwaitingReview => ReviewState == ClientWrites.AwaitingReview;
    public bool IsRejected => ReviewState == QualityControl.Rejected;
}

public enum QcDueState
{
    Due,
    Done,
    Missed,

    /// <summary>Today is not one of a daily check's working days and nothing was missed: nothing is due (N5).</summary>
    NotDue
}

/// <summary>A check's standing today: due, done, missed (its last period passed without a record), or not due (not a working day).</summary>
public sealed record QcDueItem(QcCheck Check, QcDueState State, DateTime? LastPerformed);

/// <summary>
/// What <see cref="QualityControl.StandingFor"/> read for a set of units: each unit's checklist with its standing (keyed by
/// unit id) and the records the read took in, oldest first.
/// </summary>
public sealed record QcUnitsStanding(IReadOnlyDictionary<int, List<QcDueItem>> Items, List<QcRecord> Records)
{
    /// <summary>Each unit's closed days (QC.08) from the rules' first day on.</summary>
    public ILookup<int, QcClosedRange> Closed { get; init; } = Array.Empty<QcClosedRange>().ToLookup(r => r.UnitId);
}

/// <summary>
/// Daily and weekly QC checklists for each unit. Daily checks are due on each of their working days (Monday to Friday by
/// default, <see cref="QcCheck.WorkingDays"/>) and weekly checks each Monday-to-Sunday week. A check whose last period (the
/// previous working day, or last week) passed with no record is shown as missed for the whole of its current period (today,
/// or this week), even after it is recorded again: missed wins over done (A04-16). Values outside their limits are marked
/// Fail; a check is out of limit only while it is done and the latest record of its current period failed, active checks
/// only (Q18, <see cref="QcStanding.IsOutOfLimit"/>). Records are kept (never edited away) and every change is in the audit
/// trail.
/// </summary>
public static class QualityControl
{
    public const string Pass = "Pass";
    public const string Fail = "Fail";
    public const string Recorded = "Recorded";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS QcChecks (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   Frequency  TEXT NOT NULL,
                                   Name  TEXT NOT NULL,
                                   LowLimit  REAL,
                                   HighLimit  REAL,
                                   Units  TEXT,
                                   CreatedDate  TEXT NOT NULL,
                                   Active  INTEGER NOT NULL DEFAULT 1,
                                   WorkingDays  INTEGER NOT NULL DEFAULT 127);
                               """);
        // WP-16 (N5, D128): the working days of a daily check. An older database gets the column with every day, then its
        // daily checks get Monday to Friday (N5's default); weekly checks keep every day. Only when the column is added.
        if (!Db.HasColumn(connection, "QcChecks", "WorkingDays"))
        {
            using var upgrade = Db.BeginWrite(connection);
            Db.Execute(upgrade, "ALTER TABLE QcChecks ADD COLUMN WorkingDays INTEGER NOT NULL DEFAULT 127");
            Db.Execute(upgrade, "UPDATE QcChecks SET WorkingDays = $mask WHERE Frequency = $daily",
                ("$mask", QcWorkingDays.MondayToFriday), ("$daily", QcCheck.Daily));
            upgrade.Commit();
        }

        // QC.13 (added after WorkingDays, so an older database keeps the recorded column order): the procedure card's steps; QC.06: the checklist library version the check came from.
        Db.EnsureColumns(connection, "QcChecks", ("Procedure", "TEXT"), ("ChecklistVersionID", "INTEGER"));

        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS QcRecords (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   CheckID  INTEGER NOT NULL,
                                   UnitID  INTEGER NOT NULL,
                                   PerformedDate  TEXT NOT NULL,
                                   PerformedBy  TEXT,
                                   ResultValue  REAL,
                                   Status  TEXT NOT NULL,
                                   Notes  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE INDEX IF NOT EXISTS IX_QcChecks_Unit ON QcChecks(UnitID);
                               CREATE INDEX IF NOT EXISTS IX_QcRecords_Check ON QcRecords(CheckID, PerformedDate);
                               """);
        // Site technologists' records (D305): Awaiting review, and who entered them; a physicist's review is its own row.
        Db.EnsureColumns(connection, "QcRecords", ("ReviewState", "TEXT"), ("EnteredByUserID", "INTEGER"));
        // Speed plan 2.1: the Awaiting review list (a few rows of a large table), a unit's records, and the Dashboard's QC
        // charts (counts by day and status, read from the index alone).
        Db.Execute(connection, """
                               CREATE INDEX IF NOT EXISTS IX_QcRecords_Review ON QcRecords(ReviewState) WHERE ReviewState IS NOT NULL;
                               CREATE INDEX IF NOT EXISTS IX_QcRecords_Unit ON QcRecords(UnitID, PerformedDate);
                               CREATE INDEX IF NOT EXISTS IX_QcRecords_Date ON QcRecords(PerformedDate, Status);
                               """);
        // QC.10 import marker: when and by whom Import QC history… added the record (both NULL for a record entered in Olympus).
        Db.EnsureColumns(connection, "QcRecords", ("ImportedDate", "TEXT"), ("ImportedBy", "TEXT"));
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS QcRecordReviews (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   RecordID  INTEGER NOT NULL,
                                   Decision  TEXT NOT NULL,
                                   Note  TEXT,
                                   ReviewedBy  TEXT,
                                   ReviewedDate  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_QcRecordReviews_Record ON QcRecordReviews(RecordID);
                               """);
    }

    private const string CheckColumns = "ID, UnitID, Frequency, Name, LowLimit, HighLimit, Units, CreatedDate, Active, WorkingDays, Procedure, ChecklistVersionID";

    private static QcCheck ReadCheck(SqliteDataReader r) => new()
    {
        Id = r.Int(0), UnitId = r.Int(1) ?? 0, Frequency = r.Str(2) ?? QcCheck.Daily, Name = r.Str(3) ?? string.Empty,
        LowLimit = r.Real(4), HighLimit = r.Real(5), Units = r.Str(6), CreatedDate = r.Date(7) ?? DateTime.Today,
        Active = r.Bool(8) ?? true, WorkingDays = ReadWorkingDays(r.Str(2), r.Int(9)),
        Procedure = r.Str(10), ChecklistVersionId = r.Int(11)
    };

    /// <summary>
    /// The stored mask, Monday to Friday for a daily check whose mask has no day (rows that came from sync or an import;
    /// the editor and <see cref="Problem"/> refuse such a check), every day for a weekly one.
    /// </summary>
    private static int ReadWorkingDays(string? frequency, int? stored) =>
        stored is { } mask && (mask & QcWorkingDays.EveryDay) != 0 ? mask & QcWorkingDays.EveryDay
        : frequency == QcCheck.Weekly ? QcWorkingDays.EveryDay : QcWorkingDays.MondayToFriday;

    private static QcRecord ReadRecord(SqliteDataReader r) => new(
        r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2) ?? 0, r.Date(3) ?? DateTime.MinValue, r.Str(4), r.Real(5), r.Str(6) ?? Recorded, r.Str(7),
        r.FieldCount > 8 ? r.Str(8) : null, r.FieldCount > 9 ? r.Str(9) : null);

    /// <summary>
    /// A starting checklist for a modality, from the ACR QC manuals. Limits are the ACR's where it sets one; checks whose
    /// limit is a baseline or a vendor figure are recorded unjudged until the physicist sets the limit.
    /// </summary>
    public static IReadOnlyList<QcCheck> StandardChecks(string? modality)
    {
        QcCheck C(string frequency, string name, double? low, double? high, string? units) =>
            new() { Frequency = frequency, Name = name, LowLimit = low, HighLimit = high, Units = units };

        if (Modalities.Is(modality, Modalities.CT))
            return new[]
            {
                C(QcCheck.Daily, "Water phantom: mean CT number", -7, 7, "HU"),
                C(QcCheck.Daily, "Water phantom: noise (SD)", null, null, "HU"),
                C(QcCheck.Daily, "Artifacts seen (0 = none, 1 = yes)", null, 0, null),
            };
        if (Modalities.Is(modality, Modalities.MammoRoom) || Modalities.Is(modality, Modalities.MammoStereotactic))
            return new[]
            {
                C(QcCheck.Weekly, "ACR phantom: fibers", 2, null, "score"),
                C(QcCheck.Weekly, "ACR phantom: speck groups", 3, null, "score"),
                C(QcCheck.Weekly, "ACR phantom: masses", 2, null, "score"),
            };
        if (Modalities.Is(modality, Modalities.MRI))
            return new[]
            {
                C(QcCheck.Weekly, "Centre frequency", null, null, "Hz"),
                C(QcCheck.Weekly, "Transmitter gain or attenuation", null, null, null),
                C(QcCheck.Weekly, "ACR phantom: diameter (190 mm)", 188, 192, "mm"),
            };
        if (Modalities.Is(modality, Modalities.NMGammaCamera))
            return new[]
            {
                C(QcCheck.Daily, "Flood uniformity: integral (CFOV)", null, null, "%"),
                C(QcCheck.Daily, "Energy peak within window (1 = yes)", 1, null, null),
            };
        if (Modalities.Is(modality, Modalities.NMPET))
            return new[] { C(QcCheck.Daily, "Daily QC scan passed (1 = yes)", 1, null, null) };
        return Array.Empty<QcCheck>();
    }

    /// <summary>The message for a daily check with no working day ticked (it would never be due).</summary>
    public const string NoWorkingDays = "Choose at least one working day.";

    /// <summary>Why a check can't be saved, or null when it is valid.</summary>
    public static string? Problem(QcCheck check)
    {
        if (string.IsNullOrWhiteSpace(check.Name)) return "Name the check, for example \"CT water phantom: CT number\".";
        if (!QcCheck.Frequencies.Contains(check.Frequency)) return "Choose Daily or Weekly.";
        if (check.LowLimit is { } low && check.HighLimit is { } high && low > high) return "The lower limit is above the upper limit.";
        if (check.StoredWorkingDays == 0) return NoWorkingDays;
        return null;
    }

    /// <summary>Adds a check to a unit's checklist.</summary>
    public static int AddCheck(QcCheck check)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(check) is { } problem) throw new ArgumentException(problem, nameof(check));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        check.Id = (int)Db.Insert(transaction, """
                                INSERT INTO QcChecks (UnitID, Frequency, Name, LowLimit, HighLimit, Units, CreatedDate, Active, WorkingDays, Procedure, ChecklistVersionID)
                                VALUES ($u, $f, $n, $lo, $hi, $units, $created, 1, $days, $proc, $ver)
                                """,
            ("$proc", QcProcedure.Clean(check.Procedure)), ("$ver", check.ChecklistVersionId), ("$days", check.StoredWorkingDays), ("$u", check.UnitId), ("$f", check.Frequency), ("$n", check.Name.Trim()), ("$lo", check.LowLimit), ("$hi", check.HighLimit),
            ("$units", check.Units.NullIfBlank()), ("$created", check.CreatedDate.Date));
        AuditTrail.Record(transaction, "QcCheck", check.Id.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
            "Name", null, check.Name.Trim());
        transaction.Commit();
        return check.Id.Value;
    }

    /// <summary>Adds several checks to a unit's checklist in one transaction: all of them are stored, or none (a refused one stores nothing).</summary>
    public static void AddChecks(IReadOnlyList<QcCheck> checks)
    {
        ClientAccess.EnsureCanEdit();
        foreach (var check in checks)
            if (Problem(check) is { } problem) throw new ArgumentException(problem, nameof(checks));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var ids = new List<int>(checks.Count);
        foreach (var check in checks)
        {
            var id = (int)Db.Insert(transaction, """
                                INSERT INTO QcChecks (UnitID, Frequency, Name, LowLimit, HighLimit, Units, CreatedDate, Active, WorkingDays, Procedure, ChecklistVersionID)
                                VALUES ($u, $f, $n, $lo, $hi, $units, $created, 1, $days, $proc, $ver)
                                """,
                ("$proc", QcProcedure.Clean(check.Procedure)), ("$ver", check.ChecklistVersionId), ("$days", check.StoredWorkingDays), ("$u", check.UnitId), ("$f", check.Frequency), ("$n", check.Name.Trim()), ("$lo", check.LowLimit), ("$hi", check.HighLimit),
                ("$units", string.IsNullOrWhiteSpace(check.Units) ? null : check.Units.Trim()), ("$created", check.CreatedDate.Date));
            AuditTrail.Record(transaction, "QcCheck", id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Name", null, check.Name.Trim());
            ids.Add(id);
        }

        transaction.Commit();
        for (var i = 0; i < checks.Count; i++) checks[i].Id = ids[i];
    }

    /// <summary>Changes a check's name, frequency or limits. Its history is kept as recorded.</summary>
    public static void UpdateCheck(QcCheck check)
    {
        ClientAccess.EnsureCanEdit();
        if (check.Id is not { } id) throw new ArgumentException("That check hasn't been saved yet.", nameof(check));
        if (Problem(check) is { } problem) throw new ArgumentException(problem, nameof(check));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        // Read inside the write transaction, so the check can't be deleted or changed between this read and the update.
        var before = Db.Query(transaction, $"SELECT {CheckColumns} FROM QcChecks WHERE ID = $id", ReadCheck, ("$id", id)).FirstOrDefault()
                     ?? throw new InvalidOperationException("That check no longer exists.");
        Db.Execute(transaction, """
                                UPDATE QcChecks SET Frequency = $f, Name = $n, LowLimit = $lo, HighLimit = $hi, Units = $units, WorkingDays = $days,
                                                    Procedure = $proc, ChecklistVersionID = $ver
                                WHERE ID = $id
                                """,
            ("$proc", QcProcedure.Clean(check.Procedure)), ("$ver", check.ChecklistVersionId), ("$days", check.StoredWorkingDays), ("$f", check.Frequency), ("$n", check.Name.Trim()), ("$lo", check.LowLimit), ("$hi", check.HighLimit),
            ("$units", check.Units.NullIfBlank()), ("$id", id));
        AuditTrail.RecordChanges(transaction, "QcCheck", id.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
        {
            ("Name", before.Name, check.Name.Trim()),
            ("Frequency", before.Frequency, check.Frequency),
            ("LowLimit", before.LowLimit?.ToString("R", CultureInfo.InvariantCulture), check.LowLimit?.ToString("R", CultureInfo.InvariantCulture)),
            ("HighLimit", before.HighLimit?.ToString("R", CultureInfo.InvariantCulture), check.HighLimit?.ToString("R", CultureInfo.InvariantCulture)),
            ("Units", before.Units, check.Units.NullIfBlank()),
            ("WorkingDays", QcWorkingDays.Text(before.StoredWorkingDays), QcWorkingDays.Text(check.StoredWorkingDays)),
            ("Procedure", QcProcedure.Clean(before.Procedure), QcProcedure.Clean(check.Procedure)),
            ("ChecklistVersionID", before.ChecklistVersionId?.ToString(CultureInfo.InvariantCulture),
                check.ChecklistVersionId?.ToString(CultureInfo.InvariantCulture)),
        });
        transaction.Commit();
    }

    /// <summary>
    /// Removes a unit's QC records and checks inside the unit's own deletion, with a Deleted audit row for each (the
    /// shape of their Created rows: a record's value, a check's name).
    /// </summary>
    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId)
    {
        foreach (var (id, value) in Db.Query(transaction, "SELECT ID, ResultValue FROM QcRecords WHERE UnitID = $u",
                     r => (r.GetInt32(0), r.Real(1)), ("$u", unitId)))
            AuditTrail.Record(transaction, "QcRecord", id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted,
                "Value", value?.ToString("R", CultureInfo.InvariantCulture) ?? "(none)", null);
        foreach (var (id, name) in Db.Query(transaction, "SELECT ID, Name FROM QcChecks WHERE UnitID = $u",
                     r => (r.GetInt32(0), r.Str(1)), ("$u", unitId)))
            AuditTrail.Record(transaction, "QcCheck", id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Name", name, null);
        // The follow-ups logged from the unit's QC values (QC-05) go with them.
        Testing.TestIssues.RecordDeleted(transaction, "QcRecordID IN (SELECT ID FROM QcRecords WHERE UnitID = $u)", ("$u", unitId));
        Db.Execute(transaction, "DELETE FROM TestIssues WHERE QcRecordID IN (SELECT ID FROM QcRecords WHERE UnitID = $u)", ("$u", unitId));
        Db.Execute(transaction, "DELETE FROM QcRecords WHERE UnitID = $u", ("$u", unitId));
        Db.Execute(transaction, "DELETE FROM QcChecks WHERE UnitID = $u", ("$u", unitId));
    }

    /// <summary>Takes a check off the checklist. Its records stay, so past performance is still shown.</summary>
    public static void Retire(int checkId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        // A missing or already retired check changes nothing, so nothing is audited either.
        if (Db.Execute(transaction, "UPDATE QcChecks SET Active = 0 WHERE ID = $id AND Active = 1", ("$id", checkId)) == 0) return;
        AuditTrail.Record(transaction, "QcCheck", checkId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            "Active", "Yes", "No");
        transaction.Commit();
    }

    /// <summary>The unit's checks (active ones unless <paramref name="includeRetired"/> is set), daily first.</summary>
    public static List<QcCheck> ChecksFor(int unitId, bool includeRetired = false)
    {
        var active = includeRetired ? "" : " AND Active = 1";
        return Db.Query($"SELECT {CheckColumns} FROM QcChecks WHERE UnitID = $u{active} ORDER BY Frequency DESC, Name COLLATE NOCASE",
            ReadCheck, ("$u", unitId));
    }

    /// <summary>Pass or Fail against the check's limits. A check without limits is "Recorded".</summary>
    public static string Evaluate(QcCheck check, double? value)
    {
        if (!check.HasLimits || value is not { } v) return Recorded;
        var within = (check.LowLimit is not { } low || v >= low) && (check.HighLimit is not { } high || v <= high);
        return within ? Pass : Fail;
    }

    /// <summary>
    /// Records a performed check. The status is worked out from the value and the check's limits. Staff records are as they
    /// always were; a site technologist's client account (D305) may record only a daily or weekly check of its own sites' units,
    /// and its record is Awaiting review until a physicist reviews it.
    /// </summary>
    public static QcRecord Record(int checkId, DateTime performed, double? value, string? performedBy, string? notes = null)
    {
        if (!ClientAccess.IsClient(GlobalConfig.currentUser)) ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        var check = Db.Query(connection, $"SELECT {CheckColumns} FROM QcChecks WHERE ID = $id", ReadCheck, ("$id", checkId)).FirstOrDefault()
                    ?? throw new InvalidOperationException("That check no longer exists.");
        if (!check.Active) throw new InvalidOperationException("That check has been retired, so a value can't be recorded for it.");
        if (performed.Date > DateTime.Today) throw new ArgumentException("A check can't be recorded for a future date.", nameof(performed));
        var status = Evaluate(check, value);
        using var transaction = Db.BeginWrite(connection);
        // A client account: a technologist of the unit's site, checked in the transaction (the guard runs before anything is written).
        var technologist = ClientAccess.IsClient(GlobalConfig.currentUser)
            ? ClientAccess.EnsureClientOfSite(transaction, ClientAccess.SiteOfUnit(transaction, check.UnitId), technologist: true)
            : null;
        if (technologist is not null) ClientAccess.EnsureInArea(transaction, technologist, check.UnitId);   // Q77
        var review = technologist is null ? null : ClientWrites.AwaitingReview;
        // A technologist's record names the signed-in account, as the sync service sets it (D305); staff may name who did it.
        var by = technologist?.DisplayName ?? (string.IsNullOrWhiteSpace(performedBy) ? AuditTrail.CurrentUserName : performedBy.Trim());
        var id = (int)Db.Insert(transaction, """
                                INSERT INTO QcRecords (CheckID, UnitID, PerformedDate, PerformedBy, ResultValue, Status, Notes, ReviewState, EnteredByUserID)
                                VALUES ($c, $u, $d, $by, $v, $s, $n, $review, $entered)
                                """,
            ("$c", checkId), ("$u", check.UnitId), ("$d", performed.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("$by", by), ("$v", value), ("$s", status), ("$n", notes.NullIfBlank()), ("$review", review), ("$entered", technologist?.UserId));
        AuditTrail.Record(transaction, "QcRecord", id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
            "Value", null, value?.ToString("R", CultureInfo.InvariantCulture) ?? "(none)");
        transaction.Commit();
        return new QcRecord(id, checkId, check.UnitId, performed.Date, by, value, status, notes, review);
    }

    public const string Reviewed = "Reviewed";
    public const string Rejected = "Rejected";

    /// <summary>
    /// A physicist reviews a site technologist's QC record (D305): Reviewed, or Rejected with a note. Each review is its own row
    /// (a QC record is append-only); the newest counts. Only a record that came from a technologist is reviewed.
    /// </summary>
    public static void Review(int recordId, string decision, string? note, DateTime now) => ReviewAll([recordId], decision, note, now);

    /// <summary>Reviews several technologists' records at once with the same decision and note (the QC page's Awaiting review tab, QC-03): all or none.</summary>
    public static void ReviewAll(IReadOnlyCollection<int> recordIds, string decision, string? note, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        if (decision is not (Reviewed or Rejected)) throw new ArgumentException("Choose Reviewed or Rejected.", nameof(decision));
        if (decision == Rejected && string.IsNullOrWhiteSpace(note)) throw new ArgumentException("Say why the record is rejected.", nameof(note));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var recordId in recordIds)
        {
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM QcRecords WHERE ID = $id AND ReviewState IS NOT NULL", ("$id", recordId)) == 0)
                throw new InvalidOperationException("Only a QC record a site technologist entered is reviewed.");
            Db.Insert(transaction, """
                                   INSERT INTO QcRecordReviews (RecordID, Decision, Note, ReviewedBy, ReviewedDate) VALUES ($r, $d, $n, $by, $at)
                                   """, ("$r", recordId), ("$d", decision), ("$n", note.NullIfBlank()), ("$by", AuditTrail.CurrentUserName),
                ("$at", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
            AuditTrail.Record(transaction, "QcRecord", recordId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Review", null,
                string.IsNullOrWhiteSpace(note) ? decision : $"{decision}: {note.Trim()}");
        }

        transaction.Commit();
    }

    /// <summary>The Monday that starts the week containing the date.</summary>
    public static DateTime StartOfWeek(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>
    /// Each active check's standing on the given day (<see cref="QcStanding.Evaluate"/>), daily and weekly in the order of
    /// <see cref="ChecksFor"/>. A daily check is missed when its previous working day had no record (from the day the check
    /// was added), and not due on a day that is not a working day. A weekly check is missed when last week had no record.
    /// </summary>
    public static List<QcDueItem> DueFor(int unitId, DateTime today) =>
        StandingFor(new[] { unitId }, today, today, withUnitRecords: false).Items[unitId];

    private const string RecordColumns = "ID, CheckID, UnitID, PerformedDate, PerformedBy, ResultValue, Status, Notes";

    /// <summary>The units' closed ranges (QC.08) that end on or after <paramref name="from"/>.</summary>
    private static ILookup<int, QcClosedRange> ClosedRanges(Microsoft.Data.Sqlite.SqliteConnection connection, IReadOnlyCollection<int> unitIds, DateTime from)
    {
        if (unitIds.Count == 0) return Array.Empty<QcClosedRange>().ToLookup(r => r.UnitId);
        var ids = string.Join(",", unitIds.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query(connection, $"SELECT ID, UnitID, FromDate, ToDate, Kind, Note FROM QcClosedDays WHERE UnitID IN ({ids}) AND ToDate >= $from",
                r => new QcClosedRange(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Date(2) ?? DateTime.MinValue, r.Date(3) ?? DateTime.MinValue, r.Str(4) ?? QcClosedRange.Down, r.Str(5)),
                ("$from", from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))
            .ToLookup(r => r.UnitId);
    }

    /// <summary>The recorded days plus the closed days before <paramref name="today"/> (closed days count as covered, QC.08).</summary>
    public static HashSet<DateTime> WithClosed(IEnumerable<DateTime> recorded, IEnumerable<QcClosedRange> closed, DateTime from, DateTime today)
    {
        var days = recorded.ToHashSet();
        days.UnionWith(QcUnitStatus.Days(closed, from, today.Date.AddDays(-1)));
        return days;
    }

    /// <summary>
    /// Each unit's active checks with their standing on <paramref name="today"/> (as <see cref="DueFor"/>, one list per unit,
    /// empty for a unit without checks), plus every record of those units and checks performed on or after
    /// <paramref name="recordsFrom"/> (or the rules' own first day, <see cref="QcStanding.WindowStart"/>, when earlier), oldest
    /// first, with no upper bound and retired checks' records included. Four queries whatever the number of units: the
    /// checks, the records, each check's last performed day (WP-23, A04-11) and the units' closed days (QC.08). No query for no units. Without
    /// <paramref name="withUnitRecords"/> only the records of the units' checks are read (all the due rules need; the
    /// check index serves it, where the units' records need a scan).
    /// </summary>
    public static QcUnitsStanding StandingFor(IReadOnlyCollection<int> unitIds, DateTime today, DateTime recordsFrom, bool withUnitRecords = true)
    {
        var day = today.Date;
        var items = unitIds.Distinct().ToDictionary(id => id, _ => new List<QcDueItem>());
        if (items.Count == 0) return new QcUnitsStanding(items, new List<QcRecord>());

        var windowStart = QcStanding.WindowStart(day);
        var from = recordsFrom.Date < windowStart ? recordsFrom.Date : windowStart;
        var units = string.Join(",", items.Keys.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        using var connection = Db.Open();
        var checks = Db.Query(connection,
            $"SELECT {CheckColumns} FROM QcChecks WHERE UnitID IN ({units}) AND Active = 1 ORDER BY UnitID, Frequency DESC, Name COLLATE NOCASE",
            ReadCheck);
        // A record counts for its check (the due rules) and for its unit (the grid, out of limit): both are read when asked.
        // The QC page's read (with the units' records) also takes each technologist record's review state, as History
        // does, so the day grid can mark the values waiting for review (DQC-06).
        var unitArm = withUnitRecords ? $"q.UnitID IN ({units}) OR " : "";
        var review = withUnitRecords
            ? ", COALESCE(r.Decision, q.ReviewState), r.Note FROM QcRecords q LEFT JOIN QcRecordReviews r ON r.ID = (SELECT MAX(x.ID) FROM QcRecordReviews x WHERE x.RecordID = q.ID)"
            : " FROM QcRecords q";
        var records = Db.Query(connection, $"""
                                            SELECT q.ID, q.CheckID, q.UnitID, q.PerformedDate, q.PerformedBy, q.ResultValue, q.Status, q.Notes{review}
                                            WHERE q.PerformedDate >= $from
                                              AND ({unitArm}q.CheckID IN (SELECT ID FROM QcChecks WHERE UnitID IN ({units})))
                                            ORDER BY q.PerformedDate, q.ID
                                            """,
            ReadRecord, ("$from", from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        var last = Db.Query(connection, $"""
                                         SELECT c.ID, (SELECT MAX(q.PerformedDate) FROM QcRecords q WHERE q.CheckID = c.ID)
                                         FROM QcChecks c WHERE c.UnitID IN ({units}) AND c.Active = 1
                                         """,
                r => (CheckId: r.Int(0) ?? 0, Day: r.Str(1)))
            .ToDictionary(x => x.CheckId,
                x => DateTime.TryParse(x.Day, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null);

        var days = records.Where(r => r.Performed.Date >= windowStart).ToLookup(r => r.CheckId, r => r.Performed.Date);
        // QC.08: a unit's closed days before today count as covered, so its daily checks are not missed then.
        var closed = ClosedRanges(connection, items.Keys, windowStart);
        foreach (var check in checks)
        {
            var id = check.Id ?? 0;
            var state = QcStanding.Evaluate(check, WithClosed(days[id], closed[check.UnitId], windowStart, day), day);
            items[check.UnitId].Add(new QcDueItem(check, state, last.GetValueOrDefault(id)));
        }

        return new QcUnitsStanding(items, records) { Closed = closed };
    }

    /// <summary>
    /// Counts across every active check (for the dashboard), read in two queries: checks due today or this week and not
    /// yet done, checks missed in their last period, and checks out of limit (Q18: done, and the latest record of the current
    /// period failed; <see cref="QcStanding.IsOutOfLimit"/>, the QC page's rule).
    /// </summary>
    /// <param name="units">Only the checks of these units; null for every unit.</param>
    public static (int Due, int Missed, int OutOfLimit) Summary(DateTime today, IReadOnlySet<int>? units = null)
    {
        var day = today.Date;
        var since = QcStanding.WindowStart(day);
        using var connection = Db.Open();
        var checks = Db.Query(connection, $"SELECT {CheckColumns} FROM QcChecks WHERE Active = 1 AND {LiveRecords.UnitId("UnitID")}", ReadCheck)
            .Where(c => units is null || units.Contains(c.UnitId)).ToList();
        var records = Db.Query(connection, $"SELECT {RecordColumns} FROM QcRecords WHERE PerformedDate >= $s", ReadRecord,
            ("$s", since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        var byCheck = records.ToLookup(r => r.CheckId);
        var closed = ClosedRanges(connection, checks.Select(c => c.UnitId).Distinct().ToList(), since);
        int due = 0, missed = 0, outOfLimit = 0;
        foreach (var check in checks)
        {
            var mine = byCheck[check.Id ?? 0];
            var item = new QcDueItem(check, QcStanding.Evaluate(check, WithClosed(mine.Select(r => r.Performed.Date), closed[check.UnitId], since, day), day), null);
            if (item.State == QcDueState.Missed) missed++;
            else if (item.State == QcDueState.Due) due++;
            else if (QcStanding.IsOutOfLimit(item, mine, day)) outOfLimit++;
        }

        return (due, missed, outOfLimit);
    }

    /// <summary>
    /// The day a daily check's missed rule looks at: its last working day before <paramref name="day"/>, or null when that
    /// day is before the check was added (or the check has no working day).
    /// </summary>
    public static DateTime? PreviousDay(QcCheck check, DateTime day) =>
        QcWorkingDays.PreviousWorkingDay(check.StoredWorkingDays, day) is { } previous && previous >= check.CreatedDate.Date ? previous : null;

    /// <summary>Every record of a check, oldest first (used for trends), with a technologist's record's review state (D305).</summary>
    public static List<QcRecord> History(int checkId) =>
        Db.Query("""
                 SELECT q.ID, q.CheckID, q.UnitID, q.PerformedDate, q.PerformedBy, q.ResultValue, q.Status, q.Notes,
                        COALESCE(r.Decision, q.ReviewState), r.Note
                 FROM QcRecords q
                 LEFT JOIN QcRecordReviews r ON r.ID = (SELECT MAX(x.ID) FROM QcRecordReviews x WHERE x.RecordID = q.ID)
                 WHERE q.CheckID = $c ORDER BY q.PerformedDate, q.ID
                 """, ReadRecord, ("$c", checkId));

    /// <summary>How many records of the site's units (every site when null) wait for a physicist's review.</summary>
    public static int AwaitingReviewCount(int? siteId)
    {
        using var connection = Db.Open();
        if (!Db.HasColumn(connection, "QcRecords", "ReviewState")) return 0;
        return (int)Db.ScalarLong(connection, $"""
                                              SELECT COUNT(*) FROM QcRecords q
                                              WHERE q.ReviewState = $a AND {LiveRecords.UnitId("q.UnitID")} AND NOT EXISTS (SELECT 1 FROM QcRecordReviews x WHERE x.RecordID = q.ID)
                                                AND ($s IS NULL OR q.UnitID IN (SELECT ID FROM Units WHERE CAST(SiteID AS INTEGER) = $s))
                                              """, ("$a", ClientWrites.AwaitingReview), ("$s", siteId));
    }

    /// <summary>
    /// Every record of the site's units performed on or after <paramref name="fromInclusive"/> and before
    /// <paramref name="toExclusive"/>, oldest first, in one read (the QC page's day grid draws its marks from it, so it
    /// needs no query per check or per day). Records of retired checks are included; the caller keeps the ones it shows.
    /// </summary>
    public static List<QcRecord> RecordsForSite(int siteId, DateTime fromInclusive, DateTime toExclusive) =>
        Db.Query("""
                 SELECT ID, CheckID, UnitID, PerformedDate, PerformedBy, ResultValue, Status, Notes FROM QcRecords
                 WHERE UnitID IN (SELECT ID FROM Units WHERE CAST(SiteID AS INTEGER) = $s)
                   AND PerformedDate >= $from AND PerformedDate < $to
                 ORDER BY PerformedDate, ID
                 """,
            ReadRecord, ("$s", siteId), ("$from", fromInclusive.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("$to", toExclusive.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

    /// <summary>Records marked Fail for a unit since the given day, newest first (for the dashboard).</summary>
    public static List<QcRecord> OutOfLimit(int unitId, DateTime since) =>
        Db.Query("SELECT ID, CheckID, UnitID, PerformedDate, PerformedBy, ResultValue, Status, Notes FROM QcRecords WHERE UnitID = $u AND Status = 'Fail' AND PerformedDate >= $s ORDER BY PerformedDate DESC, ID DESC",
            ReadRecord, ("$u", unitId), ("$s", since.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

    /// <summary>
    /// Records of active daily checks marked Fail on or after the given day, every unit, newest first, each with its check's name
    /// (the notification centre's "QC out of limit" group).
    /// </summary>
    public static List<QcFailedRecord> DailyOutOfLimitSince(DateTime since) =>
        Db.Query("""
                 SELECT r.ID, r.CheckID, r.UnitID, r.PerformedDate, r.PerformedBy, r.ResultValue, r.Status, r.Notes, c.Name
                 FROM QcRecords r JOIN QcChecks c ON c.ID = r.CheckID
                 WHERE r.Status = 'Fail' AND c.Frequency = 'Daily' AND c.Active = 1 AND r.PerformedDate >= $s
                 ORDER BY r.PerformedDate DESC, r.ID DESC
                 """,
            r => new QcFailedRecord(ReadRecord(r), r.Str(8) ?? string.Empty),
            ("$s", since.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
}

/// <summary>A QC record marked Fail and the name of its check (<see cref="QualityControl.DailyOutOfLimitSince"/>).</summary>
public sealed record QcFailedRecord(QcRecord Record, string CheckName);

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Records;

/// <summary>
/// One legal hold (B3.28): a site, a unit or one record that the record retention schedule must leave alone while the hold is in place,
/// with the reason and who placed it. Exactly one of the three targets is set. A released hold is kept, with who released it and when.
/// </summary>
public sealed record LegalHold(int Id, int? SiteId, int? UnitId, string? RecordType, string? RecordUid, string Reason, string? PlacedBy, DateTime? PlacedDate,
    string Target, DateTime? ReleasedDate = null, string? ReleasedBy = null, string? ReleaseReason = null)
{
    /// <summary>"Site: Providence Imaging · Litigation 2026-14 · placed by admin on 12 Dec 2026", and for a released hold who released it, when and why.</summary>
    public string Text => $"{Target} · {Reason}" + (PlacedBy is null ? "" : $" · placed by {PlacedBy}") + (PlacedDate is { } d ? $" on {Day(d)}" : "") +
                          (ReleasedDate is { } r ? $" · released{(ReleasedBy is null ? "" : " by " + ReleasedBy)} on {Day(r)}{(ReleaseReason is null ? "" : ": " + ReleaseReason)}" : "");

    private static string Day(DateTime day) => day.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
}

/// <summary>
/// Legal holds (B3.28; table <c>LegalHolds</c>, synced, staff only, administrator-only writes here and on the sync service). A hold
/// on a site covers every record of the site and its units; a hold on a unit every record of the unit; a hold on a record that
/// record only (by its sync Uid, so it holds on every computer); a hold on an unsigned test also covers its image series. The retention
/// schedule never proposes, archives or deletes a held record, and checks the holds again just before each change
/// (<see cref="RecordRetention.Apply"/>). The ordinary deletes of a test, a dose report, an image series, a unit and a site refuse
/// a held record too (<see cref="EnsureNotHeld"/>), and so does the sync service for every account.
/// </summary>
public static class LegalHolds
{
    public const string Table = "LegalHolds", Entity = "LegalHold";
    public const int MaxReasonLength = 500;
    private const string Who = "Only an administrator can place or release a legal hold.";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS LegalHolds (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER,
                                   UnitID  INTEGER,
                                   RecordType  TEXT,
                                   RecordUid  TEXT,
                                   Reason  TEXT NOT NULL,
                                   PlacedBy  TEXT,
                                   PlacedDate  TEXT,
                                   ReleasedDate  TEXT,
                                   ReleasedBy  TEXT,
                                   ReleaseReason  TEXT);
                               """);
        if (!Db.HasColumn(connection, Table, "ReleaseReason")) Db.Execute(connection, "ALTER TABLE LegalHolds ADD COLUMN ReleaseReason TEXT");
    }

    private const string Select = """
                                  SELECT h.ID, h.SiteID, h.UnitID, h.RecordType, h.RecordUid, h.Reason, h.PlacedBy, h.PlacedDate,
                                         s.SiteName, u.Make, u.Model, u.SerialNumber, us.SiteName, h.ReleasedDate, h.ReleasedBy, h.ReleaseReason
                                  FROM LegalHolds h
                                  LEFT JOIN Sites s ON s.ID = h.SiteID
                                  LEFT JOIN Units u ON u.ID = h.UnitID
                                  LEFT JOIN Sites us ON us.ID = CAST(u.SiteID AS INTEGER)
                                  """;

    private static LegalHold Read(Microsoft.Data.Sqlite.SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1), r.Int(2), r.Str(3), r.Str(4), r.Str(5) ?? "", r.Str(6), r.Date(7),
            TargetText(r.Int(1), r.Str(8), r.Int(2), JoinWords(r.Str(9), r.Str(10)) ?? r.Str(11), r.Str(12), r.Str(3)), r.Date(13), r.Str(14), r.Str(15));

    /// <summary>The holds in place (not released), newest first; empty before the table exists.</summary>
    public static List<LegalHold> Active()
    {
        try
        {
            return Db.Query(Select + " WHERE h.ReleasedDate IS NULL ORDER BY h.PlacedDate DESC, h.ID DESC", Read);
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    /// <summary>The holds in place, read inside a delete's transaction; empty before the table exists.</summary>
    internal static List<LegalHold> Active(SqliteTransaction transaction) =>
        Db.TableExists(transaction.Connection!, Table)
            ? Db.Query(transaction, Select + " WHERE h.ReleasedDate IS NULL ORDER BY h.PlacedDate DESC, h.ID DESC", Read)
            : [];

    /// <summary>The released holds, newest release first; kept for the record.</summary>
    public static List<LegalHold> Released()
    {
        try
        {
            return Db.Query(Select + " WHERE h.ReleasedDate IS NOT NULL ORDER BY h.ReleasedDate DESC, h.ID DESC", Read);
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    private static string? JoinWords(params string?[] words) =>
        string.Join(" ", words.Where(w => !string.IsNullOrWhiteSpace(w))) is { Length: > 0 } text ? text : null;

    private static string TargetText(int? siteId, string? siteName, int? unitId, string? unitName, string? unitSite, string? recordType) =>
        siteId is not null ? $"Site: {siteName ?? "(removed site)"}"
        : unitId is not null ? $"Unit: {unitName ?? "(removed unit)"}" + (unitSite is null ? "" : $", {unitSite}")
        : $"Record: {RetentionRecordTypes.Find(recordType)?.Name ?? recordType ?? "record"}";

    /// <summary>Places a hold on exactly one of a site, a unit or a record; returns its ID. Administrators only.</summary>
    public static int Place(int? siteId, int? unitId, string? recordType, string? recordUid, string? reason, DateTime now)
    {
        ClientAccess.EnsureAdministrator(Who);
        var why = reason.NullIfBlank() ?? throw new ArgumentException("Enter the reason for the hold.");
        if (why.Length > MaxReasonLength) throw new ArgumentException($"Keep the reason under {MaxReasonLength} characters.");
        var record = recordType is not null && recordUid.NullIfBlank() is not null;
        if (new[] { siteId is not null, unitId is not null, record }.Count(x => x) != 1) throw new ArgumentException("Choose one site, unit or record to hold.");
        if (record && RetentionRecordTypes.Find(recordType) is null) throw new ArgumentException("That kind of record has no retention rule.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var target = TargetOf(transaction, siteId, unitId, record ? recordType : null, record ? recordUid!.Trim() : null);
        var id = (int)Db.Insert(transaction,
            "INSERT INTO LegalHolds (SiteID, UnitID, RecordType, RecordUid, Reason, PlacedBy, PlacedDate) VALUES ($s, $u, $t, $r, $why, $by, $at)",
            ("$s", siteId), ("$u", unitId), ("$t", record ? recordType : null), ("$r", record ? recordUid!.Trim() : null), ("$why", why),
            ("$by", AuditTrail.CurrentUserName), ("$at", now.ToString("s", CultureInfo.InvariantCulture)));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Hold", null, $"{target}: {why}");
        transaction.Commit();
        return id;
    }

    /// <summary>"Site: Providence Imaging", "Unit: GE Revolution SN-1, Providence Imaging" or "Record: Dose reports 3f2a…", for the audit row.</summary>
    private static string TargetOf(SqliteTransaction transaction, int? siteId, int? unitId, string? recordType, string? recordUid)
    {
        if (siteId is { } site)
            return TargetText(site, Db.Query(transaction, "SELECT SiteName FROM Sites WHERE ID = $id", r => r.Str(0), ("$id", site)).FirstOrDefault(), null, null, null, null);
        if (unitId is { } unit)
            return TargetText(null, null, unit, AuditTrail.UnitLabel(transaction, unit),
                Db.Query(transaction, "SELECT s.SiteName FROM Units u JOIN Sites s ON s.ID = CAST(u.SiteID AS INTEGER) WHERE u.ID = $id", r => r.Str(0), ("$id", unit)).FirstOrDefault(),
                null);
        return TargetText(null, null, null, null, null, recordType) + (recordUid is null ? "" : $" {recordUid}");
    }

    /// <summary>
    /// Releases a hold, with the reason: it is kept, with who released it, when and why, and no longer blocks the schedule. The audit
    /// row names the target and the reason. Administrators only.
    /// </summary>
    public static void Release(int id, string? reason, DateTime now)
    {
        ClientAccess.EnsureAdministrator(Who);
        var why = reason.NullIfBlank() ?? throw new ArgumentException("Enter the reason for releasing the hold.");
        if (why.Length > MaxReasonLength) throw new ArgumentException($"Keep the reason under {MaxReasonLength} characters.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var hold = Db.Query(transaction, Select + " WHERE h.ID = $id", Read, ("$id", id)).FirstOrDefault()
                   ?? throw new InvalidOperationException("That hold no longer exists.");
        if (Db.Execute(transaction, "UPDATE LegalHolds SET ReleasedDate = $at, ReleasedBy = $by, ReleaseReason = $why WHERE ID = $id AND ReleasedDate IS NULL",
                ("$id", id), ("$at", now.ToString("s", CultureInfo.InvariantCulture)), ("$by", AuditTrail.CurrentUserName), ("$why", why)) == 0)
            throw new InvalidOperationException("That hold was released already.");
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Released", hold.Target, $"{hold.Target}: {why}");
        transaction.Commit();
    }

    /// <summary>
    /// The hold that covers a record of <paramref name="recordType"/>, or null: a hold on its site, one of its units, or itself; for an
    /// image series also a hold on the unsigned test it belongs to (<paramref name="testUid"/>).
    /// </summary>
    public static LegalHold? Covering(IReadOnlyList<LegalHold> holds, string recordType, string? recordUid, int? siteId, IReadOnlyCollection<int> unitIds,
        string? testUid = null) =>
        holds.FirstOrDefault(h =>
            (h.SiteId is { } s && s == siteId)
            || (h.UnitId is { } u && unitIds.Contains(u))
            || (recordUid is not null && h.RecordUid == recordUid && string.Equals(h.RecordType, recordType, StringComparison.Ordinal))
            || (testUid is not null && h.RecordUid == testUid && h.RecordType == RetentionRecordTypes.UnsignedTest));

    // ------------------------------------------------------------------ the ordinary deletes

    private static string Refusal(string what, LegalHold hold) =>
        $"This {what} is under a legal hold ({hold.Target}: {hold.Reason}). An administrator releases the hold before it can be deleted.";

    private static string UidOf(SqliteTransaction transaction, string table, string alias) =>
        Db.HasColumn(transaction.Connection!, table, "Uid") ? alias + ".Uid" : "NULL";

    /// <summary>Refuses deleting a dose report a hold covers (its site, one of its units, or itself).</summary>
    internal static void EnsureDoseReportNotHeld(SqliteTransaction transaction, int reportId)
    {
        var holds = Active(transaction);
        if (holds.Count == 0) return;
        var row = Db.Query(transaction, $"SELECT {UidOf(transaction, "DoseReports", "d")}, d.SiteID FROM DoseReports d WHERE d.ID = $id",
            r => (Uid: r.Str(0), Site: r.Int(1)), ("$id", reportId)).FirstOrDefault();
        var units = Db.TableExists(transaction.Connection!, "DoseReportUnits")
            ? Db.Query(transaction, "SELECT UnitID FROM DoseReportUnits WHERE ReportID = $id", r => r.Int(0) ?? 0, ("$id", reportId))
            : [];
        if (Covering(holds, RetentionRecordTypes.DoseReport, row.Uid, row.Site, units) is { } hold) throw new InvalidOperationException(Refusal("dose report", hold));
    }

    /// <summary>Refuses deleting a test session a hold covers (its site, its unit, or itself).</summary>
    internal static void EnsureTestNotHeld(SqliteTransaction transaction, int sessionId)
    {
        var holds = Active(transaction);
        if (holds.Count == 0) return;
        var row = Db.Query(transaction, $"""
                                         SELECT {UidOf(transaction, "TestSessions", "t")}, t.UnitID, CAST(u.SiteID AS INTEGER)
                                         FROM TestSessions t LEFT JOIN Units u ON u.ID = t.UnitID WHERE t.ID = $id
                                         """, r => (Uid: r.Str(0), Unit: r.Int(1), Site: r.Int(2)), ("$id", sessionId)).FirstOrDefault();
        if (Covering(holds, RetentionRecordTypes.UnsignedTest, row.Uid, row.Site, row.Unit is { } u ? [u] : []) is { } hold)
            throw new InvalidOperationException(Refusal("test", hold));
    }

    /// <summary>Refuses deleting an image series a hold covers (its site, its unit, itself, or the unsigned test it belongs to).</summary>
    internal static void EnsureSeriesNotHeld(SqliteTransaction transaction, int seriesId)
    {
        var holds = Active(transaction);
        if (holds.Count == 0) return;
        var row = Db.Query(transaction, $"""
                                         SELECT {UidOf(transaction, "ImageSeries", "i")}, i.UnitID, CAST(u.SiteID AS INTEGER),
                                                (SELECT {UidOf(transaction, "TestSessions", "t")} FROM TestSessions t WHERE t.ID = i.TestSessionID)
                                         FROM ImageSeries i LEFT JOIN Units u ON u.ID = i.UnitID WHERE i.ID = $id
                                         """, r => (Uid: r.Str(0), Unit: r.Int(1), Site: r.Int(2), Test: r.Str(3)), ("$id", seriesId)).FirstOrDefault();
        if (Covering(holds, RetentionRecordTypes.ImageSeries, row.Uid, row.Site, row.Unit is { } u ? [u] : [], row.Test) is { } hold)
            throw new InvalidOperationException(Refusal("image series", hold));
    }

    /// <summary>Refuses deleting a unit that a hold covers: the unit, its site, or one of its tests or image series.</summary>
    internal static void EnsureUnitNotHeld(SqliteTransaction transaction, int unitId)
    {
        var holds = Active(transaction);
        if (holds.Count == 0) return;
        var site = Db.Query(transaction, "SELECT CAST(SiteID AS INTEGER) FROM Units WHERE ID = $id", r => r.Int(0), ("$id", unitId)).FirstOrDefault();
        var hold = holds.FirstOrDefault(h => h.UnitId == unitId || (h.SiteId is { } s && s == site));
        if (hold is null && holds.Any(h => h.RecordUid is not null))
        {
            var tests = Db.TableExists(transaction.Connection!, "TestSessions") && Db.HasColumn(transaction.Connection!, "TestSessions", "Uid")
                ? Db.Query(transaction, "SELECT Uid FROM TestSessions WHERE UnitID = $id AND Uid IS NOT NULL", r => r.Str(0)!, ("$id", unitId)).ToHashSet(StringComparer.Ordinal)
                : [];
            var series = Db.TableExists(transaction.Connection!, "ImageSeries") && Db.HasColumn(transaction.Connection!, "ImageSeries", "Uid")
                ? Db.Query(transaction, "SELECT Uid FROM ImageSeries WHERE UnitID = $id AND Uid IS NOT NULL", r => r.Str(0)!, ("$id", unitId)).ToHashSet(StringComparer.Ordinal)
                : [];
            hold = holds.FirstOrDefault(h => h.RecordUid is { } uid
                                             && ((h.RecordType == RetentionRecordTypes.UnsignedTest && tests.Contains(uid))
                                                 || (h.RecordType == RetentionRecordTypes.ImageSeries && series.Contains(uid))));
        }

        if (hold is not null) throw new InvalidOperationException(Refusal("unit", hold));
    }

    /// <summary>Refuses deleting a site under a hold (its units and dose reports are deleted one by one first, each with its own check).</summary>
    internal static void EnsureSiteNotHeld(SqliteTransaction transaction, int siteId)
    {
        if (Active(transaction).FirstOrDefault(h => h.SiteId == siteId) is { } hold) throw new InvalidOperationException(Refusal("site", hold));
    }
}

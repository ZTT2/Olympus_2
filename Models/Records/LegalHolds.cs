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
    string Target)
{
    /// <summary>"Site: Providence Imaging · Litigation 2026-14 · placed by admin on 12 Dec 2026".</summary>
    public string Text => $"{Target} · {Reason}" + (PlacedBy is null ? "" : $" · placed by {PlacedBy}") +
                          (PlacedDate is { } d ? $" on {d.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" : "");
}

/// <summary>
/// Legal holds (B3.28; table <c>LegalHolds</c>, synced, staff only, administrator-only writes here and on the sync service). A hold
/// on a site covers every record of the site and its units; a hold on a unit every record of the unit; a hold on a record that
/// record only (by its sync Uid, so it holds on every computer). The retention schedule never proposes, archives or deletes a held
/// record, and checks the holds again just before each change (<see cref="RecordRetention.Apply"/>).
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
                                   ReleasedBy  TEXT);
                               """);
    }

    /// <summary>The holds in place (not released), newest first; empty before the table exists.</summary>
    public static List<LegalHold> Active()
    {
        try
        {
            return Db.Query("""
                            SELECT h.ID, h.SiteID, h.UnitID, h.RecordType, h.RecordUid, h.Reason, h.PlacedBy, h.PlacedDate,
                                   s.SiteName, u.Make, u.Model, u.SerialNumber, us.SiteName
                            FROM LegalHolds h
                            LEFT JOIN Sites s ON s.ID = h.SiteID
                            LEFT JOIN Units u ON u.ID = h.UnitID
                            LEFT JOIN Sites us ON us.ID = CAST(u.SiteID AS INTEGER)
                            WHERE h.ReleasedDate IS NULL
                            ORDER BY h.PlacedDate DESC, h.ID DESC
                            """, r => new LegalHold(r.Int(0) ?? 0, r.Int(1), r.Int(2), r.Str(3), r.Str(4), r.Str(5) ?? "", r.Str(6), r.Date(7),
                TargetText(r.Int(1), r.Str(8), r.Int(2), JoinWords(r.Str(9), r.Str(10)) ?? r.Str(11), r.Str(12), r.Str(3))));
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
        var id = (int)Db.Insert(transaction,
            "INSERT INTO LegalHolds (SiteID, UnitID, RecordType, RecordUid, Reason, PlacedBy, PlacedDate) VALUES ($s, $u, $t, $r, $why, $by, $at)",
            ("$s", siteId), ("$u", unitId), ("$t", record ? recordType : null), ("$r", record ? recordUid!.Trim() : null), ("$why", why),
            ("$by", AuditTrail.CurrentUserName), ("$at", now.ToString("s", CultureInfo.InvariantCulture)));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Reason", null, why);
        transaction.Commit();
        return id;
    }

    /// <summary>Releases a hold: it is kept, with who released it and when, and no longer blocks the schedule. Administrators only.</summary>
    public static void Release(int id, DateTime now)
    {
        ClientAccess.EnsureAdministrator(Who);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, "UPDATE LegalHolds SET ReleasedDate = $at, ReleasedBy = $by WHERE ID = $id AND ReleasedDate IS NULL",
                ("$id", id), ("$at", now.ToString("s", CultureInfo.InvariantCulture)), ("$by", AuditTrail.CurrentUserName)) == 0)
            throw new InvalidOperationException("That hold was released already.");
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Released", null,
            now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        transaction.Commit();
    }

    /// <summary>The hold that covers a record of <paramref name="recordType"/>, or null: a hold on its site, one of its units, or itself.</summary>
    public static LegalHold? Covering(IReadOnlyList<LegalHold> holds, string recordType, string? recordUid, int? siteId, IReadOnlyCollection<int> unitIds) =>
        holds.FirstOrDefault(h =>
            (h.SiteId is { } s && s == siteId)
            || (h.UnitId is { } u && unitIds.Contains(u))
            || (recordUid is not null && h.RecordUid == recordUid && string.Equals(h.RecordType, recordType, StringComparison.Ordinal)));
}

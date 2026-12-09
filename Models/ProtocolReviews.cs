using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// One clinical protocol as an annual protocol review recorded it (glossary: annual protocol review): what the unit's protocol
/// showed on the review date (a unit copy with the site library's values under its own), kept as plain values so the
/// comparison never depends on the protocol still existing.
/// </summary>
public sealed record ProtocolSnapshot(
    string Name,
    string BodyRegion,
    string? PatientGroup,
    string Status,
    string? AcrProtocol,
    IReadOnlyDictionary<string, string?> Values,
    IReadOnlyList<IReadOnlyDictionary<string, string?>> Series)
{
    public static ProtocolSnapshot From(ClinicalProtocol p) =>
        new(p.Name, p.BodyRegion, p.PatientGroup, p.Status, p.AcrProtocol,
            new Dictionary<string, string?>(p.Values, StringComparer.OrdinalIgnoreCase),
            p.Series.Select(r => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>(r, StringComparer.OrdinalIgnoreCase)).ToList());

    /// <summary>The snapshot as a clinical protocol (no id, unit only), so the scan and dose helpers read it as they read a live one.</summary>
    public ClinicalProtocol ToProtocol(ClinicalProtocolKind kind) =>
        new(0, 0, null, null, kind, Name, BodyRegion, PatientGroup, Status, AcrProtocol, Values, Series, null, null, null, DateTime.MinValue);

    public bool IsRetired => Status == ClinicalProtocolStatus.Retired;
}

/// <summary>An annual protocol review of a unit: the date, who reviewed, notes, and every protocol of the unit as it was then.</summary>
public sealed record ProtocolReview(
    int Id,
    int UnitId,
    ClinicalProtocolKind Kind,
    DateTime ReviewDate,
    string Reviewer,
    string? Notes,
    IReadOnlyList<ProtocolSnapshot> Protocols,
    DateTime? CreatedDate)
{
    /// <summary>"2026-03-14 · A. Physicist".</summary>
    public string Label => $"{ReviewDate.ToIsoDay()} · {Reviewer}";

    public override string ToString() => Label;
}

/// <summary>
/// The annual protocol reviews of CT and MR units (table <c>ProtocolReviews</c>, synced with the units' records): "Record
/// Annual Review" stores the unit's clinical protocols as reviewed on a date, and the Protocol Review compares the protocols
/// with the latest earlier review. A review is a record: it is added, never changed; it goes when its unit is deleted.
/// </summary>
public static class ProtocolReviews
{
    public const string Entity = "ProtocolReview";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ProtocolReviews (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   ReviewDate  TEXT NOT NULL,
                                   Reviewer  TEXT NOT NULL,
                                   ProtocolsJson  TEXT NOT NULL,
                                   Notes  TEXT,
                                   CreatedDate  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_ProtocolReviews_Unit ON ProtocolReviews(UnitID);
                               """);
    }

    private const string Select = "SELECT ID, UnitID, Kind, ReviewDate, Reviewer, ProtocolsJson, Notes, CreatedDate FROM ProtocolReviews";

    private static ProtocolReview Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) == nameof(ClinicalProtocolKind.Mr) ? ClinicalProtocolKind.Mr : ClinicalProtocolKind.Ct,
            r.Date(3) ?? DateTime.MinValue, r.Str(4) ?? "", r.Str(6), FromJson(r.Str(5)), r.Date(7));

    /// <summary>A unit's reviews, newest first.</summary>
    public static List<ProtocolReview> ForUnit(int unitId) =>
        Db.Query($"{Select} WHERE UnitID = $u", Read, ("$u", unitId))
            .OrderByDescending(r => r.ReviewDate).ThenByDescending(r => r.Id).ToList();

    /// <summary>The latest review on or before <paramref name="day"/> of <paramref name="reviews"/> (any order), or null.</summary>
    public static ProtocolReview? LatestOnOrBefore(IEnumerable<ProtocolReview> reviews, DateTime day) =>
        reviews.Where(r => r.ReviewDate.Date <= day.Date).OrderByDescending(r => r.ReviewDate).ThenByDescending(r => r.Id).FirstOrDefault();

    /// <summary>Why the review can't be recorded, or null.</summary>
    public static string? Problem(string? reviewer, DateTime date, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(reviewer)) return "Enter who reviewed the protocols.";
        if (date == default) return "Enter the review date.";
        if (date.Date > today.Date) return "The review date can't be in the future.";
        return null;
    }

    /// <summary>
    /// Records an annual review of the unit: its <paramref name="kind"/> protocols as they are now (retired ones too, marked
    /// so), the reviewer and notes; and marks each of its protocols that isn't retired as reviewed on <paramref name="date"/>.
    /// Returns the review's id.
    /// </summary>
    public static int Record(int unitId, ClinicalProtocolKind kind, DateTime date, string reviewer, string? notes, DateTime today)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(reviewer, date, today) is { } problem) throw new ArgumentException(problem);
        var protocols = ClinicalProtocols.GetForUnit(unitId).Where(p => p.Kind == kind).ToList();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (!Db.Query(transaction, "SELECT 1 FROM Units WHERE ID = $u", r => true, ("$u", unitId)).Any())
            throw new InvalidOperationException("That unit no longer exists.");
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO ProtocolReviews (UnitID, Kind, ReviewDate, Reviewer, ProtocolsJson, Notes, CreatedDate)
                                             VALUES ($u, $kind, $date, $by, $json, $notes, $now)
                                             """,
            ("$u", unitId), ("$kind", kind.ToString()), ("$date", date.Date), ("$by", reviewer.Trim()),
            ("$json", ToJson(protocols.Select(ProtocolSnapshot.From))), ("$notes", notes.NullIfBlank()), ("$now", DateTime.UtcNow));
        var who = AuditTrail.CurrentUserName;
        foreach (var p in protocols.Where(p => !p.IsRetired))
            ClinicalProtocols.MarkReviewed(transaction, p.Id, date, who);
        transaction.Commit();
        return id;
    }

    /// <summary>Removes a unit's reviews inside the unit's own deletion.</summary>
    public static void DeleteForUnit(SqliteTransaction transaction, int unitId) =>
        Db.Execute(transaction, "DELETE FROM ProtocolReviews WHERE UnitID = $u", ("$u", unitId));

    // ------------------------------------------------------------------ JSON

    private sealed record SnapshotJson(
        string Name, string BodyRegion, string? PatientGroup, string Status, string? AcrProtocol,
        Dictionary<string, string?>? Values, List<Dictionary<string, string?>>? Series);

    public static string ToJson(IEnumerable<ProtocolSnapshot> protocols) =>
        JsonSerializer.Serialize(protocols.Select(p => new SnapshotJson(p.Name, p.BodyRegion, p.PatientGroup, p.Status, p.AcrProtocol,
            p.Values.ToDictionary(kv => kv.Key, kv => kv.Value), p.Series.Select(r => r.ToDictionary(kv => kv.Key, kv => kv.Value)).ToList())).ToList(), Json);

    /// <summary>The snapshots a review's JSON holds; an unreadable or empty text holds none.</summary>
    public static IReadOnlyList<ProtocolSnapshot> FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<ProtocolSnapshot>();
        List<SnapshotJson>? items;
        try
        {
            items = JsonSerializer.Deserialize<List<SnapshotJson>>(json, Json);
        }
        catch (JsonException e)
        {
            Services.LogService.Warn("Could not read an annual protocol review's protocols.", e);
            return Array.Empty<ProtocolSnapshot>();
        }

        return (items ?? new()).Where(i => i?.Name is not null).Select(i => new ProtocolSnapshot(i.Name, i.BodyRegion ?? "", i.PatientGroup,
                i.Status ?? ClinicalProtocolStatus.Active, i.AcrProtocol,
                new Dictionary<string, string?>(i.Values ?? new(), StringComparer.OrdinalIgnoreCase),
                (i.Series ?? new()).Select(r => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>(r, StringComparer.OrdinalIgnoreCase)).ToList()))
            .ToList();
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// One clinical CT series measured for phantomless QA (glossary: Clinical image noise, B4.06): numbers only. The unit, the series date
/// (a day, no time), the protocol, kVp, mean CTDIvol, slice thickness and kernel from the header, the images measured and the global
/// noise level. The Series Instance UID only as a SHA-256 hash (the duplicate check, as dose monitoring keeps the Study Instance UID);
/// no patient name, ID, accession number or pixel is ever stored.
/// </summary>
public sealed record ClinicalNoiseSeries
{
    public int Id { get; init; }
    public int UnitId { get; init; }
    public DateTime SeriesDate { get; init; }
    public string SeriesUidHash { get; init; } = string.Empty;
    public string? Protocol { get; init; }
    public double? Kvp { get; init; }
    public double? CtdivolMgy { get; init; }
    public double? SliceThicknessMm { get; init; }
    public string? Kernel { get; init; }
    public int ImageCount { get; init; }
    public double NoiseHu { get; init; }
    public string Method { get; init; } = string.Empty;
    public DateTime? ReceivedDate { get; init; }
}

/// <summary>
/// The tables of phantomless QA (B4.06): <c>ClinicalNoiseUnits</c>, the units whose clinical CT images are measured (opt-in per unit,
/// off by default: a unit is measured only while it has a row), and <c>ClinicalNoiseSeries</c>, one row per measured series. Both synced,
/// staff only. The DICOM listener writes the series rows (no signed-in account needed: it records numbers it measured); turning a unit
/// on or off is an edit (refused for client accounts) and is audited.
/// </summary>
public static class ClinicalNoiseStore
{
    /// <summary>Turning a unit on or off is audited on the unit itself (entity Unit, like its other changes).</summary>
    public const string AuditEntity = "Unit";

    /// <summary>The audited field: "Yes" while the unit's clinical images are measured.</summary>
    public const string AuditField = "Clinical image noise measured";

    /// <summary>The account name the listener's rows are recorded by.</summary>
    public const string ListenerName = "DICOM listener";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ClinicalNoiseUnits (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   StartedDate  TEXT,
                                   StartedBy  TEXT);
                               CREATE UNIQUE INDEX IF NOT EXISTS UX_ClinicalNoiseUnits_Unit ON ClinicalNoiseUnits(UnitID);
                               CREATE TABLE IF NOT EXISTS ClinicalNoiseSeries (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   SeriesDate  TEXT,
                                   SeriesUidHash  TEXT NOT NULL,
                                   Protocol  TEXT,
                                   Kvp  REAL,
                                   CtdivolMgy  REAL,
                                   SliceThicknessMm  REAL,
                                   Kernel  TEXT,
                                   ImageCount  INTEGER NOT NULL DEFAULT 0,
                                   NoiseHu  REAL NOT NULL,
                                   Method  TEXT,
                                   ReceivedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_ClinicalNoiseSeries_Unit ON ClinicalNoiseSeries(UnitID);
                               CREATE INDEX IF NOT EXISTS IX_ClinicalNoiseSeries_Hash ON ClinicalNoiseSeries(SeriesUidHash);
                               """);
    }

    /// <summary>SHA-256 of a trimmed UID (lower-case hex); null for a blank one.</summary>
    public static string? Hash(string? uid) =>
        string.IsNullOrWhiteSpace(uid) ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uid.Trim()))).ToLowerInvariant();

    /// <summary>The units whose clinical images are measured.</summary>
    public static HashSet<int> MonitoredUnits() =>
        Db.Query("SELECT UnitID FROM ClinicalNoiseUnits", r => r.Int(0) ?? 0).Where(id => id > 0).ToHashSet();

    /// <summary>Turns measuring a unit's clinical images on or off (audited); refused for a client account.</summary>
    public static void SetMonitored(int unitId, bool on, string? by)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        bool now = Db.Scalar<long>(transaction, "SELECT COUNT(*) FROM ClinicalNoiseUnits WHERE UnitID = $u", ("$u", unitId)) > 0;
        if (now == on)
        {
            transaction.Commit();
            return;
        }
        if (on)
            Db.Execute(transaction, "INSERT INTO ClinicalNoiseUnits (UnitID, StartedDate, StartedBy) VALUES ($u, $d, $b)",
                ("$u", unitId), ("$d", DateTime.UtcNow), ("$b", by));
        else
            Db.Execute(transaction, "DELETE FROM ClinicalNoiseUnits WHERE UnitID = $u", ("$u", unitId));
        AuditTrail.Record(transaction, AuditEntity, unitId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, AuditField, on ? "No" : "Yes", on ? "Yes" : "No");
        transaction.Commit();
    }

    /// <summary>
    /// Stores a measured series unless one with the same UID hash is stored already (a series sent twice); returns whether it was stored.
    /// Written by the DICOM listener: no account check, the account is <see cref="ListenerName"/>.
    /// </summary>
    public static bool Add(ClinicalNoiseSeries s)
    {
        ArgumentNullException.ThrowIfNull(s);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Scalar<long>(transaction, "SELECT COUNT(*) FROM ClinicalNoiseSeries WHERE SeriesUidHash = $h", ("$h", s.SeriesUidHash)) > 0)
        {
            transaction.Commit();
            return false;
        }
        Db.Execute(transaction, """
                                INSERT INTO ClinicalNoiseSeries (UnitID, SeriesDate, SeriesUidHash, Protocol, Kvp, CtdivolMgy, SliceThicknessMm, Kernel,
                                    ImageCount, NoiseHu, Method, ReceivedDate)
                                VALUES ($unit, $date, $hash, $protocol, $kvp, $ctdi, $thickness, $kernel, $count, $noise, $method, $received)
                                """,
            ("$unit", s.UnitId), ("$date", s.SeriesDate.Date), ("$hash", s.SeriesUidHash), ("$protocol", s.Protocol), ("$kvp", s.Kvp),
            ("$ctdi", s.CtdivolMgy), ("$thickness", s.SliceThicknessMm), ("$kernel", s.Kernel), ("$count", s.ImageCount), ("$noise", s.NoiseHu),
            ("$method", s.Method), ("$received", (s.ReceivedDate ?? DateTime.UtcNow).Date));   // the day only: no time to line a series up with a scan
        transaction.Commit();
        return true;
    }

    /// <summary>The measured series of these units, oldest first.</summary>
    public static List<ClinicalNoiseSeries> ForUnits(IEnumerable<int> unitIds)
    {
        var ids = unitIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        var list = string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query($"""
                         SELECT ID, UnitID, SeriesDate, SeriesUidHash, Protocol, Kvp, CtdivolMgy, SliceThicknessMm, Kernel, ImageCount, NoiseHu, Method, ReceivedDate
                         FROM ClinicalNoiseSeries WHERE UnitID IN ({list}) ORDER BY SeriesDate, ID
                         """, r => new ClinicalNoiseSeries
        {
            Id = r.Int(0) ?? 0, UnitId = r.Int(1) ?? 0, SeriesDate = r.Date(2) ?? DateTime.MinValue, SeriesUidHash = r.Str(3) ?? string.Empty,
            Protocol = r.Str(4), Kvp = r.Real(5), CtdivolMgy = r.Real(6), SliceThicknessMm = r.Real(7), Kernel = r.Str(8), ImageCount = r.Int(9) ?? 0,
            NoiseHu = r.Real(10) ?? 0, Method = r.Str(11) ?? string.Empty, ReceivedDate = r.Date(12),
        });
    }

    /// <summary>A deleted unit's rows go with it (inside the unit's delete transaction).</summary>
    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId)
    {
        Db.Execute(transaction, "DELETE FROM ClinicalNoiseSeries WHERE UnitID = $u", ("$u", unitId));
        Db.Execute(transaction, "DELETE FROM ClinicalNoiseUnits WHERE UnitID = $u", ("$u", unitId));
    }
}

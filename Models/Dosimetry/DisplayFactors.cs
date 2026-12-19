using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// A unit's display factor (B3.07; glossary: display factor): measured ÷ displayed KAP or Ka,r at its test, kept per unit with the day
/// it was measured and where it came from. A displayed value × the factor is the corrected value; the displayed value is always kept.
/// </summary>
public sealed record DisplayFactor(int UnitId, string Quantity, double Factor, DateTime MeasuredDate, int? SessionId, string Source, string? SetBy = null)
{
    /// <summary>"× 1.08".</summary>
    public string FactorText => "× " + DisplayFactors.Format(Factor);

    /// <summary>"Displayed air kerma accuracy, signed test of 12/06/2026", or "Entered by Zack Hall, 12/06/2026".</summary>
    public string SourceText => SessionId is > 0
        ? $"{Source}, signed test of {MeasuredDate.ToString("d", CultureInfo.CurrentCulture)}"
        : $"{Source}, {MeasuredDate.ToString("d", CultureInfo.CurrentCulture)}";

    /// <summary>"KAP × 1.08 (Displayed air kerma accuracy, signed test of 12/06/2026)".</summary>
    public string Text => $"{Quantity} {FactorText} ({SourceText})";

    /// <summary>The factor as the dose report worksheet offers it (DOS.12's chip: "From test …" or "Set …").</summary>
    public MeasuredUnitValue ToOffer() => new(Factor, string.Empty, null, MeasuredDate, SessionId ?? 0, Source);
}

/// <summary>
/// The units' KAP and Ka,r display factors (B3.07; table <c>UnitDisplayFactors</c>, synced, staff only): one per unit and quantity. A
/// physicist sets one from the unit's newest signed test that measured the display accuracy, or types it. Dose Monitoring applies them
/// when asked and names them; the dose report worksheet offers them beside its Ka,r and KAP boxes. Every change is audited.
/// </summary>
public static class DisplayFactors
{
    public const string Kap = "KAP", Kar = "Ka,r";
    public static readonly IReadOnlyList<string> Quantities = new[] { Kap, Kar };

    /// <summary>The factors a display may be off by and still be believed: ±50 %.</summary>
    public const double MinFactor = 0.5, MaxFactor = 1.5;

    private const string Entity = "UnitDisplayFactor";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS UnitDisplayFactors (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   Quantity  TEXT NOT NULL,
                                   Factor  REAL NOT NULL,
                                   MeasuredDate  TEXT NOT NULL,
                                   SessionID  INTEGER,
                                   Source  TEXT NOT NULL,
                                   SetBy  TEXT,
                                   SetDate  TEXT NOT NULL);
                               CREATE UNIQUE INDEX IF NOT EXISTS UX_UnitDisplayFactors_Unit ON UnitDisplayFactors(UnitID, Quantity);
                               """);
    }

    /// <summary>"1.08" (three decimals at most).</summary>
    public static string Format(double factor) => factor.ToString("0.0##", CultureInfo.CurrentCulture);

    /// <summary>The factor of a display that was off by <paramref name="percentError"/> (measured − displayed, in % of displayed).</summary>
    public static double FromPercentError(double percentError) => 1 + percentError / 100;

    /// <summary>Why the factor can't be kept, or null.</summary>
    public static string? Problem(string quantity, double factor)
    {
        if (!Quantities.Contains(quantity)) return "Choose KAP or Ka,r.";
        if (double.IsNaN(factor) || factor < MinFactor || factor > MaxFactor)
            return $"A display factor is between {Format(MinFactor)} and {Format(MaxFactor)}: a display further off than that needs service, not a factor.";
        return null;
    }

    /// <summary>Keeps the unit's factor for the quantity, replacing the one it had (physicists and administrators).</summary>
    public static void Set(DisplayFactor factor, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(factor.Quantity, factor.Factor) is { } problem) throw new ArgumentException(problem, nameof(factor));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Read(transaction, factor.UnitId).FirstOrDefault(f => f.Quantity == factor.Quantity);
        var source = factor.Source.Trim();
        if (source.Length == 0) source = "Entered by " + (GlobalConfig.currentUser?.DisplayName ?? "a physicist");
        var values = new (string, object?)[]
        {
            ("$u", factor.UnitId), ("$q", factor.Quantity), ("$f", factor.Factor), ("$d", factor.MeasuredDate.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("$s", factor.SessionId), ("$src", source.Length > 300 ? source[..300] : source), ("$by", GlobalConfig.currentUser?.DisplayName),
            ("$now", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
        };
        if (before is null)
            Db.Execute(transaction, """
                                    INSERT INTO UnitDisplayFactors (UnitID, Quantity, Factor, MeasuredDate, SessionID, Source, SetBy, SetDate)
                                    VALUES ($u, $q, $f, $d, $s, $src, $by, $now)
                                    """, values);
        else
            Db.Execute(transaction, """
                                    UPDATE UnitDisplayFactors SET Factor = $f, MeasuredDate = $d, SessionID = $s, Source = $src, SetBy = $by, SetDate = $now
                                    WHERE UnitID = $u AND Quantity = $q
                                    """, values);
        AuditTrail.Record(transaction, Entity, Key(transaction, factor.UnitId, factor.Quantity), before is null ? AuditTrail.Created : AuditTrail.Changed,
            factor.Quantity, before?.Text, (factor with { Source = source }).Text);
        transaction.Commit();
    }

    /// <summary>Removes the unit's factor for the quantity (the display was serviced, or the factor was wrong).</summary>
    public static void Clear(int unitId, string quantity)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Read(transaction, unitId).FirstOrDefault(f => f.Quantity == quantity) is not { } before) return;
        AuditTrail.Record(transaction, Entity, Key(transaction, unitId, quantity), AuditTrail.Deleted, quantity, before.Text, null);
        Db.Execute(transaction, "DELETE FROM UnitDisplayFactors WHERE UnitID = $u AND Quantity = $q", ("$u", unitId), ("$q", quantity));
        transaction.Commit();
    }

    /// <summary>The factors of the units, by unit and quantity; none when the table does not exist yet.</summary>
    public static Dictionary<(int UnitId, string Quantity), DisplayFactor> ForUnits(IEnumerable<int> unitIds)
    {
        var ids = unitIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<(int, string), DisplayFactor>();
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "UnitDisplayFactors")) return new Dictionary<(int, string), DisplayFactor>();
        return Db.Query(connection, $"SELECT {Columns} FROM UnitDisplayFactors WHERE UnitID IN ({string.Join(",", ids)})", ReadRow)
            .ToDictionary(f => (f.UnitId, f.Quantity));
    }

    /// <summary>The unit's factor for the quantity, or null.</summary>
    public static DisplayFactor? For(int unitId, string quantity) => ForUnits(new[] { unitId }).GetValueOrDefault((unitId, quantity));

    /// <summary>
    /// A study with its unit's factors applied to KAP and Ka,r (the stored study is not changed). A factor corrects only studies on or after
    /// the day it was measured: an earlier study, or one without a date, keeps its displayed values (the display may have been different then).
    /// </summary>
    public static DoseMonitoringStudy Apply(DoseMonitoringStudy study, IReadOnlyDictionary<(int UnitId, string Quantity), DisplayFactor> factors)
    {
        bool Covers(DisplayFactor f) => study.StudyDate is { } date && date.Date >= f.MeasuredDate.Date;
        return study with
        {
            KapGyCm2 = study.KapGyCm2 is { } kap && factors.TryGetValue((study.UnitId, Kap), out var k) && Covers(k) ? kap * k.Factor : study.KapGyCm2,
            AirKermaMgy = study.AirKermaMgy is { } kar && factors.TryGetValue((study.UnitId, Kar), out var a) && Covers(a) ? kar * a.Factor : study.AirKermaMgy
        };
    }

    /// <summary>
    /// The factor a unit's signed test suggests for the quantity: its newest signed test that measured the display accuracy (measured
    /// − displayed in % of displayed). Null when none did, or the error is outside what a factor may correct.
    /// </summary>
    public static DisplayFactor? FromLastTest(int unitId, string quantity) =>
        MeasuredUnitValues.LastDisplayAccuracy(unitId, quantity) is { } error && FromPercentError(error.Value) is var factor && Problem(quantity, factor) is null
            ? new DisplayFactor(unitId, quantity, Math.Round(factor, 3), error.TestDate, error.SessionId, error.TestName)
            : null;

    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId)
    {
        if (Db.Query(transaction, "SELECT name FROM sqlite_master WHERE type = 'table' AND name = 'UnitDisplayFactors'", r => r.Str(0)).Count == 0) return;
        Db.Execute(transaction, "DELETE FROM UnitDisplayFactors WHERE UnitID = $u", ("$u", unitId));
    }

    private const string Columns = "UnitID, Quantity, Factor, MeasuredDate, SessionID, Source, SetBy";

    private static List<DisplayFactor> Read(SqliteTransaction transaction, int unitId) =>
        Db.Query(transaction, $"SELECT {Columns} FROM UnitDisplayFactors WHERE UnitID = $u", ReadRow, ("$u", unitId));

    private static DisplayFactor ReadRow(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Str(1) ?? Kap, r.Real(2) ?? 1, r.Date(3) ?? DateTime.MinValue, r.Int(4), r.Str(5) ?? string.Empty, r.Str(6));

    /// <summary>The audit key: the row's ID (the entry names the unit's quantity in its field and text).</summary>
    private static string Key(SqliteTransaction transaction, int unitId, string quantity) =>
        (Db.Query(transaction, "SELECT ID FROM UnitDisplayFactors WHERE UnitID = $u AND Quantity = $q", r => r.Int(0), ("$u", unitId), ("$q", quantity))
            .FirstOrDefault() ?? 0).ToString(CultureInfo.InvariantCulture);
}

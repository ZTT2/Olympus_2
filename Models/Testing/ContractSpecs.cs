using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// One promise in a unit's purchase contract (B5.27): a quantity, the promised value, a tolerance, the conditions it holds under and
/// whether a field measurement can be compared with it. <see cref="Tolerance"/> is text so it reads as the contract does:
/// "±5%", "±0.5", "≤ 2.0", "≥ 30" (a bare "≤" or "≥" means the promised value is the limit). Table <c>ContractSpecs</c>.
/// </summary>
public sealed record ContractSpec(int Id, int UnitId, string Quantity, string? TestId, double? Promised, string? Tolerance, string? Unit,
    string? Conditions, bool FieldComparable, string? Clause, int SortOrder);

/// <summary>The three kinds of tolerance a contract states.</summary>
public enum ToleranceKind { None, Within, AtMost, AtLeast }

/// <summary>A tolerance read from the contract's text: ±x, ±x %, ≤ x, ≥ x. Pure.</summary>
public readonly record struct ContractTolerance(ToleranceKind Kind, double? Amount, bool Percent)
{
    public static ContractTolerance Parse(string? text)
    {
        var t = (text ?? "").Trim().Replace("<=", "≤", StringComparison.Ordinal).Replace(">=", "≥", StringComparison.Ordinal)
            .Replace("+/-", "±", StringComparison.Ordinal).Replace("+-", "±", StringComparison.Ordinal);
        if (t.Length == 0) return new(ToleranceKind.None, null, false);
        var kind = t[0] switch { '±' => ToleranceKind.Within, '≤' or '<' => ToleranceKind.AtMost, '≥' or '>' => ToleranceKind.AtLeast, _ => ToleranceKind.None };
        var body = kind == ToleranceKind.None ? t : t[1..].Trim();
        var percent = body.EndsWith('%');
        if (percent) body = body[..^1].Trim();
        if (body.Length == 0) return kind == ToleranceKind.None ? new(ToleranceKind.None, null, false) : new(kind, null, false);
        if (!double.TryParse(body, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount) &&
            !double.TryParse(body, NumberStyles.Float, CultureInfo.CurrentCulture, out amount))
            return new(ToleranceKind.None, null, false);
        // A bare number is a plain ± tolerance.
        return new(kind == ToleranceKind.None ? ToleranceKind.Within : kind, Math.Abs(amount), percent);
    }

    public bool IsUsable(double? promised) => Kind switch
    {
        ToleranceKind.None => false,
        ToleranceKind.Within => Amount is not null && (!Percent || promised is not null),
        _ => Amount is not null || promised is not null
    };

    /// <summary>True when <paramref name="measured"/> meets the promise (<paramref name="promised"/> with this tolerance).</summary>
    public bool Meets(double measured, double? promised)
    {
        const double eps = 1e-9;
        switch (Kind)
        {
            case ToleranceKind.Within when promised is { } p && Amount is { } a:
                return Math.Abs(measured - p) <= (Percent ? Math.Abs(p) * a / 100 : a) + eps * Math.Max(1, Math.Abs(p));
            case ToleranceKind.AtMost:
                return Limit(promised) is { } max && measured <= max + eps * Math.Max(1, Math.Abs(max));
            case ToleranceKind.AtLeast:
                return Limit(promised) is { } min && measured >= min - eps * Math.Max(1, Math.Abs(min));
            default:
                return false;
        }
    }

    private double? Limit(double? promised) => Amount is { } a ? (Percent && promised is { } p ? Math.Abs(p) * a / 100 : a) : promised;
}

/// <summary>What the acceptance test found for one promise.</summary>
public enum ContractVerdict { Met, Missed, NotTested, NeedsTolerance, NotComparable }

/// <summary>One promise beside its acceptance result.</summary>
public sealed record ContractLine(ContractSpec Spec, ContractVerdict Verdict, double? Measured, string? MeasuredUnit, string? TestName)
{
    public string VerdictText => Verdict switch
    {
        ContractVerdict.Met => "Met",
        ContractVerdict.Missed => "Missed",
        ContractVerdict.NotTested => "Not tested",
        ContractVerdict.NeedsTolerance => "No tolerance given",
        _ => "Missed (not comparable in the field)"
    };

    public string PromisedText => Spec.Promised is { } p
        ? p.ToString("0.###", CultureInfo.CurrentCulture) + (string.IsNullOrWhiteSpace(Spec.Unit) ? "" : " " + Spec.Unit) +
          (string.IsNullOrWhiteSpace(Spec.Tolerance) ? "" : " " + Spec.Tolerance!.Trim())
        : (string.IsNullOrWhiteSpace(Spec.Tolerance) ? "" : Spec.Tolerance!.Trim()) + (string.IsNullOrWhiteSpace(Spec.Unit) ? "" : " " + Spec.Unit);

    public string MeasuredText => Measured is { } m
        ? m.ToString("0.###", CultureInfo.CurrentCulture) + (string.IsNullOrWhiteSpace(MeasuredUnit) ? "" : " " + MeasuredUnit)
        : "";

    /// <summary>How far the measured value is from the promised one, or empty.</summary>
    public string DeviationText => Measured is { } m && Spec.Promised is { } p
        ? (m - p).ToString("+0.###;-0.###;0", CultureInfo.CurrentCulture) + (string.IsNullOrWhiteSpace(Spec.Unit) ? "" : " " + Spec.Unit) +
          (p != 0 ? $" ({((m - p) / Math.Abs(p) * 100).ToString("+0.#;-0.#;0", CultureInfo.CurrentCulture)} %)" : "")
        : "";
}

/// <summary>The contract's promises for a unit, stored per unit, and their comparison with the acceptance test.</summary>
public static class ContractSpecs
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ContractSpecs (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   Quantity  TEXT NOT NULL,
                                   TestID  TEXT,
                                   Promised  REAL,
                                   Tolerance  TEXT,
                                   Unit  TEXT,
                                   Conditions  TEXT,
                                   FieldComparable  INTEGER NOT NULL DEFAULT 1,
                                   Clause  TEXT,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0);
                               CREATE INDEX IF NOT EXISTS IX_ContractSpecs_Unit ON ContractSpecs(UnitID);
                               """);
    }

    /// <summary>The unit's promises in the order entered.</summary>
    public static List<ContractSpec> ForUnit(int unitId) => Db.Query(
        "SELECT ID, UnitID, Quantity, TestID, Promised, Tolerance, Unit, Conditions, FieldComparable, Clause, SortOrder FROM ContractSpecs WHERE UnitID = $u ORDER BY SortOrder, ID",
        r => new ContractSpec(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Str(3), r.Real(4), r.Str(5), r.Str(6), r.Str(7), (r.Int(8) ?? 1) != 0, r.Str(9), r.Int(10) ?? 0),
        ("$u", unitId));

    /// <summary>Replaces the unit's promises with <paramref name="specs"/> (blank quantities are dropped), in one audited transaction.</summary>
    public static void Replace(int unitId, IEnumerable<ContractSpec> specs)
    {
        ClientAccess.EnsureCanEdit();
        var wanted = specs.Where(s => !string.IsNullOrWhiteSpace(s.Quantity)).ToList();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT COUNT(*) FROM ContractSpecs WHERE UnitID = $u", r => r.Int(0) ?? 0, ("$u", unitId)).FirstOrDefault();
        Db.Execute(transaction, "DELETE FROM ContractSpecs WHERE UnitID = $u", ("$u", unitId));
        var order = 0;
        foreach (var s in wanted)
            Db.Execute(transaction, """
                                    INSERT INTO ContractSpecs (UnitID, Quantity, TestID, Promised, Tolerance, Unit, Conditions, FieldComparable, Clause, SortOrder)
                                    VALUES ($u, $q, $t, $p, $tol, $unit, $c, $f, $cl, $o)
                                    """,
                ("$u", unitId), ("$q", s.Quantity.Trim()), ("$t", s.TestId.NullIfBlank()), ("$p", s.Promised), ("$tol", s.Tolerance.NullIfBlank()),
                ("$unit", s.Unit.NullIfBlank()), ("$c", s.Conditions.NullIfBlank()), ("$f", s.FieldComparable ? 1 : 0), ("$cl", s.Clause.NullIfBlank()), ("$o", order++));
        if (before > 0 || wanted.Count > 0)
            Audit.AuditTrail.Record(transaction, "Unit", unitId.ToString(CultureInfo.InvariantCulture), Audit.AuditTrail.Changed,
                "Contract specifications", before.ToString(CultureInfo.InvariantCulture), wanted.Count.ToString(CultureInfo.InvariantCulture));
        transaction.Commit();
    }

    /// <summary>A deleted unit's promises go with it (inside the unit's delete transaction).</summary>
    internal static void DeleteForUnit(Microsoft.Data.Sqlite.SqliteTransaction transaction, int unitId) =>
        Db.Execute(transaction, "DELETE FROM ContractSpecs WHERE UnitID = $u", ("$u", unitId));

    /// <summary>
    /// The acceptance test whose results are compared: the newest Complete session of type Acceptance test, else the newest draft
    /// one; null when the unit has none.
    /// </summary>
    public static TestSession? AcceptanceSession(IEnumerable<TestSession> sessions)
    {
        var acceptance = sessions.Where(s => string.Equals(s.TestType, UnitTimeline.AcceptanceTestType, StringComparison.OrdinalIgnoreCase)).ToList();
        return acceptance.Where(s => s.Status == TestSession.Complete).OrderByDescending(s => s.TestDate).FirstOrDefault()
               ?? acceptance.OrderByDescending(s => s.TestDate).FirstOrDefault();
    }

    /// <summary>
    /// Compares each promise with the acceptance results: a result is found by the promise's TestID, else by its quantity equal to
    /// the test name (case ignored). Met or Missed by the tolerance; a promise with no usable tolerance says so; a missed promise
    /// that is not field-comparable is kept apart (<see cref="ContractVerdict.NotComparable"/>) and never lands on the punch list.
    /// </summary>
    public static List<ContractLine> Compare(IReadOnlyList<ContractSpec> specs, IReadOnlyList<TestResult> results)
    {
        var lines = new List<ContractLine>();
        foreach (var spec in specs)
        {
            var result = results.FirstOrDefault(r => !r.LeftOutByRules && !string.IsNullOrWhiteSpace(spec.TestId) &&
                                                     string.Equals(r.TestId, spec.TestId!.Trim(), StringComparison.OrdinalIgnoreCase))
                         ?? results.FirstOrDefault(r => !r.LeftOutByRules && string.Equals(r.TestName.Trim(), spec.Quantity.Trim(), StringComparison.OrdinalIgnoreCase));
            if (result?.ResultValue is not { } measured)
            {
                lines.Add(new ContractLine(spec, ContractVerdict.NotTested, null, null, result?.TestName));
                continue;
            }

            var tolerance = ContractTolerance.Parse(spec.Tolerance);
            if (!tolerance.IsUsable(spec.Promised))
            {
                lines.Add(new ContractLine(spec, ContractVerdict.NeedsTolerance, measured, result.ResultUnit, result.TestName));
                continue;
            }

            var verdict = tolerance.Meets(measured, spec.Promised) ? ContractVerdict.Met
                : spec.FieldComparable ? ContractVerdict.Missed : ContractVerdict.NotComparable;
            lines.Add(new ContractLine(spec, verdict, measured, result.ResultUnit, result.TestName));
        }

        return lines;
    }

    /// <summary>The vendor punch list: the promises that were missed and can be compared in the field, in contract order.</summary>
    public static List<ContractLine> PunchList(IEnumerable<ContractLine> lines) => lines.Where(l => l.Verdict == ContractVerdict.Missed).ToList();

    public static string[] CsvHeaders => ["Quantity", "Promised", "Tolerance", "Unit", "Measured", "Measured unit", "Deviation", "Conditions", "Contract clause", "Result"];

    /// <summary>The CSV rows of <paramref name="lines"/> (invariant numbers, so a spreadsheet reads them).</summary>
    public static IEnumerable<IEnumerable<string?>> CsvRows(IEnumerable<ContractLine> lines)
    {
        var inv = CultureInfo.InvariantCulture;
        foreach (var l in lines)
            yield return [l.Spec.Quantity, l.Spec.Promised?.ToString("0.###", inv), l.Spec.Tolerance, l.Spec.Unit, l.Measured?.ToString("0.###", inv), l.MeasuredUnit,
                l.Measured is { } m && l.Spec.Promised is { } p ? (m - p).ToString("0.###", inv) : "", l.Spec.Conditions, l.Spec.Clause, l.VerdictText];
    }
}

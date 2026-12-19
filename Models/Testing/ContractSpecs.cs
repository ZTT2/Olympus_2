using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing;

/// <summary>
/// One promise in a unit's purchase contract (B5.27): a quantity, the promised value, a tolerance, the conditions it holds under and
/// whether a field measurement can be compared with it. <see cref="Tolerance"/> is text so it reads as the contract does:
/// "±5%", "±0.5", "≤ 2.0", "≥ 30" (a bare "≤" or "≥" means the promised value is the limit). Table <c>ContractSpecs</c>.
/// </summary>
public sealed record ContractSpec(int Id, int UnitId, string Quantity, string? TestId, double? Promised, string? Tolerance, string? Unit,
    string? Conditions, bool FieldComparable, string? Clause, int SortOrder);

/// <summary>The kinds of tolerance a contract states. LessThan and GreaterThan are the strict &lt; and &gt;.</summary>
public enum ToleranceKind { None, Within, AtMost, AtLeast, LessThan, GreaterThan }

/// <summary>
/// A tolerance read from the contract's text. Pure. Forms: "±x", "±x %", "±x mm", asymmetric "+5/−10 %", "≤ x", "≥ x", "&lt; x", "&gt; x"
/// (strict), "max x", "min x", each with an optional % or trailing unit, and a bare "≤" or "≥" (the promised value is the limit).
/// </summary>
/// <param name="Kind">The kind.</param>
/// <param name="Amount">The amount: the plus side of a ± tolerance, or the limit; null for a bare ≤ or ≥.</param>
/// <param name="Percent">The amount is a percentage of the promised value.</param>
/// <param name="MinusAmount">The minus side of an asymmetric tolerance ("+5/−10 %"); null when the tolerance is symmetric.</param>
/// <param name="Unit">A unit written after the amount ("≤ 2.0 mm"), or null.</param>
public readonly record struct ContractTolerance(ToleranceKind Kind, double? Amount, bool Percent, double? MinusAmount = null, string? Unit = null)
{
    private static readonly System.Text.RegularExpressions.Regex Asymmetric = new(
        @"^\+?\s*(?<p>\d+(?:[.,]\d+)?)\s*(?<pp>%)?\s*/\s*[-]\s*(?<m>\d+(?:[.,]\d+)?)\s*(?<mp>%)?\s*(?<rest>[^\d]*)$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex Single = new(
        @"^(?<num>[+-]?\d+(?:[.,]\d+)?(?:[eE][+-]?\d+)?)\s*(?<pct>%)?\s*(?<rest>[^\d]*)$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static ContractTolerance Parse(string? text)
    {
        var t = (text ?? "").Trim().Replace("<=", "≤", StringComparison.Ordinal).Replace(">=", "≥", StringComparison.Ordinal)
            .Replace("+/-", "±", StringComparison.Ordinal).Replace("+-", "±", StringComparison.Ordinal)
            .Replace('−', '-').Replace('–', '-');   // a minus sign or an en dash is written for the hyphen
        if (t.Length == 0) return default;

        // "max 2" / "maximum 2" and "min 30" / "minimum 30".
        var word = System.Text.RegularExpressions.Regex.Match(t, @"^(max|maximum|min|minimum)\b\.?\s*(.*)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        ToleranceKind kind;
        string body;
        if (word.Success)
        {
            kind = word.Groups[1].Value.StartsWith("max", StringComparison.OrdinalIgnoreCase) ? ToleranceKind.AtMost : ToleranceKind.AtLeast;
            body = word.Groups[2].Value.Trim();
        }
        else
        {
            kind = t[0] switch { '±' => ToleranceKind.Within, '≤' => ToleranceKind.AtMost, '≥' => ToleranceKind.AtLeast, '<' => ToleranceKind.LessThan, '>' => ToleranceKind.GreaterThan, _ => ToleranceKind.None };
            body = kind == ToleranceKind.None ? t : t[1..].Trim();
        }

        if (body.Length == 0) return kind == ToleranceKind.None ? default : new(kind, null, false);

        var asym = Asymmetric.Match(body);
        if (asym.Success && kind is ToleranceKind.None or ToleranceKind.Within)
        {
            if (Number(asym.Groups["p"].Value) is { } plus && Number(asym.Groups["m"].Value) is { } minus)
                return new(ToleranceKind.Within, plus, asym.Groups["pp"].Success || asym.Groups["mp"].Success, minus, UnitOf(asym.Groups["rest"].Value));
        }

        var m = Single.Match(body);
        if (!m.Success || Number(m.Groups["num"].Value) is not { } amount) return default;
        var percent = m.Groups["pct"].Success;
        var unit = UnitOf(m.Groups["rest"].Value);
        // A bare number is a plain ± tolerance.
        return new(kind == ToleranceKind.None ? ToleranceKind.Within : kind, Math.Abs(amount), percent, null, unit);
    }

    private static string? UnitOf(string rest) => string.IsNullOrWhiteSpace(rest) ? null : rest.Trim();

    private static double? Number(string text)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return v;
        // A decimal comma ("0,5").
        if (text.Count(c => c == ',') == 1 && !text.Contains('.') && double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out v) ? v : null;
    }

    /// <summary>
    /// True when the tolerance can be applied. A percentage needs a promised value that is not zero (a percentage of nothing is no tolerance,
    /// so a promised 0 with a percent says "no tolerance given"); a bare ≤ or ≥ needs the promised value.
    /// </summary>
    public bool IsUsable(double? promised) => Kind switch
    {
        ToleranceKind.None => false,
        _ when Percent => promised is { } p && p != 0 && Amount is not null,
        ToleranceKind.Within => Amount is not null,
        _ => Amount is not null || promised is not null
    };

    /// <summary>
    /// The allowed range of a measurement: (lower, upper, lowerStrict, upperStrict), null where unbounded.
    /// Absolute: ± a is [p−a, p+a] (asymmetric: [p−minus, p+plus]); ≤ a is at most a (a bare ≤ at most p); ≥ a is at least a.
    /// Percent with a promised value p (a is a percentage of |p|): ± a % is [p−|p|a/100, p+|p|a/100]; "≤ a %" is the DEVIATION
    /// |m−p|/|p|·100 ≤ a, the same range; "≥ a %" is m ≥ p·(1−a/100). Strict &lt; and &gt; exclude the bound itself.
    /// </summary>
    private (double? Lo, double? Hi, bool LoStrict, bool HiStrict) Range(double p)
    {
        var a = Amount;
        var percent = Percent;
        double Scale(double v) => percent ? Math.Abs(p) * v / 100 : v;
        switch (Kind)
        {
            case ToleranceKind.Within when a is { } plus:
                return (p - Scale(MinusAmount ?? plus), p + Scale(plus), false, false);
            case ToleranceKind.AtMost or ToleranceKind.LessThan:
            {
                var strict = Kind == ToleranceKind.LessThan;
                if (Percent && a is { } pct) return (p - Scale(pct), p + Scale(pct), strict, strict);
                return (null, a ?? p, false, strict);
            }
            case ToleranceKind.AtLeast or ToleranceKind.GreaterThan:
            {
                var strict = Kind == ToleranceKind.GreaterThan;
                if (Percent && a is { } pct) return (p * (1 - pct / 100), null, strict, false);
                return (a ?? p, null, strict, false);
            }
            default:
                return (null, null, false, false);
        }
    }

    /// <summary>True when <paramref name="measured"/> meets the promise (<paramref name="promised"/> with this tolerance).</summary>
    public bool Meets(double measured, double? promised)
    {
        const double eps = 1e-9;
        if (!IsUsable(promised)) return false;
        // Without a promised value only an absolute one-sided limit can be checked.
        var (lo, hi, loStrict, hiStrict) = promised is { } p ? Range(p) : Range(0);
        if (promised is null && Kind is ToleranceKind.Within) return false;
        var slack = eps * Math.Max(1, Math.Abs(promised ?? Amount ?? 1));
        if (lo is { } l && (loStrict ? measured <= l : measured < l - slack)) return false;
        if (hi is { } h && (hiStrict ? measured >= h : measured > h + slack)) return false;
        return lo is not null || hi is not null;
    }
}

/// <summary>Converts a result's unit to the contract's unit where both are known (dose, length, tube voltage, percent).</summary>
public static class ContractUnits
{
    private static string Normalise(string? unit) =>
        (unit ?? "").Trim().ToLowerInvariant().Replace('µ', 'u').Replace('μ', 'u').Replace(" ", "").Replace("kvp", "kv", StringComparison.Ordinal);

    /// <summary>The factor that turns a value in <paramref name="from"/> into <paramref name="to"/> (1 when they are the same or one is blank); null when they differ and no conversion is known.</summary>
    public static double? Factor(string? from, string? to)
    {
        string f = Normalise(from), t = Normalise(to);
        if (f.Length == 0 || t.Length == 0 || f == t) return 1;
        foreach (var family in Families)
            if (family.TryGetValue(f, out var a) && family.TryGetValue(t, out var b)) return a / b;
        return null;
    }

    // Each family maps a unit to its size in the family's base unit.
    private static readonly Dictionary<string, double>[] Families =
    [
        new() { ["gy"] = 1, ["mgy"] = 1e-3, ["ugy"] = 1e-6, ["ngy"] = 1e-9 },
        new() { ["m"] = 1, ["cm"] = 1e-2, ["mm"] = 1e-3 },
        new() { ["kv"] = 1, ["v"] = 1e-3 },
        new() { ["%"] = 1, ["percent"] = 1 }
    ];
}

/// <summary>What the acceptance test found for one promise.</summary>
public enum ContractVerdict { Met, Missed, NotTested, NeedsTolerance, NotComparable, UnitsDiffer }

/// <summary>One promise beside its acceptance result.</summary>
public sealed record ContractLine(ContractSpec Spec, ContractVerdict Verdict, double? Measured, string? MeasuredUnit, string? TestName)
{
    public string VerdictText => Verdict switch
    {
        ContractVerdict.Met => "Met",
        ContractVerdict.Missed => "Missed",
        ContractVerdict.NotTested => "Not tested",
        ContractVerdict.NeedsTolerance => "No tolerance given",
        ContractVerdict.UnitsDiffer => "Units differ",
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
    public static List<ContractSpec> ForUnit(int unitId)
    {
        try
        {
            return Db.Query(
                "SELECT ID, UnitID, Quantity, TestID, Promised, Tolerance, Unit, Conditions, FieldComparable, Clause, SortOrder FROM ContractSpecs WHERE UnitID = $u ORDER BY SortOrder, ID",
                r => new ContractSpec(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Str(3), r.Real(4), r.Str(5), r.Str(6), r.Str(7), (r.Int(8) ?? 1) != 0, r.Str(9), r.Int(10) ?? 0),
                ("$u", unitId));
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            // A database not yet upgraded has no table: no promises.
            return [];
        }
    }

    /// <summary>
    /// Makes the unit's promises equal <paramref name="specs"/> (blank quantities are dropped) in one transaction, changing only the
    /// differences: a spec with an <see cref="ContractSpec.Id"/> that the unit has updates that row in place; one with no id takes an
    /// unmatched row of the same quantity and test id, else is inserted; rows no spec names are deleted. Each changed row is audited
    /// (old to new promised value and tolerance).
    /// </summary>
    public static void Replace(int unitId, IEnumerable<ContractSpec> specs)
    {
        ClientAccess.EnsureCanEdit();
        var wanted = specs.Where(s => !string.IsNullOrWhiteSpace(s.Quantity)).ToList();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.Query(transaction,
            "SELECT ID, UnitID, Quantity, TestID, Promised, Tolerance, Unit, Conditions, FieldComparable, Clause, SortOrder FROM ContractSpecs WHERE UnitID = $u ORDER BY SortOrder, ID",
            r => new ContractSpec(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Str(3), r.Real(4), r.Str(5), r.Str(6), r.Str(7), (r.Int(8) ?? 1) != 0, r.Str(9), r.Int(10) ?? 0),
            ("$u", unitId));
        var unmatched = existing.ToDictionary(e => e.Id);
        var inv = CultureInfo.InvariantCulture;
        var entity = unitId.ToString(inv);
        void Log(string action, string quantity, string? before, string? after) =>
            AuditTrail.Record(transaction, "Unit", entity, action, "Contract specification: " + quantity, before, after);
        var order = 0;
        foreach (var s in wanted)
        {
            var clean = s with
            {
                Quantity = s.Quantity.Trim(), TestId = s.TestId.NullIfBlank(), Tolerance = s.Tolerance.NullIfBlank(), Unit = s.Unit.NullIfBlank(),
                Conditions = s.Conditions.NullIfBlank(), Clause = s.Clause.NullIfBlank(), UnitId = unitId, SortOrder = order++
            };
            ContractSpec? old = unmatched.GetValueOrDefault(s.Id);
            old ??= unmatched.Values.FirstOrDefault(e => s.Id == 0 && string.Equals(e.Quantity, clean.Quantity, StringComparison.OrdinalIgnoreCase)
                                                         && string.Equals(e.TestId ?? "", clean.TestId ?? "", StringComparison.OrdinalIgnoreCase));
            if (old is null)
            {
                Db.Execute(transaction, """
                                        INSERT INTO ContractSpecs (UnitID, Quantity, TestID, Promised, Tolerance, Unit, Conditions, FieldComparable, Clause, SortOrder)
                                        VALUES ($u, $q, $t, $p, $tol, $unit, $c, $f, $cl, $o)
                                        """,
                    ("$u", unitId), ("$q", clean.Quantity), ("$t", clean.TestId), ("$p", clean.Promised), ("$tol", clean.Tolerance),
                    ("$unit", clean.Unit), ("$c", clean.Conditions), ("$f", clean.FieldComparable ? 1 : 0), ("$cl", clean.Clause), ("$o", clean.SortOrder));
                Log(AuditTrail.Created, clean.Quantity, null, Describe(clean));
                continue;
            }

            unmatched.Remove(old.Id);
            var oldContent = old with { Id = 0, SortOrder = 0 };
            var newContent = clean with { Id = 0, SortOrder = 0 };
            if (oldContent == newContent && old.SortOrder == clean.SortOrder) continue;
            Db.Execute(transaction, """
                                    UPDATE ContractSpecs SET Quantity = $q, TestID = $t, Promised = $p, Tolerance = $tol, Unit = $unit, Conditions = $c,
                                        FieldComparable = $f, Clause = $cl, SortOrder = $o WHERE ID = $id AND UnitID = $u
                                    """,
                ("$id", old.Id), ("$u", unitId), ("$q", clean.Quantity), ("$t", clean.TestId), ("$p", clean.Promised), ("$tol", clean.Tolerance),
                ("$unit", clean.Unit), ("$c", clean.Conditions), ("$f", clean.FieldComparable ? 1 : 0), ("$cl", clean.Clause), ("$o", clean.SortOrder));
            // A change of order alone is not worth an audit line.
            if (oldContent != newContent)
                Log(AuditTrail.Changed, clean.Quantity, Describe(old), Describe(clean));
        }

        foreach (var gone in unmatched.Values)
        {
            Db.Execute(transaction, "DELETE FROM ContractSpecs WHERE ID = $id AND UnitID = $u", ("$id", gone.Id), ("$u", unitId));
            Log(AuditTrail.Deleted, gone.Quantity, Describe(gone), null);
        }

        transaction.Commit();
    }

    /// <summary>The promise as one audit line: "5 mm ±10% (conditions)", with every value that can change a verdict.</summary>
    internal static string Describe(ContractSpec s) =>
        string.Join(" ", new[] { s.Promised?.ToString("0.###", CultureInfo.InvariantCulture), s.Unit, s.Tolerance, s.TestId is { } t ? "[" + t + "]" : null,
            s.FieldComparable ? null : "(not field-comparable)", s.Conditions is { } c ? "@ " + c : null }.Where(x => !string.IsNullOrWhiteSpace(x)));

    /// <summary>A deleted unit's promises go with it (inside the unit's delete transaction).</summary>
    internal static void DeleteForUnit(Microsoft.Data.Sqlite.SqliteTransaction transaction, int unitId) =>
        Db.Execute(transaction, "DELETE FROM ContractSpecs WHERE UnitID = $u", ("$u", unitId));

    /// <summary>
    /// The acceptance test whose results are compared: a signed one (<see cref="TestSession.SignedDate"/> set) before a Complete
    /// one before a draft, the newest test date within each; null when the unit has none.
    /// </summary>
    public static TestSession? AcceptanceSession(IEnumerable<TestSession> sessions)
    {
        var acceptance = sessions.Where(s => string.Equals(s.TestType, UnitTimeline.AcceptanceTestType, StringComparison.OrdinalIgnoreCase)).ToList();
        return acceptance.Where(s => s.SignedDate is not null).OrderByDescending(s => s.TestDate).FirstOrDefault()
               ?? acceptance.Where(s => s.Status == TestSession.Complete).OrderByDescending(s => s.TestDate).FirstOrDefault()
               ?? acceptance.OrderByDescending(s => s.TestDate).FirstOrDefault();
    }

    /// <summary>The banner printed on the punch list (PDF and CSV) while the acceptance test is not signed.</summary>
    public const string DraftBanner = "DRAFT – acceptance test not signed";

    /// <summary>
    /// Compares each promise with the acceptance results: a result is found by the promise's TestID, else by its quantity equal to
    /// the test name (case ignored); with several results for one id the latest (highest sort order, then id) is used. A result's unit
    /// is converted to the promise's where known (mGy/µGy, mm/cm, %, kV/kVp), else the verdict is "Units differ". Met or Missed by
    /// the tolerance; a result with a pass or fail but no value is taken as it stands; a promise with no usable tolerance says so; a
    /// missed promise that is not field-comparable is kept apart (<see cref="ContractVerdict.NotComparable"/>) and never lands on the punch list.
    /// </summary>
    public static List<ContractLine> Compare(IReadOnlyList<ContractSpec> specs, IReadOnlyList<TestResult> results)
    {
        var lines = new List<ContractLine>();
        var counted = results.Where(r => !r.LeftOutByRules).OrderByDescending(r => r.SortOrder).ThenByDescending(r => r.Id ?? 0).ToList();
        foreach (var spec in specs)
        {
            var result = counted.FirstOrDefault(r => !string.IsNullOrWhiteSpace(spec.TestId) && string.Equals(r.TestId, spec.TestId!.Trim(), StringComparison.OrdinalIgnoreCase))
                         ?? counted.FirstOrDefault(r => string.Equals(r.TestName.Trim(), spec.Quantity.Trim(), StringComparison.OrdinalIgnoreCase));
            if (result is null)
            {
                lines.Add(new ContractLine(spec, ContractVerdict.NotTested, null, null, null));
                continue;
            }

            var miss = spec.FieldComparable ? ContractVerdict.Missed : ContractVerdict.NotComparable;
            if (result.ResultValue is not { } measured)
            {
                // A pass or fail with no number (a checklist test) is the result.
                var judged = result.Status switch { TestStatus.Pass => ContractVerdict.Met, TestStatus.Fail => miss, _ => ContractVerdict.NotTested };
                lines.Add(new ContractLine(spec, judged, null, null, result.TestName));
                continue;
            }

            var tolerance = ContractTolerance.Parse(spec.Tolerance);
            var promisedUnit = string.IsNullOrWhiteSpace(spec.Unit) ? tolerance.Unit : spec.Unit;
            var factor = ContractUnits.Factor(result.ResultUnit, promisedUnit);
            var toleranceFactor = tolerance.Percent ? 1 : ContractUnits.Factor(tolerance.Unit, promisedUnit);
            if (factor is null || toleranceFactor is null)
            {
                lines.Add(new ContractLine(spec, ContractVerdict.UnitsDiffer, measured, result.ResultUnit, result.TestName));
                continue;
            }

            if (!tolerance.IsUsable(spec.Promised))
            {
                lines.Add(new ContractLine(spec, ContractVerdict.NeedsTolerance, measured, result.ResultUnit, result.TestName));
                continue;
            }

            if (toleranceFactor != 1)
                tolerance = tolerance with { Amount = tolerance.Amount * toleranceFactor, MinusAmount = tolerance.MinusAmount * toleranceFactor };
            var verdict = tolerance.Meets(measured * factor.Value, spec.Promised) ? ContractVerdict.Met : miss;
            lines.Add(new ContractLine(spec, verdict, measured, result.ResultUnit, result.TestName));
        }

        return lines;
    }

    /// <summary>The vendor punch list: the promises that were missed and can be compared in the field, in contract order.</summary>
    public static List<ContractLine> PunchList(IEnumerable<ContractLine> lines) => lines.Where(l => l.Verdict == ContractVerdict.Missed).ToList();

    public static string[] CsvHeaders => ["Quantity", "Promised", "Tolerance", "Unit", "Measured", "Measured unit", "Deviation", "Conditions", "Contract clause", "Result", "Acceptance test"];

    /// <summary>The CSV rows of <paramref name="lines"/> (invariant numbers, so a spreadsheet reads them).</summary>
    public static IEnumerable<IEnumerable<string?>> CsvRows(IEnumerable<ContractLine> lines, bool signed = true)
    {
        var inv = CultureInfo.InvariantCulture;
        foreach (var l in lines)
            yield return [l.Spec.Quantity, l.Spec.Promised?.ToString("0.###", inv), l.Spec.Tolerance, l.Spec.Unit, l.Measured?.ToString("0.###", inv), l.MeasuredUnit,
                l.Measured is { } m && l.Spec.Promised is { } p ? (m - p).ToString("0.###", inv) : "", l.Spec.Conditions, l.Spec.Clause, l.VerdictText, signed ? "Signed" : DraftBanner];
    }
}

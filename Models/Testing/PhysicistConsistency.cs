using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing;

/// <summary>One result as the physicist consistency check reads it: the unit, session, date, the session's physicist and the value.</summary>
public sealed record PhysicistResult(int UnitId, int SessionId, DateTime Date, string Physicist, string TestId, string TestName, double Value, string? Unit);

/// <summary>
/// One physicist's results of one test against everyone else's on the same make and model: counts, means, the difference in percent of
/// the others' mean, Welch's p and its Holm-adjusted value, and whether it is flagged.
/// </summary>
public sealed record PhysicistSpread(string Physicist, int Results, int Units, double Mean, double Sd, int OtherResults, double OtherMean,
    double? DiffPercent, double? P, double? AdjustedP, bool Flagged)
{
    private static readonly CultureInfo C = CultureInfo.CurrentCulture;

    public string MeanText => PhysicistConsistency.Num(Mean);
    public string SdText => Results < 2 ? "—" : PhysicistConsistency.Num(Sd);
    public string DiffText => DiffPercent is { } d ? d.ToString("+0.0;−0.0;0.0", C) + " %" : "—";
    public string PText => AdjustedP is { } p ? PhysicistConsistency.PText(p) : "too few";
    public string CountText => $"{Results.Plural("result")} on {Units.Plural("unit")}";
}

/// <summary>One test of the make and model, split by physicist (each against the others).</summary>
public sealed record ConsistencyTest(string TestId, string TestName, string? Unit, int Results, IReadOnlyList<PhysicistSpread> Physicists)
{
    public bool HasFlag => Physicists.Any(p => p.Flagged);

    /// <summary>"MR SNR (head coil) · 23 results by 4 physicists".</summary>
    public string Title => $"{TestName} · {Results.Plural("result")} by {Physicists.Count.Plural("physicist")}";
}

/// <summary>
/// Physicist consistency check (B3.22, b2 #21): the same test on the same make and model, split by the physicist who measured it. A
/// physicist whose results sit apart from everyone else's is more likely a setup or method difference (noise ROI, chamber position) than
/// a fleet of broken units: worth a conversation, never a verdict. Administrators and senior reviewers only.
/// <para>
/// Statistics: each physicist's values against the pooled values of the other physicists, by Welch's unequal-variance t-test (Welch,
/// Biometrika 34, 1947, 28–35; Satterthwaite degrees of freedom), with the p-values of every comparison of the make and model adjusted by
/// Holm's step-down method for the many tests looked at together (Holm, Scand. J. Statist. 6, 1979, 65–70). Flagged: adjusted p below
/// <see cref="Alpha"/> and a difference of at least <see cref="MinDiffPercent"/> % of the others' mean (statistically and practically
/// apart). A physicist needs <see cref="MinResults"/> results on at least <see cref="MinUnits"/> units (one odd unit does not flag a
/// person), and the others together <see cref="MinResults"/> as well. A physicist flagged in a first pass is left out of the
/// "others" of the second pass, so one physicist far apart does not drag a colleague over the line. Units of one model still differ, so the text says "check the
/// method" rather than "wrong".
/// </para>
/// </summary>
public static class PhysicistConsistency
{
    public const double Alpha = 0.05;
    public const double MinDiffPercent = 5;
    public const int MinResults = 3;
    public const int MinUnits = 2;

    /// <summary>The numeric results of completed (not imported) sessions of the units, with the session's physicist; for-each rows join their base test.</summary>
    public static List<PhysicistResult> Load(IReadOnlyCollection<int> unitIds)
    {
        if (unitIds.Count == 0) return new List<PhysicistResult>();
        return Db.Query($"""
                         SELECT s.UnitID, s.ID, s.TestDate, COALESCE(NULLIF(TRIM(s.Physicist), ''), NULLIF(TRIM(s.SignedBy), '')),
                                r.TestID, r.TestName, r.ResultValue, r.ResultUnit
                         FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID
                         WHERE s.Status = 'Complete' AND s.ImportedDate IS NULL AND r.ResultValue IS NOT NULL
                               AND s.UnitID IN ({string.Join(",", unitIds.Distinct())}) AND {TestManager.NotLeftOutByRules}
                         ORDER BY s.TestDate, s.ID
                         """,
                r => (Unit: r.Int(0) ?? 0, Session: r.Int(1) ?? 0, Date: r.Date(2) ?? DateTime.MinValue, Who: r.Str(3), Id: r.Str(4) ?? "",
                    Name: r.Str(5) ?? "", Value: r.Real(6), Units: r.Str(7)))
            .Where(r => r.Who is not null && r.Value is { } v && double.IsFinite(v))
            .Select(r => new PhysicistResult(r.Unit, r.Session, r.Date, r.Who!, ForEachKinds.BaseId(r.Id), r.Name, r.Value!.Value, r.Units))
            .ToList();
    }

    /// <summary>
    /// Every test with results by at least two physicists, each physicist against the others; flagged tests first. <paramref name="idsOf"/>
    /// joins results under a test's previous ids (as the averages do); null keeps ids as they are.
    /// </summary>
    public static List<ConsistencyTest> Analyse(IReadOnlyList<PhysicistResult> results, Func<string, IReadOnlyList<string>>? idsOf = null)
    {
        // Two passes: a physicist who sits far apart pulls "the others" toward them for everyone else, so the comparisons are made
        // again with the first pass's flagged physicists left out of the reference group (a one-step robust reference).
        var first = Pass(results, idsOf, null);
        var apart = first.SelectMany(t => t.Physicists.Where(p => p.Flagged).Select(p => (t.TestId, p.Physicist))).ToHashSet();
        return apart.Count == 0 ? first : Pass(results, idsOf, apart);
    }

    private static List<ConsistencyTest> Pass(IReadOnlyList<PhysicistResult> results, Func<string, IReadOnlyList<string>>? idsOf,
        HashSet<(string TestId, string Physicist)>? apart)
    {
        string Key(string id) => idsOf?.Invoke(id) is { Count: > 0 } ids ? ids[0] : id;
        var tests = new List<(string Id, string Name, string? Unit, int Count, List<(PhysicistSpread Spread, int Index)> Rows)>();
        var comparisons = new List<(int Test, int Row, double P)>();
        foreach (var test in results.GroupBy(r => Key(r.TestId), StringComparer.OrdinalIgnoreCase))
        {
            var byWho = test.GroupBy(r => r.Physicist.Trim(), StringComparer.OrdinalIgnoreCase).ToList();
            if (byWho.Count < 2) continue;
            var rows = new List<(PhysicistSpread, int)>();
            foreach (var who in byWho.OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                var mine = who.Select(r => r.Value).ToList();
                var others = test.Where(r => !string.Equals(r.Physicist.Trim(), who.Key, StringComparison.OrdinalIgnoreCase) &&
                                             apart?.Contains((test.Key, r.Physicist.Trim())) != true).Select(r => r.Value).ToList();
                if (others.Count == 0) others = test.Where(r => !string.Equals(r.Physicist.Trim(), who.Key, StringComparison.OrdinalIgnoreCase)).Select(r => r.Value).ToList();
                var units = who.Select(r => r.UnitId).Distinct().Count();
                double mean = mine.Average(), otherMean = others.Average();
                double sd = TrendStatistics.Spread(mine)?.Sd ?? 0;
                double? diff = Math.Abs(otherMean) > 1e-12 ? (mean - otherMean) / Math.Abs(otherMean) * 100 : null;
                double? p = mine.Count >= MinResults && units >= MinUnits && others.Count >= MinResults ? Welch(mine, others) : null;
                if (p is { } pv) comparisons.Add((tests.Count, rows.Count, pv));
                rows.Add((new PhysicistSpread(who.Key, mine.Count, units, mean, sd, others.Count, otherMean, diff, p, null, false), rows.Count));
            }

            var first = test.Last();
            tests.Add((test.Key, first.TestName, first.Unit, test.Count(), rows));
        }

        var adjusted = Holm(comparisons.Select(c => c.P).ToList());
        for (var i = 0; i < comparisons.Count; i++)
        {
            var (t, row, _) = comparisons[i];
            var spread = tests[t].Rows[row].Spread;
            var flagged = adjusted[i] < Alpha && spread.DiffPercent is { } d && Math.Abs(d) >= MinDiffPercent;
            tests[t].Rows[row] = (spread with { AdjustedP = adjusted[i], Flagged = flagged }, row);
        }

        return tests.Select(t => new ConsistencyTest(t.Id, t.Name, t.Unit, t.Count, t.Rows.Select(r => r.Spread).ToList()))
            .OrderByDescending(t => t.HasFlag).ThenByDescending(t => t.Results).ThenBy(t => t.TestName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// Welch's two-sided p-value for different means of <paramref name="a"/> and <paramref name="b"/> (each at least two values).
    /// Two samples with no spread at all give 1 when the means are equal and 0 when not.
    /// </summary>
    public static double Welch(IReadOnlyList<double> a, IReadOnlyList<double> b)
    {
        if (a.Count < 2 || b.Count < 2) throw new ArgumentException("Each sample needs two values.");
        double ma = a.Average(), mb = b.Average();
        double va = a.Sum(x => (x - ma) * (x - ma)) / (a.Count - 1), vb = b.Sum(x => (x - mb) * (x - mb)) / (b.Count - 1);
        double sa = va / a.Count, sb = vb / b.Count, se2 = sa + sb;
        if (se2 <= 0) return Math.Abs(ma - mb) < 1e-12 ? 1 : 0;
        var t = (ma - mb) / Math.Sqrt(se2);
        var df = se2 * se2 / (sa * sa / (a.Count - 1) + sb * sb / (b.Count - 1));
        return StudentT.TwoSidedP(t, df);
    }

    /// <summary>Holm's step-down adjusted p-values, in the order given (each at most 1, never below the one before it in rank).</summary>
    public static double[] Holm(IReadOnlyList<double> p)
    {
        var m = p.Count;
        var adjusted = new double[m];
        var running = 0.0;
        foreach (var (value, index, rank) in p.Select((v, i) => (v, i)).OrderBy(x => x.v).Select((x, r) => (x.v, x.i, r)))
        {
            running = Math.Max(running, Math.Min(1, (m - rank) * value));
            adjusted[index] = running;
        }

        return adjusted;
    }

    /// <summary>"Riley reads 12 % higher than the others on 7 results over 4 units (p = 0.01). Check the method before the units."</summary>
    public static string Finding(ConsistencyTest test, PhysicistSpread spread)
    {
        var way = spread.DiffPercent >= 0 ? "higher" : "lower";
        var size = spread.DiffPercent is { } d ? Math.Abs(d).ToString("0", CultureInfo.CurrentCulture) + " % " : string.Empty;
        return $"{spread.Physicist} reads {size}{way} than the others on {test.TestName}: {spread.Results.Plural("result")} over " +
               $"{spread.Units.Plural("unit")} ({PText(spread.AdjustedP ?? 1)}). Compare methods (setup, ROI, chamber position) before blaming the units.";
    }

    /// <summary>"p = 0.012", "p &lt; 0.001".</summary>
    public static string PText(double p) => p < 0.001 ? "p < 0.001" : "p = " + p.ToString(p < 0.01 ? "0.000" : "0.00", CultureInfo.CurrentCulture);

    internal static string Num(double value) => Math.Round(value, 3).ToString("0.###", CultureInfo.CurrentCulture);

    /// <summary>Who may see the check: administrators and senior reviewers (it compares colleagues).</summary>
    public static bool MaySee(User? user) => user is not null && (user.IsAdministrator || user.IsSeniorReviewer);
}

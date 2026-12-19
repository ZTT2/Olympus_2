using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>One result as the physicist consistency check reads it: the unit, session, date, the session's physicist and the value.</summary>
public sealed record PhysicistResult(int UnitId, int SessionId, DateTime Date, string Physicist, string TestId, string TestName, double Value, string? Unit);

/// <summary>
/// One physicist's results of one test against everyone else's on the same make and model: counts, means, the paired difference on the
/// units both measured (<see cref="Diff"/>, in the result's unit, and <see cref="DiffPercent"/> of the others' mean when that mean is far
/// enough from zero for a percentage to mean something; else <see cref="DiffSd"/>, the difference in the others' standard deviations),
/// the paired t-test's p and its Holm-adjusted value, and whether it is flagged.
/// </summary>
public sealed record PhysicistSpread(string Physicist, int Results, int Units, double Mean, double Sd, int OtherResults, double OtherMean,
    double? DiffPercent, double? P, double? AdjustedP, bool Flagged, double? Diff = null, double? DiffSd = null, int SharedUnits = 0, string? Unit = null)
{
    private static readonly CultureInfo C = CultureInfo.CurrentCulture;

    public string MeanText => PhysicistConsistency.Num(Mean);
    public string SdText => Results < 2 ? "—" : PhysicistConsistency.Num(Sd);
    public string DiffText => DiffPercent is { } d ? d.ToString("+0.0;−0.0;0.0", C) + " %"
        : Diff is { } a ? a.ToString("+0.0##;−0.0##;0.0", C) + (Unit is { Length: > 0 } u ? " " + u : string.Empty) : "—";
    public string PText => AdjustedP is { } p ? PhysicistConsistency.PText(p) : "too few";
    public string CountText => $"{Results.Plural("result")} on {Units.Plural("unit")}" + (SharedUnits > 0 ? $", {SharedUnits} shared" : string.Empty);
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
/// Statistics: units of one model still differ, so a physicist is compared with the others only on the units both measured: per shared
/// unit, the physicist's mean minus the others' mean, and a paired (one-sample) t-test of those differences against zero, n − 1 degrees
/// of freedom (Student; any statistics text, e.g. Altman, Practical Statistics for Medical Research, 1991, §9.6). The p-values of every
/// comparison of the make and model are adjusted by Holm's step-down method for the many tests looked at together (Holm, Scand. J.
/// Statist. 6, 1979, 65–70). Results are grouped by test and result unit (a test kept in two units is two comparisons). Flagged: adjusted
/// p below <see cref="Alpha"/> and practically apart: at least <see cref="MinDiffPercent"/> % of the others' mean, or, when that mean is
/// near zero (a CT number of water, an offset: below <see cref="PercentFloorSds"/> of the others' standard deviations), at least
/// <see cref="MinEffectSd"/> of those standard deviations. A physicist needs <see cref="MinResults"/> results and at least
/// <see cref="MinUnits"/> units shared with the others (one odd unit does not flag a person). The most extreme flagged physicist of a
/// test is left out of the others' reference and the comparisons are made again, until no new one is flagged, so one physicist far apart
/// does not drag a colleague over the line. The text says "compare methods" rather than "wrong".
/// </para>
/// </summary>
public static class PhysicistConsistency
{
    public const double Alpha = 0.05;
    public const double MinDiffPercent = 5;
    public const int MinResults = 3;
    public const int MinUnits = 3;

    /// <summary>A percentage is used when the others' mean is at least this many of their standard deviations away from zero.</summary>
    public const double PercentFloorSds = 4;

    /// <summary>Near zero, the smallest difference flagged, in the others' standard deviations.</summary>
    public const double MinEffectSd = 1;

    /// <summary>The numeric results of completed (not imported) sessions of the units, with the session's physicist; each for-each instance stays its own test.</summary>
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
            .Select(r => new PhysicistResult(r.Unit, r.Session, r.Date, r.Who!, r.Id, r.Name, r.Value!.Value, r.Units))
            .ToList();
    }

    /// <summary>
    /// Every test with results by at least two physicists, each physicist against the others; flagged tests first. <paramref name="idsOf"/>
    /// joins results under a test's previous ids (as the averages do); null keeps ids as they are.
    /// </summary>
    public static List<ConsistencyTest> Analyse(IReadOnlyList<PhysicistResult> results, Func<string, IReadOnlyList<string>>? idsOf = null)
    {
        // A physicist who sits far apart pulls "the others" toward them for everyone else, so the comparisons are made again with the most
        // extreme flagged physicist of each test left out of the reference group, one at a time, until no new one is found (a step-wise
        // robust reference; at most a few rounds).
        var apart = new HashSet<(string TestId, string Physicist)>();
        var pass = Pass(results, idsOf, apart);
        for (var round = 0; round < 5; round++)
        {
            var added = false;
            foreach (var test in pass)
            {
                var worst = test.Physicists.Where(p => p.Flagged && !apart.Contains((test.TestId.ToUpperInvariant(), p.Physicist)))
                    .OrderByDescending(p => Math.Abs(p.DiffSd ?? 0)).ThenByDescending(p => Math.Abs(p.DiffPercent ?? 0)).FirstOrDefault();
                if (worst is not null) added |= apart.Add((test.TestId.ToUpperInvariant(), worst.Physicist));
            }
            if (!added) break;
            pass = Pass(results, idsOf, apart);
        }
        return pass;
    }

    private static List<ConsistencyTest> Pass(IReadOnlyList<PhysicistResult> results, Func<string, IReadOnlyList<string>>? idsOf,
        HashSet<(string TestId, string Physicist)>? apart)
    {
        string Key(string id) => idsOf?.Invoke(id) is { Count: > 0 } ids ? ids[0] : id;
        string UnitOf(PhysicistResult r) => (r.Unit ?? string.Empty).Trim();
        var tests = new List<(string Id, string Name, string? Unit, int Count, List<(PhysicistSpread Spread, int Index)> Rows)>();
        var comparisons = new List<(int Test, int Row, double P)>();
        foreach (var test in results.GroupBy(r => (Id: Key(r.TestId).ToUpperInvariant(), Unit: UnitOf(r))))
        {
            var byWho = test.GroupBy(r => r.Physicist.Trim(), StringComparer.OrdinalIgnoreCase).ToList();
            if (byWho.Count < 2) continue;
            var rows = new List<(PhysicistSpread, int)>();
            foreach (var who in byWho.OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                bool IsOther(PhysicistResult r) => !string.Equals(r.Physicist.Trim(), who.Key, StringComparison.OrdinalIgnoreCase);
                var others = test.Where(r => IsOther(r) && apart?.Contains((test.Key.Id, r.Physicist.Trim())) != true).ToList();
                if (others.Count == 0) others = test.Where(IsOther).ToList();
                var mine = who.Select(r => r.Value).ToList();
                var units = who.Select(r => r.UnitId).Distinct().Count();
                double mean = mine.Average(), otherMean = others.Average(r => r.Value);
                double sd = TrendStatistics.Spread(mine)?.Sd ?? 0;

                // paired on the units both measured: the physicist's mean minus the others' mean, per unit
                var otherByUnit = others.GroupBy(r => r.UnitId).ToDictionary(g => g.Key, g => g.Average(r => r.Value));
                var diffs = who.GroupBy(r => r.UnitId).Where(g => otherByUnit.ContainsKey(g.Key))
                    .Select(g => g.Average(r => r.Value) - otherByUnit[g.Key]).ToList();
                var shared = diffs.Count;
                double? diff = shared > 0 ? diffs.Average() : null;
                var sharedOthers = others.Where(r => who.Any(m => m.UnitId == r.UnitId)).Select(r => r.Value).ToList();
                var reference = sharedOthers.Count > 0 ? sharedOthers.Average() : otherMean;
                var otherSd = TrendStatistics.Spread(others.Select(r => r.Value).ToList())?.Sd ?? 0;
                double? percent = diff is { } dv && Math.Abs(reference) > 1e-12 && Math.Abs(reference) >= PercentFloorSds * otherSd ? dv / Math.Abs(reference) * 100 : null;
                double? effect = diff is { } de && otherSd > 0 ? de / otherSd : null;
                double? p = mine.Count >= MinResults && shared >= MinUnits ? Paired(diffs) : null;
                if (p is { } pv) comparisons.Add((tests.Count, rows.Count, pv));
                rows.Add((new PhysicistSpread(who.Key, mine.Count, units, mean, sd, others.Count, otherMean, percent, p, null, false,
                    diff, effect, shared, test.Key.Unit.Length > 0 ? test.Key.Unit : null), rows.Count));
            }

            var latest = test.Last();
            tests.Add((Key(latest.TestId), latest.TestName, test.Key.Unit.Length > 0 ? test.Key.Unit : null, test.Count(), rows));
        }

        var adjusted = Holm(comparisons.Select(c => c.P).ToList());
        for (var i = 0; i < comparisons.Count; i++)
        {
            var (t, row, _) = comparisons[i];
            var spread = tests[t].Rows[row].Spread;
            var apartEnough = spread.DiffPercent is { } d ? Math.Abs(d) >= MinDiffPercent : spread.DiffSd is { } e && Math.Abs(e) >= MinEffectSd;
            tests[t].Rows[row] = (spread with { AdjustedP = adjusted[i], Flagged = adjusted[i] < Alpha && apartEnough }, row);
        }

        return tests.Select(t => new ConsistencyTest(t.Id, t.Name, t.Unit, t.Count, t.Rows.Select(r => r.Spread).ToList()))
            .OrderByDescending(t => t.HasFlag).ThenByDescending(t => t.Results).ThenBy(t => t.TestName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// The paired t-test's two-sided p-value: are the per-unit differences <paramref name="d"/> centred on zero (n − 1 degrees of freedom)?
    /// Differences with no spread give 1 when they are all zero and 0 when not.
    /// </summary>
    public static double Paired(IReadOnlyList<double> d)
    {
        if (d.Count < 2) throw new ArgumentException("A paired test needs two differences.");
        var mean = d.Average();
        var variance = d.Sum(x => (x - mean) * (x - mean)) / (d.Count - 1);
        if (variance <= 0) return Math.Abs(mean) < 1e-12 ? 1 : 0;
        return StudentT.TwoSidedP(mean / Math.Sqrt(variance / d.Count), d.Count - 1);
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

    /// <summary>"Riley reads 12 % higher than the others on MR SNR, on the 4 units both measured (p = 0.01). Compare methods …"</summary>
    public static string Finding(ConsistencyTest test, PhysicistSpread spread)
    {
        var way = (spread.Diff ?? 0) >= 0 ? "higher" : "lower";
        var size = spread.DiffPercent is { } d ? Math.Abs(d).ToString("0", CultureInfo.CurrentCulture) + " % "
            : spread.Diff is { } a ? Num(Math.Abs(a)) + (spread.Unit is { Length: > 0 } u ? " " + u : string.Empty) + " " : string.Empty;
        return $"{spread.Physicist} reads {size}{way} than the others on {test.TestName}, on the {spread.SharedUnits.Plural("unit")} both measured " +
               $"({PText(spread.AdjustedP ?? 1)}). Compare methods (setup, ROI, chamber position) before blaming the units.";
    }

    /// <summary>"p = 0.012", "p &lt; 0.001".</summary>
    public static string PText(double p) => p < 0.001 ? "p < 0.001" : "p = " + p.ToString(p < 0.01 ? "0.000" : "0.00", CultureInfo.CurrentCulture);

    internal static string Num(double value) => Math.Round(value, 3).ToString("0.###", CultureInfo.CurrentCulture);

    /// <summary>Who may see the check: administrators and senior reviewers (it compares colleagues).</summary>
    public static bool MaySee(User? user) => user is not null && (user.IsAdministrator || user.IsSeniorReviewer);
}

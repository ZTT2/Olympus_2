using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing.Faults;

/// <summary>How one test kind read in a session, after combining its tests (worst wins).</summary>
public enum FaultReading
{
    /// <summary>Passed, and not within the marginal share of a limit.</summary>
    Ok,
    /// <summary>Passed within <see cref="ResultMargin.MarginalShare"/> of a limit.</summary>
    Marginal,
    /// <summary>Failed and the value is below the lower limit.</summary>
    Low,
    /// <summary>Failed and the value is above the upper limit.</summary>
    High,
    /// <summary>Failed with no side to name (a checklist, or both sides).</summary>
    Fail,
    /// <summary>
    /// Passed a one-sided limit on a kind marked <see cref="FaultKind.TwoSided"/> (an HVL with only a minimum): not on the limited side,
    /// but not shown unchanged either, so it holds for "pass" and never for "ok" or "off".
    /// </summary>
    PassOneSided
}

/// <summary>One test kind as it read, with the words that show it.</summary>
public sealed record FaultEvidence(string Kind, FaultReading Reading, string Text, IReadOnlyList<string> TestIds);

/// <summary>One next measurement, with what each candidate predicts for it.</summary>
public sealed record FaultMeasurement(string Key, string Text, IReadOnlyList<(string Outcome, IReadOnlyList<string> Faults)> Outcomes);

/// <summary>One likely fault, ranked. <see cref="Score"/> is only for ordering.</summary>
public sealed record FaultCandidate(
    FaultRule Rule, double Score, string Strength, IReadOnlyList<FaultEvidence> Matched, IReadOnlyList<FaultEvidence> Contradicting,
    IReadOnlyList<string> NotMeasured)
{
    public IReadOnlyList<string> FailedTestIds => Matched.Where(m => m.Reading is FaultReading.Low or FaultReading.High or FaultReading.Fail)
        .SelectMany(m => m.TestIds).Distinct().ToList();
}

/// <summary>The finder's answer for one session.</summary>
public sealed record FaultFinding(IReadOnlyList<FaultCandidate> Candidates, FaultMeasurement? Next, bool AnyFailure)
{
    public static FaultFinding None { get; } = new([], null, false);
}

/// <summary>
/// Fault-finder across a visit (B4.09, glossary "Fault-finder"): matches the failed and borderline readings of one session's tests
/// against the fault rules (<see cref="FaultRuleLibrary"/>) and ranks the likely faults, then names the next measurement that best
/// separates the top candidates. Rules only, never an AI guess; a candidate is a lead for the physicist, not a diagnosis. Pure.
/// <para>
/// Ranking: a rule is a candidate when every <c>requires</c> holds. Score = weight × (1 + ½ × share of <c>supports</c> that hold) ×
/// (1 − ½ × share of <c>against</c> that hold). The next measurement is the check whose predicted outcomes split the top candidates
/// most evenly by score (the Gini impurity 1 − Σp² over the outcome groups; candidates with no prediction form one more group).
/// </para>
/// </summary>
public static class FaultFinder
{
    /// <summary>Candidates shown at most.</summary>
    public const int MaxCandidates = 5;

    /// <summary>The first <see cref="MaxCandidates"/> candidates take part in choosing the next measurement.</summary>
    private const int Separated = 4;

    /// <summary>Finds the likely faults for a session of a unit in <paramref name="modalityGroup"/> (a <see cref="ModalityGroup"/> name; null matches only rules for every group).</summary>
    public static FaultFinding Find(IEnumerable<TestResult> results, string? modalityGroup, FaultRuleSet rules)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(rules);
        var list = results.Where(r => !r.LeftOutByRules).ToList();
        var readings = ReadKinds(list, rules);
        var anyFailure = list.Any(r => r.Status == TestStatus.Fail);
        if (!anyFailure) return FaultFinding.None;

        var candidates = new List<FaultCandidate>();
        foreach (var rule in rules.Rules)
        {
            if (rule.Disabled || (rule.Requires is not { Count: > 0 })) continue;
            if (rule.Groups is { Count: > 0 } groups && !groups.Contains(modalityGroup ?? "", StringComparer.OrdinalIgnoreCase)) continue;
            if (!rule.Requires.All(c => Holds(c, readings))) continue;

            var matched = rule.Requires.Concat(rule.Supports ?? []).Where(c => Holds(c, readings)).Select(c => readings[c.Test]).DistinctBy(e => e.Kind).ToList();
            var supports = rule.Supports ?? [];
            var against = rule.Against ?? [];
            var supportShare = supports.Count == 0 ? 0 : supports.Count(c => Holds(c, readings)) / (double)supports.Count;
            var againstHolding = against.Where(c => Holds(c, readings)).ToList();
            var againstShare = against.Count == 0 ? 0 : againstHolding.Count / (double)against.Count;
            var score = rule.Weight * (1 + 0.5 * supportShare) * (1 - 0.5 * againstShare);
            var notMeasured = rule.Requires.Concat(supports).Concat(against).Where(c => !string.IsNullOrWhiteSpace(c?.Test)).Select(c => c.Test)
                .Where(k => !readings.ContainsKey(k)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            candidates.Add(new FaultCandidate(rule, score, Strength(score), matched, againstHolding.Select(c => readings[c.Test]).ToList(), notMeasured));
        }

        var ranked = candidates.Select((c, i) => (c, i)).OrderByDescending(x => x.c.Score).ThenBy(x => x.i).Select(x => x.c).Take(MaxCandidates).ToList();
        return new FaultFinding(ranked, NextMeasurement(ranked, rules.Checks), true);
    }

    /// <summary>"Strong" at 1.3 and above, "Likely" at 0.9 and above, else "Possible".</summary>
    public static string Strength(double score) => score >= 1.3 ? "Strong" : score >= 0.9 ? "Likely" : "Possible";

    /// <summary>How each test kind read (only kinds with at least one finished test).</summary>
    public static Dictionary<string, FaultEvidence> ReadKinds(IReadOnlyList<TestResult> results, FaultRuleSet rules)
    {
        var map = new Dictionary<string, FaultEvidence>(StringComparer.OrdinalIgnoreCase);
        foreach (var (kind, def) in rules.Kinds)
        {
            var found = new List<(TestResult Result, FaultReading Reading)>();
            foreach (var r in results)
            {
                if (!Matches(def, r) || ReadOne(r) is not { } reading) continue;
                if (def.TwoSided && reading == FaultReading.Ok && (r.LimitMin is null || r.LimitMax is null)) reading = FaultReading.PassOneSided;
                found.Add((r, reading));
            }
            if (found.Count == 0) continue;
            var worst = Worst(found.Select(f => f.Reading));
            var shown = found.Where(f => f.Reading == worst).Select(f => f.Result).ToList();
            map[kind] = new FaultEvidence(kind, worst, string.Join("; ", shown.Select(Describe)), found.Select(f => f.Result.TestId).ToList());
        }
        return map;
    }

    private static bool Matches(FaultKind? kind, TestResult result) =>
        kind is not null &&
        ((kind.Ids?.Any(id => !string.IsNullOrWhiteSpace(id) && string.Equals(id, result.TestId, StringComparison.OrdinalIgnoreCase)) ?? false) ||
         (kind.Names?.Any(n => !string.IsNullOrWhiteSpace(n) && (result.TestName ?? "").Contains(n, StringComparison.OrdinalIgnoreCase)) ?? false));

    private static FaultReading? ReadOne(TestResult r)
    {
        if (r.Status == TestStatus.Pass)
            return ResultMargin.IsMarginal(r.Status, r.ResultValue, r.LimitMin, r.LimitMax) ? FaultReading.Marginal : FaultReading.Ok;
        if (r.Status != TestStatus.Fail) return null;
        if (r.ResultValue is { } v)
        {
            if (r.LimitMin is { } lo && (v < lo || (r.LimitMinExclusive && v <= lo))) return FaultReading.Low;
            if (r.LimitMax is { } hi && (v > hi || (r.LimitMaxExclusive && v >= hi))) return FaultReading.High;
        }
        return FaultReading.Fail;
    }

    private static FaultReading Worst(IEnumerable<FaultReading> readings)
    {
        var all = readings.ToList();
        var sides = all.Where(r => r is FaultReading.Low or FaultReading.High or FaultReading.Fail).Distinct().ToList();
        if (sides.Count == 1) return sides[0];
        if (sides.Count > 1) return FaultReading.Fail;
        return all.Contains(FaultReading.Marginal) ? FaultReading.Marginal : all.Contains(FaultReading.Ok) ? FaultReading.Ok : FaultReading.PassOneSided;
    }

    private static bool Holds(FaultCondition c, IReadOnlyDictionary<string, FaultEvidence> readings)
    {
        if (c is null || string.IsNullOrWhiteSpace(c.Test) || c.State is null || !readings.TryGetValue(c.Test, out var e)) return false;
        return c.State.Trim().ToLowerInvariant() switch
        {
            "ok" => e.Reading == FaultReading.Ok,
            "pass" => e.Reading is FaultReading.Ok or FaultReading.Marginal or FaultReading.PassOneSided,
            "marginal" => e.Reading == FaultReading.Marginal,
            "fail" => e.Reading is FaultReading.Low or FaultReading.High or FaultReading.Fail,
            "low" => e.Reading == FaultReading.Low,
            "high" => e.Reading == FaultReading.High,
            "off" => e.Reading is not (FaultReading.Ok or FaultReading.PassOneSided),
            _ => false
        };
    }

    private static string Describe(TestResult r)
    {
        var value = r.ResultValue is { } v
            ? " " + v.ToString("0.###", CultureInfo.CurrentCulture) + (string.IsNullOrWhiteSpace(r.ResultUnit) ? "" : " " + r.ResultUnit)
            : "";
        return $"{r.TestName}{value} ({r.Status})";
    }

    /// <summary>
    /// The check that best separates the top candidates (see the class summary), or for a single candidate its first check as a way to
    /// confirm it. Null when no candidate predicts anything or the checks are not in <paramref name="checks"/>.
    /// </summary>
    public static FaultMeasurement? NextMeasurement(IReadOnlyList<FaultCandidate> ranked, IReadOnlyDictionary<string, string> checks)
    {
        var top = ranked.Take(Separated).ToList();
        if (top.Count == 0) return null;
        var keys = top.SelectMany(c => c.Rule.Predicts?.Keys ?? Enumerable.Empty<string>()).Where(checks.ContainsKey)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (keys.Count == 0) return null;
        var total = top.Sum(c => c.Score);
        if (total <= 0) return null;
        string? bestKey = null;
        var bestSeparation = -1.0;
        foreach (var key in keys)
        {
            var groups = top.GroupBy(c => c.Rule.Predicts is { } p && p.TryGetValue(key, out var o) ? o : "").ToList();
            var separation = 1 - groups.Sum(g => Math.Pow(g.Sum(c => c.Score) / total, 2));
            // Ties keep the earlier key: the one the best-ranked candidate lists first.
            if (separation > bestSeparation + 1e-9) (bestKey, bestSeparation) = (key, separation);
        }

        if (top.Count == 1)
            bestKey = top[0].Rule.Predicts!.Keys.First(checks.ContainsKey);
        var outcomes = top.Where(c => c.Rule.Predicts is { } p && p.ContainsKey(bestKey!))
            .GroupBy(c => c.Rule.Predicts![bestKey!])
            .Select(g => (g.Key, (IReadOnlyList<string>)g.Select(c => c.Rule.Fault).ToList())).ToList();
        return new FaultMeasurement(bestKey!, checks[bestKey!], outcomes);
    }

    /// <summary>
    /// The text added to notes on request: the candidate, why, its evidence and the next measurement. Marked as the fault-finder's rules
    /// (never AI-made).
    /// </summary>
    public static string NoteText(FaultCandidate candidate, FaultMeasurement? next)
    {
        var text = $"Fault-finder ({candidate.Strength.ToLowerInvariant()}): {candidate.Rule.Fault}. Seen: {string.Join("; ", candidate.Matched.Select(m => m.Text))}.";
        if (next is not null) text += " Next measurement: " + next.Text;
        return text;
    }
}

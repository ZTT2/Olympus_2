using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One stored test session to replay (B4.07): the session with its stored results, and where it was done.</summary>
/// <param name="Session">The stored test session (complete or imported), with its results.</param>
/// <param name="Site">The site's name.</param>
/// <param name="Unit">The unit's label.</param>
/// <param name="Make">The unit's make, for the proposed suite's make layer.</param>
/// <param name="Model">The unit's model, for the proposed suite's make + model layer.</param>
public sealed record LimitReplaySession(TestSession Session, string Site, string Unit, string? Make, string? Model);

/// <summary>
/// One stored result whose Pass or Fail the proposed limits would turn round (B4.07): where and when, the stored value, the limits it was
/// judged by and the proposed ones. Nothing stored changes.
/// </summary>
public sealed record LimitReplayChange(int SessionId, string Site, string Unit, DateTime TestDate, string TestName, string ValueText,
    string OldLimit, string NewLimit, string Before, string After)
{
    /// <summary>True for Pass → Fail (the change to read first).</summary>
    public bool IsNewFail => string.Equals(After, TestStatus.Fail, StringComparison.Ordinal);

    /// <summary>"Pass → Fail".</summary>
    public string ChangeText => $"{Before} → {After}";

    public string DateText => TestDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>What a limit replay found (B4.07): how many stored results it judged again, on how many units, the ones that change, and the ones it could not judge with the reason.</summary>
public sealed record LimitReplayResult(string SourceName, int Results, int Units, IReadOnlyList<LimitReplayChange> Changes,
    IReadOnlyDictionary<string, int> Skipped)
{
    public int NewFails => Changes.Count(c => c.IsNewFail);
    public int NewPasses => Changes.Count - NewFails;
    public int SkippedCount => Skipped.Values.Sum();

    /// <summary>"Replayed 412 results on 38 units: 6 would change (4 Pass → Fail, 2 Fail → Pass)."</summary>
    public string Summary
    {
        get
        {
            if (Results == 0 && SkippedCount == 0) return "No stored result of these tests to replay.";
            var head = $"Replayed {Results.Plural("result")} on {Units.Plural("unit")}";
            if (Changes.Count == 0) return head + ": no Pass or Fail would change.";
            return head + $": {Changes.Count} would change ({NewFails} Pass → Fail, {NewPasses} Fail → Pass).";
        }
    }

    /// <summary>"3 results not replayed: 2 limits read an input page · 1 the units differ."; empty when every result was replayed.</summary>
    public string SkippedText => SkippedCount == 0 ? string.Empty
        : $"{SkippedCount.Plural("result")} not replayed: " + string.Join(" · ", Skipped.OrderByDescending(s => s.Value).Select(s => $"{s.Value} {s.Key}")) + ".";
}

/// <summary>The proposed limits one stored result is judged by: Pass or Fail (null with a reason when they cannot be worked out) and how they read.</summary>
public sealed record ProposedVerdict(bool? Passed, string LimitText, string? Skip)
{
    public static ProposedVerdict Skipped(string reason) => new(null, string.Empty, reason);
}

/// <summary>Where proposed limits come from (B4.07): a suite draft or version, or a requirement set. Returns null for a result it has no limit for.</summary>
public abstract class LimitReplaySource
{
    /// <summary>"CT · Draft" or "ACR CT annual physicist survey".</summary>
    public abstract string Name { get; }

    /// <summary>The proposed verdict on a stored result's value; null when the source has no limit for this test (not an affected test).</summary>
    public abstract ProposedVerdict? Judge(LimitReplaySession session, TestResult stored, double value);
}

/// <summary>
/// Limit replay (B4.07, glossary): every stored Pass or Fail result of the affected tests, judged again by proposed limits with the stored
/// value kept, to see what adopting the limits would turn round before they are adopted. Read-only and pure: nothing stored changes.
/// A Recorded, Not performed or Incomplete result, or one without a value, is not judged.
/// </summary>
public static class LimitReplay
{
    public static LimitReplayResult Run(LimitReplaySource source, IEnumerable<LimitReplaySession> sessions)
    {
        var changes = new List<LimitReplayChange>();
        var skipped = new Dictionary<string, int>(StringComparer.Ordinal);
        var units = new HashSet<int>();
        var results = 0;
        foreach (var replay in sessions)
        foreach (var stored in replay.Session.Results)
        {
            if (stored.LeftOutByRules || stored.ResultValue is not { } value || !IsJudged(stored.Status)) continue;
            var verdict = source.Judge(replay, stored, value);
            if (verdict is null) continue;
            if (verdict.Passed is not { } passed)
            {
                skipped[verdict.Skip ?? "the limits could not be worked out"] = skipped.GetValueOrDefault(verdict.Skip ?? "the limits could not be worked out") + 1;
                continue;
            }

            results++;
            units.Add(replay.Session.UnitId);
            var after = passed ? TestStatus.Pass : TestStatus.Fail;
            if (string.Equals(after, stored.Status, StringComparison.Ordinal)) continue;
            changes.Add(new LimitReplayChange(replay.Session.Id ?? 0, replay.Site, replay.Unit, replay.Session.TestDate, stored.TestName,
                ValueText(stored, value), OldLimitText(stored), verdict.LimitText, stored.Status, after));
        }

        changes.Sort((a, b) =>
        {
            var bySite = string.Compare(a.Site, b.Site, StringComparison.CurrentCultureIgnoreCase);
            if (bySite != 0) return bySite;
            var byUnit = string.Compare(a.Unit, b.Unit, StringComparison.CurrentCultureIgnoreCase);
            return byUnit != 0 ? byUnit : b.TestDate.CompareTo(a.TestDate);
        });
        return new LimitReplayResult(source.Name, results, units.Count, changes, skipped);
    }

    internal static bool IsJudged(string status) => status is TestStatus.Pass or TestStatus.Fail;

    /// <summary>The value as judged: rounded to the result's decimals, with its unit.</summary>
    internal static string ValueText(TestResult stored, double value) =>
        TestFormat.Number(value, stored.Decimals) + (string.IsNullOrWhiteSpace(stored.ResultUnit) ? "" : " " + stored.ResultUnit);

    /// <summary>The limits the result was judged by when it was stored; "Pass condition" when it had no numeric limit.</summary>
    internal static string OldLimitText(TestResult stored) =>
        stored.LimitMin is null && stored.LimitMax is null
            ? "Pass condition"
            : TestFormat.Limits(stored.LimitMin, stored.LimitMax, stored.Decimals, stored.ResultUnit, false, stored.LimitMinExclusive, stored.LimitMaxExclusive);

    /// <summary>The test a stored result belongs to in <paramref name="tests"/>: by id or a previous id, a for-each row by its base id.</summary>
    internal static SuiteTest? Find(IEnumerable<SuiteTest> tests, string storedId)
    {
        var id = ForEachKinds.BaseId(storedId);
        return tests.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)
                                         || t.PreviousIds?.Contains(id, StringComparer.OrdinalIgnoreCase) == true);
    }
}

/// <summary>
/// Proposed limits from a suite definition (a draft, or a newer or older version): the test's limits after the unit's make and model
/// layers, worked out by the suite engine (<see cref="SuiteTestEvaluator.EvaluateLimits"/>) on the stored readings, the unit attributes the
/// session was created with, the other stored results of the session and the suite constants. Limits that read an input page are not
/// replayed (the stored readings do not rebuild the page). A result whose limits come out the same as stored keeps its stored status.
/// </summary>
public sealed class SuiteLimitSource : LimitReplaySource
{
    private readonly SuiteDefinition _definition;
    private readonly Dictionary<string, ResolvedSuite> _resolved = new(StringComparer.OrdinalIgnoreCase);

    public SuiteLimitSource(SuiteDefinition definition, string name)
    {
        _definition = definition;
        Name = name;
    }

    public override string Name { get; }

    public override ProposedVerdict? Judge(LimitReplaySession session, TestResult stored, double value)
    {
        var key = (session.Make ?? "") + "\u0001" + (session.Model ?? "");
        if (!_resolved.TryGetValue(key, out var resolved)) _resolved[key] = resolved = SuiteResolver.TestsFor(_definition, session.Make, session.Model);
        if (LimitReplay.Find(resolved.TestList, stored.TestId) is not { } test) return null;
        if (test.IsChecklist || test.IsInformational || !SuiteCoverage.GivesPassOrFail(test)) return null;
        if (ReadsPage(test)) return ProposedVerdict.Skipped("limits read an input page");

        var others = new Dictionary<string, SuiteTestResult>(StringComparer.Ordinal);
        foreach (var r in session.Session.Results.Where(r => !ReferenceEquals(r, stored)))
            others.TryAdd(r.TestId, new SuiteTestResult(r.TestId, r.TestName, new TestEvaluation(r.ResultValue, r.Status, string.Empty),
                r.ResultValue, r.ResultValue, r.LimitMin, r.LimitMax, null));
        var unit = UnitAttributeReader.FromSnapshot(session.Session.UnitAttributes, session.Session.UnitType);
        var (scope, _, _) = SuiteTestEvaluator.ScopeFor(test, stored.Inputs, resolved.Constants, others, unit, null, null, session.Session.Rules);
        var decimals = Math.Clamp(test.Decimals, 0, 6);
        var compared = Math.Round(value, decimals, MidpointRounding.ToEven);
        scope.Result = compared;
        LimitVerdict verdict;
        try
        {
            verdict = SuiteTestEvaluator.EvaluateLimits(test, scope, compared);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or FormatException)
        {
            return ProposedVerdict.Skipped("the limits could not be worked out");
        }

        if (verdict.Error is not null || verdict.Passed is not { } passed)
            return ProposedVerdict.Skipped(verdict.Error?.IsNotPerformed == true ? "limits read a test that was not performed" : "the limits could not be worked out from the stored readings");
        var limits = test.Limits!;
        var text = !string.IsNullOrWhiteSpace(limits.Pass)
            ? "Pass condition: " + limits.Pass!.Trim()
            : TestFormat.Limits(verdict.Min, verdict.Max, test.Decimals, test.ResultUnit, false, limits.MinExclusive, limits.MaxExclusive);
        // Same limits as stored: the stored status stands (the replay is about the limits, not about a changed rounding or formula).
        if (string.IsNullOrWhiteSpace(limits.Pass) && Same(verdict.Min, stored.LimitMin) && Same(verdict.Max, stored.LimitMax)
            && limits.MinExclusive == stored.LimitMinExclusive && limits.MaxExclusive == stored.LimitMaxExclusive)
            return new ProposedVerdict(stored.Status == TestStatus.Pass, text, null);
        return new ProposedVerdict(passed, text, null);
    }

    private static bool Same(double? a, double? b) => a is null ? b is null : b is not null && Math.Abs(a.Value - b.Value) < 1e-9;

    private static bool ReadsPage(SuiteTest test) =>
        new[] { test.Limits?.Pass, test.Limits?.Min, test.Limits?.Max }
            .Any(l => !string.IsNullOrWhiteSpace(l) && l.Contains("{data.", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Proposed limits from a requirement set (SUI.04, e.g. "ACR CT annual physicist survey"): a stored result of a test mapped to one of the
/// set's requirements in <paramref name="mapping"/> (the suite definition whose mapping counts) is judged by that requirement's numbers:
/// at most, at least, a range, a deviation within ± the tolerance (only for a test whose limits are already ± a number, so its result is a
/// deviation), or a percent difference within ± the tolerance (only for a test with a % result and ± limits). A checklist or recorded-only
/// requirement has no number to replay; a result in another unit than the requirement's is not judged.
/// </summary>
public sealed class RequirementLimitSource : LimitReplaySource
{
    private readonly RequirementSet _set;
    private readonly IReadOnlyList<AccreditationRequirement> _requirements;
    private readonly SuiteDefinition _mapping;

    public RequirementLimitSource(RequirementDataset dataset, RequirementSet set, SuiteDefinition mapping)
    {
        _set = set;
        _requirements = dataset.In(set.Id);
        _mapping = mapping;
    }

    public override string Name => _set.Name;

    public override ProposedVerdict? Judge(LimitReplaySession session, TestResult stored, double value)
    {
        if (LimitReplay.Find(_mapping.Tests, stored.TestId) is not { } test) return null;
        var requirement = _requirements.FirstOrDefault(r => SuiteCoverage.Maps(test, r.Id));
        if (requirement is null || requirement.Kind is RequirementKinds.Check or RequirementKinds.Info) return null;
        var unit = requirement.Kind == RequirementKinds.Percent ? "%" : requirement.Unit;
        if (!string.IsNullOrWhiteSpace(unit) && !string.IsNullOrWhiteSpace(test.ResultUnit)
            && !string.Equals(unit.Trim(), test.ResultUnit.Trim(), StringComparison.OrdinalIgnoreCase))
            return ProposedVerdict.Skipped("the test's unit differs from the requirement's");
        double? min, max;
        switch (requirement.Kind)
        {
            case RequirementKinds.Max: (min, max) = (null, requirement.Max); break;
            case RequirementKinds.Min: (min, max) = (requirement.Min, null); break;
            case RequirementKinds.Range: (min, max) = (requirement.Min, requirement.Max); break;
            default:
                // abs and pct: ± the tolerance around 0, which fits only a result that is itself a deviation (the test's own limits are ± a number).
                var lo = TestUsage.Literal(test.Limits?.Min);
                var hi = TestUsage.Literal(test.Limits?.Max);
                if (lo is null || hi is null || Math.Abs(lo.Value + hi.Value) > 1e-9 || requirement.Max is null)
                    return ProposedVerdict.Skipped("the test's result is not a deviation the requirement's ± tolerance fits");
                (min, max) = (-requirement.Max, requirement.Max);
                break;
        }

        var compared = Math.Round(value, Math.Clamp(stored.Decimals, 0, 6), MidpointRounding.ToEven);
        var text = TestFormat.Limits(min, max, stored.Decimals, unit ?? stored.ResultUnit) + " (" + requirement.Reference + ")";
        return new ProposedVerdict(TestFormat.WithinLimits(compared, min, max), text, null);
    }
}

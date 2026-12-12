using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One stored result whose status the draft would change (SUI.01).</summary>
/// <param name="SessionId">The test session.</param>
/// <param name="Unit">The unit's name, as the session list shows it.</param>
/// <param name="TestDate">The session's test date.</param>
/// <param name="TestName">The test.</param>
/// <param name="Before">The status the published version gives (or the stored status for a test it does not have).</param>
/// <param name="After">The status the draft gives.</param>
public sealed record SuiteImpactChange(int SessionId, string Unit, DateTime TestDate, string TestName, string Before, string After)
{
    /// <summary>"CT 2 · 3 Mar 2026 · kVp accuracy: Pass → Fail".</summary>
    public string Text => $"{Unit} · {TestDate:d MMM yyyy} · {TestName}: {Before} → {After}";

    /// <summary>True for a change to Fail (the one to read first).</summary>
    public bool IsNewFail => string.Equals(After, TestStatus.Fail, StringComparison.Ordinal);
}

/// <summary>What re-running a draft on recent sessions found (SUI.01).</summary>
public sealed record SuiteImpactResult(int Sessions, int Results, IReadOnlyList<SuiteImpactChange> Changes)
{
    /// <summary>"Checked 120 results in 10 sessions: 3 would change (2 to Fail)." or "…: none would change."</summary>
    public string Summary
    {
        get
        {
            if (Sessions == 0) return "No completed tests of this modality to check yet.";
            var head = $"Checked {Results} {(Results == 1 ? "result" : "results")} in {Sessions} {(Sessions == 1 ? "test" : "tests")}";
            if (Changes.Count == 0) return head + ": no result would change.";
            var fails = Changes.Count(c => c.IsNewFail);
            return head + $": {Changes.Count} would change" + (fails > 0 ? $" ({fails} to Fail)." : ".");
        }
    }
}

/// <summary>
/// Impact preview before publish (SUI.01): re-runs the draft's tests on the readings stored in the most recent completed test sessions of
/// its modality and lists the results whose status would change. Each result is worked out with the published version and with the draft
/// on the same readings, so only what the draft changes shows (the suite's make and model layers and other tests' results are not applied
/// to either side; a result either side cannot work out is skipped).
/// </summary>
public static class SuiteImpact
{
    /// <summary>How many recent sessions are checked by default.</summary>
    public const int DefaultSessions = 20;

    /// <summary>Compares the draft with the published version on the given sessions. Pure.</summary>
    public static SuiteImpactResult Compare(SuiteDefinition draft, SuiteDefinition? published, IReadOnlyList<(TestSession Session, string Unit)> sessions)
    {
        var changes = new List<SuiteImpactChange>();
        var results = 0;
        foreach (var (session, unit) in sessions)
        foreach (var stored in session.Results.Where(r => !r.LeftOutByRules))
        {
            var test = draft.Tests.FirstOrDefault(t => Matches(t, stored.TestId));
            if (test is null || string.Equals(stored.Status, TestStatus.NotPerformed, StringComparison.Ordinal)) continue;
            results++;
            var after = Status(test, stored.Inputs, draft.Constants);
            var old = published?.Tests.FirstOrDefault(t => Matches(t, stored.TestId));
            var before = old is null ? stored.Status : Status(old, stored.Inputs, published!.Constants);
            if (before is null || after is null || string.Equals(before, after, StringComparison.Ordinal)) continue;
            changes.Add(new SuiteImpactChange(session.Id ?? 0, unit, session.TestDate, test.Name, before, after));
        }
        changes.Sort((a, b) => (b.IsNewFail.CompareTo(a.IsNewFail)) is var byFail and not 0 ? byFail : b.TestDate.CompareTo(a.TestDate));
        return new SuiteImpactResult(sessions.Count, results, changes);
    }

    private static bool Matches(SuiteTest test, string id) =>
        string.Equals(test.Id, id, StringComparison.OrdinalIgnoreCase) || test.PreviousIds?.Contains(id, StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>The status a test gives on stored readings; null when it cannot be worked out without more context (Incomplete).</summary>
    private static string? Status(SuiteTest test, IReadOnlyDictionary<string, string?> inputs, IReadOnlyList<SuiteConstant> constants)
    {
        try
        {
            var status = SuiteTestEvaluator.Evaluate(test, inputs, constants).Evaluation.Status;
            return string.Equals(status, TestStatus.Incomplete, StringComparison.Ordinal) ? null : status;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>The most recent completed test sessions of <paramref name="modality"/> with their results, newest first, and each unit's name.</summary>
    public static List<(TestSession Session, string Unit)> RecentSessions(string? modality, int count = DefaultSessions)
    {
        var canonical = Modalities.Normalize(modality);
        if (canonical is null) return new();
        var rows = Db.Query("""
                            SELECT s.ID, s.UnitType, TRIM(COALESCE(u.Make, '') || ' ' || COALESCE(u.Model, '') || COALESCE(' · ' || NULLIF(u.LocalID, ''), '')) FROM TestSessions s LEFT JOIN Units u ON u.ID = s.UnitID
                            WHERE s.Status = 'Complete' ORDER BY s.TestDate DESC, s.ID DESC
                            """, r => (Id: r.Int(0) ?? 0, Type: r.Str(1), Unit: r.Str(2).NullIfBlank() ?? "Unit"));
        var result = new List<(TestSession, string)>();
        foreach (var row in rows.Where(r => Modalities.Normalize(r.Type) == canonical).Take(count))
            if (TestManager.GetSession(row.Id) is { } session) result.Add((session, row.Unit));
        return result;
    }
}

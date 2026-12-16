using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Where Start from last and Copy previous readings take each test's readings from (finding A09-01). The root is the unit's
/// newest Complete full test session (one that is not a retest); a retest holds only some tests, so each test takes the
/// newest stored result among the root and the Complete test sessions after it, matched through the test's id history
/// (<see cref="ResolvedSuite.IdsOf"/>). Draft test sessions are never a source. Nothing here is saved.
/// </summary>
public sealed class LatestResults
{
    private readonly ResolvedSuite? _resolved;

    private LatestResults(List<TestSession> sessions, ResolvedSuite? resolved)
    {
        Sessions = sessions;
        _resolved = resolved;
    }

    /// <summary>The test sessions walked, newest first: the Complete test sessions after the root, then the root.</summary>
    public IReadOnlyList<TestSession> Sessions { get; }

    /// <summary>
    /// The full test session the walk starts from; its stamp is what the Start from last notice compares with. When the unit has
    /// only retests, the oldest of them.
    /// </summary>
    public TestSession Root => Sessions[^1];

    /// <summary>
    /// The walk for a unit, or null when it has no Complete test session. <paramref name="resolved"/> gives the id history (null:
    /// a test matches only its own id) and, when a session's own suite version can't be resolved, the size of its suite.
    /// <paramref name="beforeSessionId"/> (the test session being edited) leaves out that session and every one after it in
    /// (test date, id) order, so a test never copies from a test saved after it on the same day; <paramref name="onOrBefore"/>
    /// leaves out test sessions after that day.
    /// </summary>
    public static LatestResults? For(int unitId, ResolvedSuite? resolved, int? beforeSessionId = null, DateTime? onOrBefore = null, bool sameUnit = false)
    {
        var last = onOrBefore?.Date.AddDays(1).AddTicks(-1);
        var all = TestManager.GetSessions(unitId);   // newest first: test date, then id
        var start = beforeSessionId is { } before ? all.FindIndex(s => s.Id == before) + 1 : 0;
        var compared = sameUnit ? RecordedPlaces.ComparedWith(unitId, beforeSessionId) : null;
        var walked = new List<TestSession>();
        foreach (var summary in all.Skip(start))
        {
            if (compared is not null && !compared.Contains(summary.Id ?? 0)) continue;
            if (!summary.IsComplete || summary.Id is not { } id || summary.TestDate > last) continue;
            if (TestManager.GetSession(id) is not { } session) continue;
            walked.Add(session.Counted());   // never a row kept for a test its rules leave out
            if (!IsRetest(session, resolved)) break;
        }

        return walked.Count == 0 ? null : new LatestResults(walked, resolved);
    }

    /// <summary>
    /// True for a retest: a session linked to the one it retests, or an orphaned retest (its original was deleted, so the link is
    /// gone) that holds fewer tests than its suite.
    /// </summary>
    private static bool IsRetest(TestSession session, ResolvedSuite? resolved)
    {
        if (session.RetestOfSessionId is not null) return true;
        if (session.AssignmentSource != AssignmentSources.Retest) return false;
        var size = ReleaseManager.AssignmentFor(session)?.Resolved?.TestList.Count ?? resolved?.TestList.Count;
        return size is { } count && session.Results.Count < count;
    }

    /// <summary>The ids a suite test's stored results may have: its id, then its previous ids.</summary>
    public IReadOnlyList<string> IdsOf(string testId) => _resolved?.IdsOf(testId) ?? new[] { testId };

    /// <summary>
    /// The newest stored result of a test that holds readings and the test session it is in, or null when no session walked
    /// holds one. A result that is Not performed, has no readings, or that <paramref name="accept"/> refuses (a checklist where
    /// a numeric test is wanted) is passed over for an older one.
    /// </summary>
    public (TestResult Result, TestSession Session)? Find(string testId, Func<TestResult, bool>? accept = null)
    {
        var ids = IdsOf(testId);
        foreach (var session in Sessions)
        foreach (var id in ids)
            if (session.Results.FirstOrDefault(r => string.Equals(r.TestId, id, StringComparison.OrdinalIgnoreCase)) is { } result
                && HasReadings(result) && accept?.Invoke(result) != false)
                return (result, session);
        return null;
    }

    private static bool HasReadings(TestResult result) =>
        result.Status != TestStatus.NotPerformed && result.Inputs.Values.Any(v => !string.IsNullOrWhiteSpace(v));

    /// <summary>
    /// The test sessions an input page is copied from, newest first: an owned page from its owning test's session alone; a shared
    /// page from every session walked that holds any of its readers (each cell from the newest that has a value for it, since a
    /// retest's copy of a shared page can be partial). Empty when none does.
    /// </summary>
    public IReadOnlyList<TestSession> PageSources(SuitePage page, IReadOnlySet<string> readers)
    {
        if (page.Test is { } owner) return Find(owner)?.Session is { } session ? new[] { session } : Array.Empty<TestSession>();
        var ids = new HashSet<string>(readers.SelectMany(IdsOf), StringComparer.OrdinalIgnoreCase);
        return Sessions.Where(s => s.Results.Any(r => ids.Contains(r.TestId))).ToList();
    }
}

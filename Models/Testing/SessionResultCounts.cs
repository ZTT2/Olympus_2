using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>How many of a test session's judged results passed, and the names of those that failed.</summary>
/// <param name="Passed">Results with status Pass.</param>
/// <param name="Judged">Results with status Pass or Fail (Recorded, Incomplete and Not performed are not judged).</param>
/// <param name="FailedTests">The names of the failed tests, in the session's order.</param>
public sealed record SessionResultCount(int Passed, int Judged, IReadOnlyList<string> FailedTests)
{
    public int Failed => Judged - Passed;

    /// <summary>"15 of 16 passed".</summary>
    public string Text => $"{Passed} of {Judged} passed";
}

/// <summary>
/// Reads the pass and fail counts of several test sessions at once (Site Workspace decision). Results the session's rules leave
/// out are not counted, as in the session itself.
/// </summary>
public static class SessionResultCounts
{
    public static Dictionary<int, SessionResultCount> For(IReadOnlyCollection<int> sessionIds)
    {
        var counts = new Dictionary<int, SessionResultCount>();
        if (sessionIds.Count == 0) return counts;
        var ids = string.Join(",", sessionIds.Distinct());
        var rows = Db.Query($"""
                             SELECT r.SessionID, r.Status, r.TestName FROM TestResults r
                             WHERE r.SessionID IN ({ids}) AND r.Status IN ('{TestStatus.Pass}', '{TestStatus.Fail}')
                               AND {TestManager.NotLeftOutByRules}
                             ORDER BY r.SessionID, r.SortOrder, r.ID
                             """,
            r => (Session: r.Int(0) ?? 0, Status: r.Str(1), Name: r.Str(2) ?? string.Empty));
        foreach (var session in rows.GroupBy(r => r.Session))
        {
            var list = session.ToList();
            var failed = list.Where(r => r.Status == TestStatus.Fail).Select(r => r.Name).ToList();
            counts[session.Key] = new SessionResultCount(list.Count - failed.Count, list.Count, failed);
        }

        return counts;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>Where one unit of a survey stands, worked out from its test sessions (and the survey's skips).</summary>
public enum SurveyUnitState
{
    /// <summary>No test today and no draft: still to test.</summary>
    ToDo,

    /// <summary>A Draft test session (of any day): the survey resumes it.</summary>
    InProgress,

    /// <summary>A test completed on the survey day, not signed yet.</summary>
    Completed,

    /// <summary>A test completed on the survey day and signed.</summary>
    Signed,

    /// <summary>Skipped in this survey, with a reason (no test completed today).</summary>
    Skipped
}

/// <summary>One unit of a survey: its due date and state (null when it can't be worked out), where it stands, its test session and its skip reason.</summary>
public sealed record SurveyUnit(Units Unit, DueItem? Due, SurveyUnitState State, TestSession? Session, string? SkipReason = null)
{
    /// <summary>Still to test: To do or In progress (a skipped unit is not).</summary>
    public bool IsOpen => State is SurveyUnitState.ToDo or SurveyUnitState.InProgress;

    /// <summary>A test completed on the survey day (signed or not).</summary>
    public bool IsDone => State is SurveyUnitState.Completed or SurveyUnitState.Signed;
}

/// <summary>
/// The survey of a site visit: one screen that walks through the visit's units in turn (most urgent first, as the plan orders
/// them), each unit's test opened in place. Where a unit stands is read from its test sessions: nothing is stored for the survey
/// itself; the skips (with their reasons) are kept by the open survey only.
/// </summary>
public static class SiteSurvey
{
    /// <summary>
    /// The survey's units: those of <paramref name="order"/> first (the units the survey started with, so a unit that drops off the
    /// plan once tested keeps its place), then the plan's units (<see cref="SiteVisit.Plan"/>) not in it, then any other unit of the
    /// site with a test completed on the day or a draft. Each with its state.
    /// </summary>
    public static List<SurveyUnit> Read(int siteId, DateTime day, IReadOnlyList<int> order, IReadOnlyDictionary<int, string> skipped)
    {
        var site = EquipmentManager.GetSite(siteId);
        if (site is null) return new List<SurveyUnit>();
        var units = EquipmentManager.GetUnits().Where(u => u.SiteID == siteId && u.id is not null).ToDictionary(u => u.id!.Value);
        var due = TestSchedule.GetSchedule(units.Values.ToList(), new[] { site }, day).ToDictionary(d => d.Unit.id!.Value);
        var plan = SiteVisit.Plan(siteId, day).Select(p => p.Unit.id!.Value).ToList();
        var sessions = units.Keys.ToDictionary(id => id, id => TestManager.GetSessions(id).Where(s => !s.IsImported).ToList());

        var ids = order.Where(units.ContainsKey).Distinct().ToList();
        ids.AddRange(plan.Where(id => !ids.Contains(id)));
        ids.AddRange(units.Keys.Where(id => !ids.Contains(id) && sessions[id].Any(s => !s.IsComplete || s.TestDate.Date == day.Date)));

        var result = new List<SurveyUnit>();
        foreach (var id in ids)
        {
            var reason = skipped.GetValueOrDefault(id);
            var (state, session) = StateOf(sessions[id], day, reason is not null);
            // A completed test is read with its results, for the counts of the finish step.
            if (session is { IsComplete: true, Id: { } sessionId }) session = TestManager.GetSession(sessionId) ?? session;
            result.Add(new SurveyUnit(units[id], due.GetValueOrDefault(id), state, session,
                state == SurveyUnitState.Skipped ? reason : null));
        }

        return result;
    }

    /// <summary>
    /// Where a unit stands: a test completed on <paramref name="day"/> (the newest) makes it Completed or Signed; otherwise a skip
    /// makes it Skipped, a draft (the newest, any day) In progress, and nothing To do. The session is the one the survey opens.
    /// </summary>
    public static (SurveyUnitState State, TestSession? Session) StateOf(IEnumerable<TestSession> sessions, DateTime day, bool skipped)
    {
        var list = sessions.Where(s => !s.IsImported).OrderByDescending(s => s.TestDate).ThenByDescending(s => s.Id ?? 0).ToList();
        if (list.FirstOrDefault(s => s.IsComplete && s.TestDate.Date == day.Date) is { } done)
            return (done.IsSigned ? SurveyUnitState.Signed : SurveyUnitState.Completed, done);
        var draft = list.FirstOrDefault(s => !s.IsComplete);
        if (skipped) return (SurveyUnitState.Skipped, draft);
        return draft is null ? (SurveyUnitState.ToDo, null) : (SurveyUnitState.InProgress, draft);
    }

    /// <summary>
    /// The next unit still to test after <paramref name="after"/> (-1: from the start), going round to the start; null when every
    /// unit is done or skipped.
    /// </summary>
    public static int? NextOpen(IReadOnlyList<SurveyUnit> units, int after)
    {
        for (var step = 1; step <= units.Count; step++)
        {
            var i = ((after + step) % units.Count + units.Count) % units.Count;
            if (units[i].IsOpen) return i;
        }

        return null;
    }

    /// <summary>"12 passed · 1 failed" for a test session's counted results (empty when it has none).</summary>
    public static string CountsText(TestSession? session)
    {
        if (session is null) return string.Empty;
        var results = session.CountedResults.ToList();
        var passed = results.Count(r => r.Status == TestStatus.Pass);
        var failed = results.Count(r => r.Status == TestStatus.Fail);
        var parts = new List<string> { $"{passed} passed", $"{failed} failed" };
        var notPerformed = results.Count(r => r.Status == TestStatus.NotPerformed);
        if (notPerformed > 0) parts.Add($"{notPerformed} not performed");
        return results.Count == 0 ? string.Empty : string.Join(" · ", parts);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Builds the starting point for a new test session: from the unit's last completed test (so only the changed
/// values need typing) or as a retest of only the items that failed. Nothing here is saved.
/// </summary>
public static class TestSessionFactory
{
    /// <summary>A change this large, relative to the last value, is flagged for a second look. Ten percent is a common starting point.</summary>
    public const double DefaultDriftThreshold = 0.10;

    /// <summary>
    /// A new session pre-filled from the unit's last completed test: each result starts at its last value, and
    /// keeps that value as <see cref="TestResult.PreviousValue"/> so a change is visible. Null when the unit
    /// has no completed test yet.
    /// </summary>
    public static TestSession? StartFromLast(int unitId, DateTime testDate, string? physicist = null)
    {
        var last = TestManager.GetLatestCompleted(unitId);
        if (last is null) return null;
        return new TestSession
        {
            UnitId = unitId,
            UnitType = last.UnitType,
            ProtocolName = last.ProtocolName,
            ProtocolVersion = last.ProtocolVersion,
            TestDate = testDate,
            TestType = last.TestType,
            Physicist = physicist,
            Status = TestSession.Draft,
            Results = last.Results.Select(r => new TestResult
            {
                TestId = r.TestId, TestName = r.TestName, Section = r.Section, Method = r.Method, ResultUnit = r.ResultUnit,
                Decimals = r.Decimals, LimitMin = r.LimitMin, LimitMax = r.LimitMax, Notes = null,
                Inputs = new Dictionary<string, string?>(r.Inputs, StringComparer.OrdinalIgnoreCase),
                ResultValue = r.ResultValue, PreviousValue = r.ResultValue, Status = TestStatus.Incomplete,
                SortOrder = r.SortOrder
            }).ToList(),
            Instruments = new List<SessionInstrument>()
        };
    }

    /// <summary>
    /// A retest of a failed session: a new draft holding only its failed results, empty for re-measuring, linked to
    /// the original. Null when nothing failed.
    /// </summary>
    public static TestSession? CreateRetest(TestSession original, DateTime testDate, string? physicist = null)
    {
        var failed = original.Results.Where(r => r.Status == TestStatus.Fail).ToList();
        if (failed.Count == 0) return null;
        return new TestSession
        {
            UnitId = original.UnitId,
            UnitType = original.UnitType,
            ProtocolName = original.ProtocolName,
            ProtocolVersion = original.ProtocolVersion,
            TestDate = testDate,
            TestType = original.TestType,
            Physicist = physicist,
            Status = TestSession.Draft,
            RetestOfSessionId = original.Id,
            Results = failed.Select((r, i) => new TestResult
            {
                TestId = r.TestId, TestName = r.TestName, Section = r.Section, Method = r.Method, ResultUnit = r.ResultUnit,
                Decimals = r.Decimals, LimitMin = r.LimitMin, LimitMax = r.LimitMax, Status = TestStatus.Incomplete,
                Inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase), SortOrder = i
            }).ToList(),
            Instruments = new List<SessionInstrument>()
        };
    }

    /// <summary>
    /// A new, empty draft test session from a resolved suite (New Test): stamped with the assignment, holding the
    /// resolved suite's tests (checklists and numeric tests) with no readings. Nothing is saved.
    /// </summary>
    public static TestSession NewFromSuite(int unitId, string unitType, string testType, DateTime testDate, string? physicist,
        SuiteAssignment assignment) => throw new NotImplementedException();

    /// <summary>
    /// Start from last (spec §6.1): a new draft from the unit's last completed test, with the suite resolved fresh
    /// (<paramref name="assignment"/>). Tests come from the new resolved suite; readings, targets and checklist answers are
    /// copied by (test id, input id); results, status and limits are never copied; <see cref="TestResult.PreviousValue"/>
    /// is the last stored result when the unit of the result is unchanged; <see cref="TestSession.StartNotice"/> is set when
    /// the version or layers differ. Null when the unit has no completed test.
    /// </summary>
    public static TestSession? StartFromLast(int unitId, DateTime testDate, string? physicist, SuiteAssignment assignment) =>
        throw new NotImplementedException();

    /// <summary>
    /// Retest Failed (spec §6): a new draft on the original test's stamped suite version and layers
    /// (<paramref name="originalAssignment"/>, source <c>retest</c>), holding the failed tests plus their transitive
    /// dependants, pre-filled with the original readings. Tests they refer to that are not in the retest go to
    /// <see cref="TestSession.CarriedResults"/>. Null when nothing failed.
    /// </summary>
    public static TestSession? CreateRetest(TestSession original, DateTime testDate, string? physicist, SuiteAssignment originalAssignment) =>
        throw new NotImplementedException();

    /// <summary>
    /// Writes the assignment onto the session: <see cref="TestSession.SuiteVersionId"/>, <see cref="TestSession.ReleaseId"/>,
    /// the override layer keys, <see cref="TestSession.AssignmentSource"/>, <see cref="TestSession.ReportTemplate"/> and the
    /// legacy <see cref="TestSession.ProtocolName"/> / <see cref="TestSession.ProtocolVersion"/> (suite name, version number).
    /// </summary>
    public static void Stamp(TestSession session, SuiteAssignment assignment) => throw new NotImplementedException();
    /// <summary>True when the new value moved from the previous one by more than the threshold (as a fraction of the previous value).</summary>
    public static bool IsSharpChange(double? previous, double? current, double threshold = DefaultDriftThreshold)
    {
        if (previous is not { } p || current is not { } c) return false;
        if (Math.Abs(p) < double.Epsilon) return false;   // no relative change against zero
        return Math.Abs(c - p) / Math.Abs(p) > threshold;
    }
}

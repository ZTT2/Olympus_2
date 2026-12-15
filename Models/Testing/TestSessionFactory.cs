using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Builds the starting point for a new test session: from the unit's last completed test (so only the changed
/// values need typing) or as a retest of only the items that failed. Nothing here is saved.
/// </summary>
public static class TestSessionFactory
{
    /// <summary>A change this large, relative to the last value, is flagged for a second look. Ten percent is a common starting point.</summary>
    public const double DefaultDriftThreshold = 0.10;

    /// <summary>The stored <see cref="TestResult.Method"/> of a numeric test made from a suite test.</summary>
    private const string FormulaMethod = "formula";

    /// <summary>The stored <see cref="TestResult.Method"/> of an informational test (result Recorded, no limits).</summary>
    private const string InformationalMethod = "informational";

    /// <summary>
    /// A retest of a failed session: a new draft holding only its failed results, empty for re-measuring, linked to
    /// the original. Null when nothing failed. Refused for a test session saved with newer formula rules (<see cref="TestSession.HasNewerRules"/>).
    /// </summary>
    public static TestSession? CreateRetest(TestSession original, DateTime testDate, string? physicist = null)
    {
        if (original.HasNewerRules) throw new InvalidOperationException(FormulaRuleSets.NewerRulesText);
        var failed = original.CountedResults.Where(r => r.Status == TestStatus.Fail).ToList();
        if (failed.Count == 0) return null;
        return new TestSession
        {
            FormulaRules = FormulaRuleSets.NewestStored,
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
                LimitMinExclusive = r.LimitMinExclusive, LimitMaxExclusive = r.LimitMaxExclusive,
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
        SuiteAssignment assignment)
    {
        var session = NewDraft(unitId, unitType, testType, testDate, physicist);
        Stamp(session, assignment);
        session.Results = ResolvedOf(assignment, unitType).TestList.Select((test, i) => EmptyResult(test, i)).ToList();
        MarkMissingFeatures(session);
        return session;
    }

    /// <summary>
    /// A sample test session for the report designer's canvas: the resolved suite's tests with no readings, for no unit and
    /// stamped with no assignment (it is never saved). The caller fills its readings.
    /// </summary>
    public static TestSession NewSample(string unitType, string testType, DateTime testDate, string? physicist, ResolvedSuite resolved)
    {
        var session = NewDraft(0, unitType, testType, testDate, physicist);
        session.Results = resolved.TestList.Select((test, i) => EmptyResult(test, i)).ToList();
        return session;
    }

    /// <summary>
    /// Start from last (spec §6.1): a new draft from the unit's last completed tests, with the suite resolved fresh
    /// (<paramref name="assignment"/>). Tests come from the new resolved suite. Each test's readings, targets and checklist
    /// answers come from its newest stored result in <see cref="LatestResults"/> (the last full test session and the retests
    /// after it), copied by (test id, input id); results, status and limits are never copied; <see cref="TestResult.PreviousValue"/>
    /// is that stored result when the unit of the result is unchanged; <see cref="TestSession.StartNotice"/> is set when the
    /// version or layers differ from the full test session's. Null when the unit has no completed test.
    /// </summary>
    public static TestSession? StartFromLast(int unitId, DateTime testDate, string? physicist, SuiteAssignment assignment)
    {
        if (TestManager.GetSessions(unitId).FirstOrDefault(s => s.IsComplete) is not { } newest) return null;
        var resolved = ResolvedOf(assignment, newest.UnitType);
        if (LatestResults.For(unitId, resolved) is not { } latest) return null;

        var root = latest.Root;
        var session = NewDraft(unitId, newest.UnitType, root.TestType, testDate, physicist);
        Stamp(session, assignment);
        session.Results = resolved.TestList.Select((test, i) =>
        {
            var result = EmptyResult(test, i);
            if (latest.Find(test.Id, r => TestMethods.Is(r.Method, TestMethods.Checklist) == test.IsChecklist) is { Result: var previous })
            {
                CopyReadings(previous, test, result);
                if (SameText(previous.ResultUnit, test.ResultUnit, StringComparison.Ordinal)) result.PreviousValue = previous.ResultValue;
            }

            return result;
        }).ToList();
        MarkMissingFeatures(session);
        session.StartNotice = BuildNotice(root, assignment, resolved);
        CopyPages(latest.PageSources, session, resolved);
        return session;
    }

    /// <summary>
    /// Retest Failed (spec §6): a new draft on the original test's stamped suite version and layers
    /// (<paramref name="originalAssignment"/>, source <c>retest</c>), holding the failed tests plus their transitive
    /// dependants, pre-filled with the original readings. Tests they refer to that are not in the retest go to
    /// <see cref="TestSession.CarriedResults"/>, each the newest stored result along the chain of retests. A failed test
    /// the suite version doesn't have can't be entered, so it is left out and named in <see cref="TestSession.StartNotice"/>.
    /// Null when nothing failed, or no failed test is in the suite version. Refused for a test session saved with newer formula rules
    /// (<see cref="TestSession.HasNewerRules"/>); a row kept for a test its rules leave out never counts as failed.
    /// </summary>
    public static TestSession? CreateRetest(TestSession original, DateTime testDate, string? physicist, SuiteAssignment originalAssignment)
    {
        if (original.HasNewerRules) throw new InvalidOperationException(FormulaRuleSets.NewerRulesText);
        var failed = original.CountedResults.Where(r => r.Status == TestStatus.Fail).ToList();
        if (failed.Count == 0) return null;

        var resolved = ResolvedOf(originalAssignment, original.UnitType);
        // A stored result belongs to the suite test that has its id now or as a previous id; a Recorded result is never in `failed`.
        var leftOut = failed.Where(r => CurrentTestOf(resolved, r.TestId) is null).ToList();
        failed = failed.Except(leftOut).ToList();
        if (failed.Count == 0) return null;

        var graph = SuiteDependencyGraph.Build(resolved.TestList);
        var originals = ById(original.CountedResults);   // a row kept for a left-out test never pre-fills a retest
        var failedIds = new HashSet<string>(failed.Select(r => CurrentTestOf(resolved, r.TestId)!.Test.Id), StringComparer.OrdinalIgnoreCase);
        var retestIds = new HashSet<string>(failedIds, StringComparer.OrdinalIgnoreCase);
        foreach (var id in failedIds)
            retestIds.UnionWith(graph.AffectedBy(id));

        var session = NewDraft(original.UnitId, original.UnitType, original.TestType, testDate, physicist);
        session.ProtocolName = original.ProtocolName;
        session.ProtocolVersion = original.ProtocolVersion;
        Stamp(session, originalAssignment);
        session.AssignmentSource = AssignmentSources.Retest;
        session.ReleaseId = originalAssignment.Release?.Id ?? original.ReleaseId;
        session.ReportTemplate = original.ReportTemplate ?? session.ReportTemplate;
        // Null means Standard version 1 and must stay null: the retest keeps the original's layout, never the current release's.
        session.TemplateVersionID = original.TemplateVersionID;
        session.RetestOfSessionId = original.Id;
        session.CarriedFromDate = original.TestDate;

        var retested = resolved.TestList.Where(t => retestIds.Contains(t.Id)).ToList();
        foreach (var test in retested)
        {
            var result = EmptyResult(test, session.Results.Count);
            if (PreviousOf(originals, resolved, test.Id) is { } source)
            {
                result.LimitMin = source.LimitMin;
                result.LimitMax = source.LimitMax;
                result.LimitMinExclusive = source.LimitMinExclusive;
                result.LimitMaxExclusive = source.LimitMaxExclusive;
                if (!failedIds.Contains(test.Id))
                    CopyReadings(source, test, result);
            }

            session.Results.Add(result);
        }

        if (leftOut.Count > 0)
            session.StartNotice = $"Not in this retest: {string.Join(", ", leftOut.Select(r => r.TestName))}. This test's suite version doesn't have them, so they can't be entered.";

        var referenced = new HashSet<string>(retested.SelectMany(t => graph.DependsOn(t.Id)), StringComparer.OrdinalIgnoreCase);
        referenced.ExceptWith(retestIds);
        session.CarriedResults = NewestStored(original, referenced, resolved);
        CopyPages(original, session, resolved, failedIds);
        return session;
    }

    /// <summary>
    /// The carried results of a stored draft retest (they are not stored with it): the tests its results read that it
    /// doesn't hold, each the newest stored result along the chain of retests.
    /// </summary>
    public static List<TestResult> CarriedForStoredRetest(TestSession retest, ResolvedSuite resolved)
    {
        if (retest.RetestOfSessionId is not { } originalId || TestManager.GetSession(originalId) is not { } original)
            return new List<TestResult>();

        var graph = SuiteDependencyGraph.Build(resolved.TestList);
        var read = new HashSet<string>(retest.Results.Where(r => resolved.Find(r.TestId) is not null)
            .SelectMany(r => graph.DependsOn(resolved.Find(r.TestId)!.Test.Id)), StringComparer.OrdinalIgnoreCase);
        read.ExceptWith(retest.Results.Select(r => r.TestId));
        return NewestStored(original, read, resolved);
    }

    /// <summary>
    /// The newest stored result of each test, from <paramref name="from"/> back along <see cref="TestSession.RetestOfSessionId"/>
    /// (a retest holds only some tests), in suite order. A session seen twice ends the walk.
    /// </summary>
    private static List<TestResult> NewestStored(TestSession from, HashSet<string> testIds, ResolvedSuite resolved)
    {
        var found = new Dictionary<string, TestResult>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<int>();
        var session = from;
        while (session is not null && found.Count < testIds.Count)
        {
            if (session.Id is { } id && !visited.Add(id)) break;
            foreach (var result in session.CountedResults)   // a row kept for a left-out test is never carried
                if (testIds.Contains(result.TestId) && !found.ContainsKey(result.TestId))
                    found[result.TestId] = Carried(result, session.TestDate);
            session = session.RetestOfSessionId is { } previous ? TestManager.GetSession(previous) : null;
        }

        return resolved.TestList.Where(t => found.ContainsKey(t.Id)).Select(t => found[t.Id]).ToList();
    }

    /// <summary>
    /// Writes the assignment onto the session: <see cref="TestSession.SuiteVersionId"/>, <see cref="TestSession.ReleaseId"/>,
    /// the override layer keys, <see cref="TestSession.AssignmentSource"/>, <see cref="TestSession.ReportTemplate"/> and the
    /// legacy <see cref="TestSession.ProtocolName"/> / <see cref="TestSession.ProtocolVersion"/> (suite name, version number).
    /// </summary>
    public static void Stamp(TestSession session, SuiteAssignment assignment)
    {
        session.SuiteVersionId = assignment.SuiteVersion.Id;
        session.ReleaseId = assignment.Release?.Id;
        session.OverrideMake = assignment.OverrideMake;
        session.OverrideModel = assignment.OverrideModel;
        session.UnitAttributes = assignment.UnitAttributes;
        session.AssignmentSource = assignment.Source;
        session.ReportTemplate = assignment.ReportTemplate;
        session.TemplateVersionID = assignment.TemplateVersionID;
        if (assignment.Suite is not null) session.ProtocolName = assignment.SuiteName;
        if (assignment.SuiteVersion.VersionNumber is { } number) session.ProtocolVersion = number;
    }

    /// <summary>True when the new value moved from the previous one by more than the threshold (as a fraction of the previous value).</summary>
    public static bool IsSharpChange(double? previous, double? current, double threshold = DefaultDriftThreshold)
    {
        if (previous is not { } p || current is not { } c) return false;
        if (Math.Abs(p) < double.Epsilon) return false;   // no relative change against zero
        return Math.Abs(c - p) / Math.Abs(p) > threshold;
    }

    /// <summary>
    /// The sharp-change threshold (a fraction) of a suite test's change flag in percent (<see cref="SuiteTest.ChangeFlagPercent"/>):
    /// 15 gives 0.15; null, zero or a negative value gives <see cref="DefaultDriftThreshold"/>.
    /// </summary>
    public static double DriftThresholdOf(double? changeFlagPercent) =>
        changeFlagPercent is { } percent && percent > 0 ? percent / 100 : DefaultDriftThreshold;

    private static TestSession NewDraft(int unitId, string unitType, string testType, DateTime testDate, string? physicist) => new()
    {
        UnitId = unitId,
        UnitType = unitType,
        TestDate = testDate,
        TestType = testType,
        Physicist = physicist,
        Status = TestSession.Draft,
        FormulaRules = FormulaRuleSets.NewestStored,
        Instruments = new List<SessionInstrument>()
    };

    /// <summary>The resolved suite of the assignment, resolved from its stamped layers when it wasn't supplied.</summary>
    private static ResolvedSuite ResolvedOf(SuiteAssignment assignment, string? modality) =>
        assignment.Resolved ?? ForEachExpander.Expand(SuiteResolver.Resolve(assignment.SuiteVersion.ParseDefinition(), assignment.OverrideMake,
            assignment.OverrideModel, UnitAttributeReader.FromSnapshot(assignment.UnitAttributes, modality)), assignment.UnitAttributes);

    /// <summary>The resolved test that has this stored id as its id or one of its previous ids, or null.</summary>
    private static ResolvedTest? CurrentTestOf(ResolvedSuite resolved, string storedId) =>
        resolved.Find(storedId) ?? resolved.Tests.FirstOrDefault(t => resolved.IdsOf(t.Test.Id).Contains(storedId, StringComparer.OrdinalIgnoreCase));

    /// <summary>The stored result of a suite test, found under its id or any previous id (<see cref="ResolvedSuite.IdsOf"/>).</summary>
    private static TestResult? PreviousOf(Dictionary<string, TestResult> results, ResolvedSuite resolved, string testId)
    {
        foreach (var id in resolved.IdsOf(testId))
            if (results.TryGetValue(id, out var found)) return found;
        return null;
    }

    /// <summary>A new result row of a suite test; the row of a for-each test with no component fitted starts Not performed (D119).</summary>
    private static TestResult EmptyResult(SuiteTest test, int sortOrder) => test.ComponentKey == string.Empty && ForEachKinds.IsKnown(test.ForEach)
        ? NewResult(test, sortOrder, TestStatus.NotPerformed, ForEachKinds.NoneFittedText(test.ForEach!) + ".")
        : NewResult(test, sortOrder, TestStatus.Incomplete, null);

    /// <summary>
    /// Marks the tests the unit lacks the feature for Not performed with the reason (Q11), so the draft is right before it is opened. Readings
    /// copied from the last test go: nothing was measured here.
    /// </summary>
    private static void MarkMissingFeatures(TestSession session)
    {
        var attributes = UnitAttributeReader.FromSnapshot(session.UnitAttributes, session.UnitType);
        foreach (var result in session.Results)
            if (UnitFeatures.ReasonFor(result.TestId, attributes) is { } reason)
            {
                (result.Status, result.MissingFeature) = (TestStatus.NotPerformed, reason);
                foreach (var key in result.Inputs.Keys.Where(k => ReadingKeys.TryParse(k, out _, out _)).ToList()) result.Inputs.Remove(key);
            }
    }

    private static TestResult NewResult(SuiteTest test, int sortOrder, string status, string? notes) => new()
    {
        Notes = notes,
        TestId = test.Id,
        TestName = test.Name,
        Section = test.Section,
        Method = test.IsChecklist ? TestMethods.Checklist : test.IsInformational ? InformationalMethod : FormulaMethod,
        ResultUnit = test.ResultUnit,
        Decimals = test.Decimals,
        Status = status,
        Inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase),
        SortOrder = sortOrder
    };

    private static Dictionary<string, TestResult> ById(IEnumerable<TestResult> results)
    {
        var map = new Dictionary<string, TestResult>(StringComparer.OrdinalIgnoreCase);
        foreach (var result in results) map.TryAdd(result.TestId, result);
        return map;
    }

    /// <summary>Copies each reading (or checklist answer) whose input still exists, by (input id, index): a reading whose index the input no longer has is dropped, and one moved between a single and a multi-reading input keeps its index. Also copies the changed target.</summary>
    private static void CopyReadings(TestResult from, SuiteTest test, TestResult to)
    {
        foreach (var input in test.Inputs)
        {
            var limit = input.IsMultiReading ? input.FixedReadingCount ?? ReadingKeys.MaxOpenReadings : 1;
            foreach (var (key, value) in from.Inputs)
            {
                if (!ReadingKeys.TryParse(key, out var inputId, out var index) || index > limit) continue;
                if (!string.Equals(inputId, input.Id, StringComparison.OrdinalIgnoreCase)) continue;
                to.Inputs[ReadingKeys.Key(input, index)] = value;
            }

            var targetKey = TestEvaluator.TargetKey(input.Id);
            if (from.Inputs.TryGetValue(targetKey, out var target)) to.Inputs[targetKey] = target;
        }
    }

    /// <summary>Copies pages once per session. Failed retest owners remain empty.</summary>
    internal static void CopyPages(TestSession source, TestSession target, ResolvedSuite resolved,
        IReadOnlySet<string>? failedIds = null, ResolvedSuite? sourceResolved = null) =>
        CopyPages((_, _) => new[] { source }, target, resolved, failedIds, sourceResolved);

    /// <summary>
    /// Copies each input page from the test sessions <paramref name="sourcesOf"/> names for it, newest first (given the page and
    /// its readers; none skips the page): each cell from the newest that has a value for it, the copy notice from the first.
    /// Failed retest owners remain empty. Returns, by page id, the sessions that gave each page a value.
    /// </summary>
    internal static Dictionary<string, List<TestSession>> CopyPages(Func<SuitePage, IReadOnlySet<string>, IReadOnlyList<TestSession>> sourcesOf,
        TestSession target, ResolvedSuite resolved, IReadOnlySet<string>? failedIds = null, ResolvedSuite? sourceResolved = null)
    {
        var copied = new Dictionary<string, List<TestSession>>(StringComparer.Ordinal);
        if (resolved.Pages.Count == 0) return copied;
        var resolvedOf = new Dictionary<TestSession, ResolvedSuite?>(ReferenceEqualityComparer.Instance);
        var analysis = PageReadAnalysis.Analyze(resolved.Pages, resolved.TestList);
        var report = new PageCopyReport();
        foreach (var page in resolved.Pages)
        {
            var readers = page.Test is { } owner ? new HashSet<string>(new[] { owner }, StringComparer.OrdinalIgnoreCase) : analysis.Readers[page.Id];
            var destinations = target.Results.Where(r => readers.Contains(r.TestId) && failedIds?.Contains(r.TestId) != true).ToList();
            if (destinations.Count == 0) continue;
            var merged = new Dictionary<string, string?>(StringComparer.Ordinal);
            var contributors = new List<TestSession>();
            var first = true;
            foreach (var source in sourcesOf(page, readers))
            {
                if (!resolvedOf.TryGetValue(source, out var oldResolved))
                    resolvedOf[source] = oldResolved = sourceResolved ?? ReleaseManager.AssignmentFor(source)?.Resolved;
                var oldPage = oldResolved?.Pages.FirstOrDefault(p => p.Id == page.Id);
                // An owned source joins through the test's id history. Once joined, former reader copies also take part.
                var sourceOwner = oldPage?.Test ?? page.Test;
                if (sourceOwner is not null && !source.Results.Any(r => resolved.IdsOf(sourceOwner).Contains(r.TestId, StringComparer.OrdinalIgnoreCase))) continue;
                var loaded = PageRevisions.Load(source.CountedResults.ToList(), page.Id);
                var copy = PageCopier.Copy(loaded.Keys, page, new PageCopyTarget(oldPage, loaded.Conflict));
                if (first) report += copy.Report;
                first = false;
                var added = false;
                foreach (var pair in copy.Keys) added |= merged.TryAdd(pair.Key, pair.Value);
                if (added) contributors.Add(source);
            }

            if (contributors.Count > 0) copied[page.Id] = contributors;
            foreach (var result in destinations) foreach (var pair in merged) result.Inputs[pair.Key] = pair.Value;
        }
        var notice = PageCopier.ToastText(report);
        if (notice.Length > 0) target.StartNotice = string.Join("\n", new[] { target.StartNotice, notice }.Where(s => !string.IsNullOrEmpty(s)));
        return copied;
    }

    /// <summary>Compares trimmed text, with blank and null counting as the same.</summary>
    private static bool SameText(string? a, string? b, StringComparison comparison) =>
        string.Equals(a.NullIfBlank(), b.NullIfBlank(), comparison);

    private static TestResult Carried(TestResult r, DateTime fromDate) => new()
    {
        CarriedFromDate = fromDate,
        TestId = r.TestId, TestName = r.TestName, Section = r.Section, Method = r.Method, ResultValue = r.ResultValue, ResultUnit = r.ResultUnit,
        Decimals = r.Decimals, Status = r.Status, LimitMin = r.LimitMin, LimitMax = r.LimitMax, Notes = r.Notes,
        LimitMinExclusive = r.LimitMinExclusive, LimitMaxExclusive = r.LimitMaxExclusive,
        Inputs = new Dictionary<string, string?>(r.Inputs, StringComparer.OrdinalIgnoreCase), SortOrder = r.SortOrder
    };

    /// <summary>The Start from last notice, or null when the suite version and matched layers are those of the last test.</summary>
    private static string? BuildNotice(TestSession last, SuiteAssignment assignment, ResolvedSuite resolved)
    {
        if (last.SuiteVersionId == assignment.SuiteVersion.Id
            && SameText(last.OverrideMake, assignment.OverrideMake, StringComparison.OrdinalIgnoreCase)
            && SameText(last.OverrideModel, assignment.OverrideModel, StringComparison.OrdinalIgnoreCase))
            return null;

        var date = last.TestDate.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
        var version = assignment.SuiteVersion.VersionNumber is { } number ? "v" + number.ToString(CultureInfo.InvariantCulture) : "a new version";
        var changes = string.Empty;
        if (SuiteManager.GetVersion(last.SuiteVersionId) is { } lastVersion)
        {
            var diff = SuiteDiff.Compare(
                AsDefinition(ForEachExpander.Expand(SuiteResolver.Resolve(lastVersion.ParseDefinition(), last.OverrideMake, last.OverrideModel,
                    UnitAttributeReader.FromSnapshot(last.UnitAttributes, last.UnitType)), last.UnitAttributes)),
                AsDefinition(resolved));
            changes = ": " + (diff.IsEmpty ? "no changes to the tests" : diff.Summary());
        }

        return $"Started from the {date} test ({last.ProtocolName} v{last.ProtocolVersion.ToString(CultureInfo.InvariantCulture)}). " +
               $"This test uses {version}{changes}. Readings were copied where the test and reading still exist.";
    }

    private static SuiteDefinition AsDefinition(ResolvedSuite resolved) => new()
    {
        Equipment = resolved.Equipment.ToList(),
        GeneralNotes = resolved.GeneralNotes.ToList(),
        Constants = resolved.Constants.ToList(),
        Tests = resolved.TestList.ToList()
    };
}

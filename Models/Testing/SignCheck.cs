using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing;

/// <summary>One test the check before signing found something to look at: the test and what is missing.</summary>
/// <param name="TestId">The test's id in the session.</param>
/// <param name="TestName">The test's name, as the dialog lists it.</param>
/// <param name="Problems">What the physicist may want to fix, one short phrase each.</param>
public sealed record SignCheckItem(string TestId, string TestName, IReadOnlyList<string> Problems)
{
    /// <summary>The problems as one line ("Failed, with no note; changed +15% since the previous test, with no note").</summary>
    public string ProblemText => string.Join("; ", Problems);

    /// <summary>The line is about the photos of the whole test session, not about one test (<see cref="SignCheck.UnsentPhotos"/>).</summary>
    public bool IsPhotos { get; init; }

    /// <summary>The line is about the images of the whole test session (<see cref="SignCheck.RecycledImages"/>, B4.13), not about one test.</summary>
    public bool IsImages { get; init; }

    /// <summary>The line is about the whole test session (photos or images), so it has no test to go to and is not counted as a test.</summary>
    public bool IsSessionLine => IsPhotos || IsImages;
}

/// <summary>
/// The check before signing (Sign and Lock): what a reviewer would ask about a completed test session before it is locked.
/// It lists the tests marked Not performed with no note, the results that are a sharp change from the previous test with no
/// note, and the failed tests with no note (the note is where the physicist writes the recommendation; the follow-up is opened
/// for every failed test by itself, so it says nothing). Pure: the caller reads the session and the previous test.
/// </summary>
public static partial class SignCheck
{
    /// <summary>The phrase for a test marked Not performed without a note.</summary>
    public const string NotPerformedText = "Not performed, with no note";

    /// <summary>The phrase for a failed test without a note.</summary>
    public const string FailedText = "Failed, with no note or recommendation";

    /// <summary>The phrase for a test with readings that does not count because the unit lacks a feature (Q11), without a note.</summary>
    public const string UnusedReadingsText = "Has readings, but is not applicable to this unit, with no note";

    /// <summary>
    /// The tests of <paramref name="session"/> to look at before signing, in session order; empty when there is nothing.
    /// </summary>
    /// <param name="session">The completed test session about to be signed.</param>
    /// <param name="previous">The unit's previous completed test (what the testing dialog compares with), or null.</param>
    /// <param name="idsOf">A test's ids, current first then its previous ids (<c>ResolvedSuite.IdsOf</c>); null: the id alone.</param>
    /// <param name="dependsOn">
    /// The tests a test reads (the suite's dependency graph); a Not performed test that reads a Not performed test was made Not
    /// performed by it and is not listed. Null: every Not performed test counts as marked.
    /// </param>
    /// <param name="changeFlagOf">
    /// A test's change flag in percent (<c>SuiteTest.ChangeFlagPercent</c>, by the session's test id); null, or a null answer,
    /// means the default 10 %.
    /// </param>
    /// <param name="readsOf">The input page items a test reads (<c>PageReadAnalysis.ItemsByTest</c>); null: every entered cell of its pages counts.</param>
    public static IReadOnlyList<SignCheckItem> Find(TestSession session, TestSession? previous,
        Func<string, IReadOnlyList<string>>? idsOf = null, Func<string, IEnumerable<string>>? dependsOn = null,
        Func<string, double?>? changeFlagOf = null, Func<string, IReadOnlyList<PageItemRead>?>? readsOf = null)
    {
        var results = session.CountedResults.ToList();
        var notPerformed = results.Where(r => r.Status == TestStatus.NotPerformed).Select(r => r.TestId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var earlier = new Dictionary<string, TestResult>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in previous?.CountedResults ?? Enumerable.Empty<TestResult>()) earlier.TryAdd(row.TestId, row);

        var items = new List<SignCheckItem>();
        foreach (var result in results.OrderBy(r => r.SortOrder))
        {
            // TST.05: a review flag is listed even with a note (signing is refused until it is cleared).
            if (result.ReviewFlag is { } flag)
            {
                items.Add(new SignCheckItem(result.TestId, result.TestName, [$"Flagged to check: {flag}"]));
                continue;
            }
            if (!string.IsNullOrWhiteSpace(result.Notes)) continue;   // a note answers every question below
            if (result.MissingFeature is not null)   // Q11: the unit lacks the feature; the reason is on the result, unless something was measured
            {
                if (result.HasReadings || PageReadings.Entered(result.Inputs, readsOf?.Invoke(result.TestId))) items.Add(new SignCheckItem(result.TestId, result.TestName, [UnusedReadingsText]));
                continue;
            }
            var problems = new List<string>();
            if (result.Status == TestStatus.NotPerformed)
            {
                if (IsMarked(result, notPerformed, dependsOn)) problems.Add(NotPerformedText);
            }
            else
            {
                if (result.Status == TestStatus.Fail) problems.Add(FailedText);
                if (SharpChange(result, idsOf, earlier, changeFlagOf) is { } change) problems.Add(change);
            }

            if (problems.Count > 0) items.Add(new SignCheckItem(result.TestId, result.TestName, problems));
        }

        return items;
    }

    /// <summary>True when the physicist marked the test Not performed (not made so by a test it reads).</summary>
    private static bool IsMarked(TestResult result, IReadOnlySet<string> notPerformed, Func<string, IEnumerable<string>>? dependsOn)
    {
        if (result.Inputs.GetValueOrDefault(":markedNotPerformed") == "true") return true;
        return dependsOn is null || !dependsOn(result.TestId).Any(id => notPerformed.Contains(id));
    }

    /// <summary>"Changed +15% since the previous test, with no note" when the result is a sharp change; otherwise null.</summary>
    private static string? SharpChange(TestResult result, Func<string, IReadOnlyList<string>>? idsOf,
        IReadOnlyDictionary<string, TestResult> earlier, Func<string, double?>? changeFlagOf)
    {
        if (TestMethods.Is(result.Method, TestMethods.Checklist) || result.ResultValue is not { } value) return null;
        var ids = idsOf?.Invoke(result.TestId) is { Count: > 0 } known ? known : new[] { result.TestId };
        var before = ids.Select(id => earlier.GetValueOrDefault(id)).FirstOrDefault(r => r is not null);
        if (before?.ResultValue is not { } old || TestMethods.Is(before.Method, TestMethods.Checklist) ||
            !string.Equals(before.ResultUnit.NullIfBlank(), result.ResultUnit.NullIfBlank(), StringComparison.Ordinal) ||
            !TestSessionFactory.IsSharpChange(old, value, TestSessionFactory.DriftThresholdOf(changeFlagOf?.Invoke(result.TestId)))) return null;
        var change = ((value - old) / Math.Abs(old)).ToString("+0%;-0%", CultureInfo.CurrentCulture);
        return $"Changed {change} since the previous test, with no note";
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>Where a resolved suite test came from.</summary>
public static class ResolvedOrigin
{
    public const string Base = "base";
    public const string Make = "make";
    public const string Model = "model";
}

/// <summary>A suite test in a resolved suite, with the layer that last set it.</summary>
/// <param name="Test">The test after all override ops.</param>
/// <param name="Origin">One of <see cref="ResolvedOrigin"/>.</param>
public sealed record ResolvedTest(SuiteTest Test, string Origin);

/// <summary>A suite definition with the override layers for one make and model applied (the resolved suite).</summary>
public sealed class ResolvedSuite
{
    /// <summary>"base", "Siemens" or "Siemens / Ysio Max".</summary>
    public string Scope { get; init; } = "base";

    public string? Make { get; init; }
    public string? Model { get; init; }
    public IReadOnlyList<string> Equipment { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> GeneralNotes { get; init; } = Array.Empty<string>();
    public IReadOnlyList<SuiteConstant> Constants { get; init; } = Array.Empty<SuiteConstant>();
    public IReadOnlyList<SuitePage> Pages { get; init; } = Array.Empty<SuitePage>();
    public IReadOnlyList<ResolvedTest> Tests { get; init; } = Array.Empty<ResolvedTest>();

    /// <summary>Override ops that could not be applied.</summary>
    public IReadOnlyList<SuiteProblem> Problems { get; init; } = Array.Empty<SuiteProblem>();

    /// <summary>Lines to show the user about this resolution, such as a test kept because the unit has no value for a condition field. Empty by default.</summary>
    public IReadOnlyList<string> Notices { get; init; } = Array.Empty<string>();

    /// <summary>The ids of the suite tests whose condition left them out of this unit's resolved suite (Stage B spec §5); a test that reads one is Not performed with E311.</summary>
    public IReadOnlyList<string> LeftOutIds { get; init; } = Array.Empty<string>();

    /// <summary>
    /// The id set of a test for every history join: its current id first, then its previous ids. A stored id that is a
    /// previous id of a test in this suite returns that test's whole set (so results kept only under an old id still join
    /// the current test); an id that is nowhere in this suite returns just itself.
    /// </summary>
    public IReadOnlyList<string> IdsOf(string testId)
    {
        var test = Find(testId)?.Test
            ?? Tests.Select(t => t.Test).FirstOrDefault(t => t.PreviousIds is { } p && p.Contains(testId, StringComparer.OrdinalIgnoreCase));
        return test is null ? new[] { testId } : IdSet(test);
    }

    /// <summary>The id set of one suite test: its id, then its previous ids (blank and repeated ids left out). The only place that builds the set.</summary>
    public static IReadOnlyList<string> IdSet(SuiteTest test)
    {
        var ids = new List<string> { test.Id };
        if (test.PreviousIds is { } previous)
            foreach (var id in previous)
                if (!string.IsNullOrWhiteSpace(id) && !ids.Contains(id, StringComparer.OrdinalIgnoreCase)) ids.Add(id);
        return ids;
    }

    /// <summary>The tests without their origin, in order.</summary>
    public IReadOnlyList<SuiteTest> TestList => Tests.Select(t => t.Test).ToList();

    /// <summary>The resolved test with this id (case-insensitive), or null.</summary>
    public ResolvedTest? Find(string? id) =>
        Tests.FirstOrDefault(t => string.Equals(t.Test.Id, id, StringComparison.OrdinalIgnoreCase));
}

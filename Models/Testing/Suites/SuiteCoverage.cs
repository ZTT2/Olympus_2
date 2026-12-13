using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>How well a suite covers one requirement (SUI.04).</summary>
public enum CoverageState
{
    /// <summary>No test of the suite is mapped to the requirement.</summary>
    Missing,

    /// <summary>Mapped only to tests that give no pass or fail (an informational test, or a numeric test with no limits).</summary>
    Partly,

    /// <summary>At least one mapped test gives a pass or fail (a checklist, or a test with limits); a recorded-only requirement is covered by any test.</summary>
    Covered
}

/// <summary>One row of the coverage matrix: a requirement, its state and the suite tests mapped to it.</summary>
public sealed record CoverageRow(AccreditationRequirement Requirement, CoverageState State, IReadOnlyList<SuiteTest> Tests)
{
    /// <summary>"Covered", "Partly covered" or "Missing".</summary>
    public string StateText => SuiteCoverage.StateText(State);

    /// <summary>"Air CT number · Teflon CT number", or "None".</summary>
    public string TestsText => Tests.Count == 0 ? "None" : string.Join(" · ", Tests.Select(t => t.Name));
}

/// <summary>The counts of a coverage matrix.</summary>
public sealed record CoverageSummary(int Covered, int Partly, int Missing)
{
    public int Total => Covered + Partly + Missing;

    /// <summary>"12 covered · 3 partly covered · 5 missing".</summary>
    public string Text => $"{Covered} covered · {Partly} partly covered · {Missing} missing";
}

/// <summary>A test the coverage screen suggests for a requirement, with how well its words match.</summary>
public sealed record CoverageSuggestion(SuiteTest Test, double Score);

/// <summary>
/// The accreditation coverage matrix (SUI.04): which requirements of a requirement set a suite definition covers, through the requirement
/// ids each test lists (<see cref="SuiteTest.Requirements"/>), and suggestions by test name and kind. Pure; the mapping edits return
/// nothing and change the definition passed in, so a view model applies them to its own working copy.
/// </summary>
public static class SuiteCoverage
{
    public static string StateText(CoverageState state) => state switch
    {
        CoverageState.Covered => "Covered",
        CoverageState.Partly => "Partly covered",
        _ => "Missing"
    };

    /// <summary>The matrix rows of <paramref name="requirements"/> against the base tests of <paramref name="definition"/>, in requirement order.</summary>
    public static IReadOnlyList<CoverageRow> Build(SuiteDefinition definition, IEnumerable<AccreditationRequirement> requirements) =>
        requirements.Select(r =>
        {
            var tests = definition.Tests.Where(t => Maps(t, r.Id)).ToList();
            return new CoverageRow(r, StateOf(r, tests), tests);
        }).ToList();

    public static CoverageSummary Summarise(IReadOnlyCollection<CoverageRow> rows) =>
        new(rows.Count(r => r.State == CoverageState.Covered), rows.Count(r => r.State == CoverageState.Partly),
            rows.Count(r => r.State == CoverageState.Missing));

    /// <summary>The state of a requirement given the tests mapped to it.</summary>
    public static CoverageState StateOf(AccreditationRequirement requirement, IReadOnlyCollection<SuiteTest> tests)
    {
        if (tests.Count == 0) return CoverageState.Missing;
        if (requirement.Kind == RequirementKinds.Info) return CoverageState.Covered;
        return tests.Any(GivesPassOrFail) ? CoverageState.Covered : CoverageState.Partly;
    }

    /// <summary>True for a checklist, or a numeric test with at least one limit.</summary>
    public static bool GivesPassOrFail(SuiteTest test) =>
        test.IsChecklist
        || (!test.IsInformational && test.Limits is { } l
            && (!string.IsNullOrWhiteSpace(l.Min) || !string.IsNullOrWhiteSpace(l.Max) || !string.IsNullOrWhiteSpace(l.Pass)));

    public static bool Maps(SuiteTest test, string requirementId) =>
        test.Requirements?.Contains(requirementId, StringComparer.Ordinal) == true;

    /// <summary>Maps <paramref name="test"/> to the requirement; false when it already was.</summary>
    public static bool Map(SuiteTest test, string requirementId)
    {
        if (!SuiteJson.IsRequirementId(requirementId)) throw new ArgumentException("Not a requirement id.", nameof(requirementId));
        if (Maps(test, requirementId)) return false;
        if (test.Requirements is { Count: >= SuiteJson.MaxTestRequirements })
            throw new InvalidOperationException($"A test covers at most {SuiteJson.MaxTestRequirements} requirements.");
        (test.Requirements ??= new List<string>()).Add(requirementId);
        return true;
    }

    /// <summary>Removes the mapping; false when there was none.</summary>
    public static bool Unmap(SuiteTest test, string requirementId)
    {
        if (test.Requirements is null || test.Requirements.RemoveAll(r => r == requirementId) == 0) return false;
        if (test.Requirements.Count == 0) test.Requirements = null;
        return true;
    }

    /// <summary>
    /// Up to <paramref name="max"/> unmapped tests whose name, group, source and criteria share words with the requirement's name, group and
    /// keywords, best first; a test of the matching shape (a checklist for a check, an informational test for a recorded-only requirement)
    /// scores a little more. Scores below <paramref name="threshold"/> are left out.
    /// </summary>
    public static IReadOnlyList<CoverageSuggestion> Suggest(AccreditationRequirement requirement, IEnumerable<SuiteTest> tests, int max = 3,
        double threshold = 0.2)
    {
        var wanted = Words(requirement.Name + " " + requirement.Group + " " + string.Join(" ", requirement.Keywords));
        if (wanted.Count == 0) return [];
        var list = new List<CoverageSuggestion>();
        foreach (var test in tests)
        {
            if (Maps(test, requirement.Id)) continue;
            var words = Words($"{test.Name} {test.Section} {test.Reference} {test.Criteria} {test.Id}");
            var shared = wanted.Count(words.Contains);
            if (shared == 0) continue;
            var score = shared / (double)wanted.Count + (Words(requirement.Name).All(words.Contains) ? 0.3 : 0);
            if ((requirement.Kind == RequirementKinds.Check && test.IsChecklist)
                || (requirement.Kind == RequirementKinds.Info && test.IsInformational)) score += 0.1;
            if (score >= threshold) list.Add(new CoverageSuggestion(test, Math.Round(score, 3)));
        }
        return list.OrderByDescending(s => s.Score).ThenBy(s => s.Test.Name, StringComparer.CurrentCultureIgnoreCase).Take(max).ToList();
    }

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "the", "and", "of", "a", "an", "for", "to", "in", "on", "at", "by", "with", "vs", "or", "test", "check", "qc", "acr", "per"
    };

    /// <summary>The lower-case words of a text, without short and common words; "ct" and "kv" stay, a camelCase id is split.</summary>
    public static HashSet<string> Words(string? text)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text)) return set;
        var spaced = System.Text.RegularExpressions.Regex.Replace(text, "(?<=[a-z])(?=[A-Z])", " ");
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(spaced.ToLowerInvariant(), "[a-z0-9]+"))
        {
            var w = m.Value.Length > 4 && m.Value.EndsWith('s') ? m.Value[..^1] : m.Value;
            if (w.Length >= 2 && !StopWords.Contains(w)) set.Add(w);
        }
        return set;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// TST-05: the checks that look at one base test alone, run for an edited test and the tests that read it while the designer waits
/// for the whole-suite validation (screen change, save, publish). Cross-test and layer checks (S403, S408, W503, layers, pages,
/// conditions) are left to <see cref="SuiteValidator.Validate"/>.
/// </summary>
public static partial class SuiteValidator
{
    /// <summary>The non-formula codes <see cref="ValidateTests"/> works out again for a test.</summary>
    private static readonly HashSet<string> PerTestCodes = new(StringComparer.Ordinal) { "S409", "W508", "W514", "S413", "S410", "S411", "S412", "W502", "W515" };

    /// <summary>
    /// True for a problem <see cref="ValidateTests"/> gives again for <paramref name="testIds"/>: a base problem of one of them with a
    /// formula code (but the constants' F201) or a per-test code. The draft swaps exactly these for the new ones.
    /// </summary>
    public static bool IsPerTestProblem(SuiteProblem problem, IReadOnlySet<string> testIds) =>
        problem.Scope == "base" && problem.TestId is { } id && testIds.Contains(id)
        && (PerTestCodes.Contains(problem.Code) || problem.Code.StartsWith('F') && problem.Code != "F201");

    /// <summary>
    /// The base problems of <paramref name="testIds"/> alone: their formulas, conditions and page formulas (F codes, read against every
    /// test, constant and page), limits (S409, W508, W514), readings rules (S413), walkthrough (S410 to S412) and unused inputs (W502).
    /// </summary>
    public static IReadOnlyList<SuiteProblem> ValidateTests(SuiteDefinition definition, IReadOnlySet<string> testIds, string? modality = null,
        Func<string, bool>? imageExists = null)
    {
        var problems = new List<SuiteProblem>();
        if (testIds.Count == 0) return problems;
        var unitKeys = UnitAttributeReader.KeysFor(modality);
        var resolved = SuiteResolver.ResolveLayers(definition, null, null);
        var formulas = FormulaValidator.ValidateTests(resolved.TestList, resolved.Constants, unitKeys, resolved.Pages, ForEachExpander.KeysFor(modality), testIds)
            .Concat(FormulaValidator.ValidatePages(resolved.Pages.Where(p => p.Test is { } t && testIds.Contains(t)).ToList(), resolved.Constants, unitKeys,
                resolved.TestList));
        foreach (var fp in formulas.Where(f => testIds.Contains(f.TestId)))
            problems.Add(new SuiteProblem(fp.Error.Code, SeverityOf(fp.Error.Code), "base", fp.TestId, fp.Error.Message));

        var byId = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var t in resolved.TestList) byId[t.Id] = t.IsChecklist;
        var constantIds = resolved.Constants.Select(c => c.Id).ToList();
        foreach (var test in resolved.Tests.Select(rt => rt.Test).Where(t => testIds.Contains(t.Id)))
        {
            var hasLimits = test.Limits is { } lim &&
                            (!string.IsNullOrWhiteSpace(lim.Min) || !string.IsNullOrWhiteSpace(lim.Max) || !string.IsNullOrWhiteSpace(lim.Pass))
                            || test.AuthorityLimits?.Any(a => !a.IsEmpty) == true;
            for (var i = 0; i < (test.AuthorityLimits?.Count ?? 0); i++)
                if (test.AuthorityLimits![i].IsEmpty)
                    problems.Add(new SuiteProblem("S429", ProblemSeverity.Error, "base", test.Id,
                        $"Regulatory limit {i + 1} ({test.AuthorityLimits[i].Authority}) of '{test.Id}' has no minimum, maximum or pass."));
            if (test.IsInformational && hasLimits)
                problems.Add(new SuiteProblem("S409", ProblemSeverity.Error, "base", test.Id, "An Informational test can't have limits."));
            if (!test.IsChecklist && !test.IsInformational && !hasLimits)
                problems.Add(new SuiteProblem("W508", ProblemSeverity.Warning, "base", test.Id, $"'{test.Id}' has no limits, so it always passes. Make it Informational?"));
            if (test.Limits is { } strict && ((strict.MinExclusive && string.IsNullOrWhiteSpace(strict.Min)) || (strict.MaxExclusive && string.IsNullOrWhiteSpace(strict.Max))))
                problems.Add(new SuiteProblem("W514", ProblemSeverity.Warning, "base", test.Id, $"'{test.Id}' has a strict limit with no value; the strict setting is ignored."));
            foreach (var input in test.Inputs.Where(i => !ReadingsPattern.IsMatch(i.ReadingRule)))
                problems.Add(new SuiteProblem("S413", ProblemSeverity.Error, "base", test.Id,
                    $"Input '{input.Id}' has the readings rule '{input.ReadingRule}'; it must be \"1\" to \"20\" or \"n\"."));
            AddWalkthroughProblems(problems, test, "base", string.Empty, imageExists);
            AddTestCaseProblems(problems, test, "base", string.Empty, resolved.Constants);
            if (!test.IsChecklist) AddUnusedInputs(problems, test, byId, constantIds);
        }

        return problems;
    }

    /// <summary>W502 for one numeric base test, as <see cref="Validate"/> gives it.</summary>
    private static void AddUnusedInputs(List<SuiteProblem> problems, SuiteTest test, Dictionary<string, bool> byId, List<string> constantIds)
    {
        var inputIds = test.Inputs.Select(i => i.Id).ToList();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unparsed = false;
        foreach (var (part, text) in new[] { (FormulaPart.Formula, test.Formula), (FormulaPart.Min, test.Limits?.Min), (FormulaPart.Max, test.Limits?.Max),
                     (FormulaPart.Pass, test.Limits?.Pass) }.Concat((test.AuthorityLimits ?? []).SelectMany(a => new[]
                     { (FormulaPart.Min, a.Limits.Min), (FormulaPart.Max, a.Limits.Max), (FormulaPart.Pass, a.Limits.Pass) })))
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            var check = FormulaValidator.Validate(text, new ValidationContext(part, test.Id, inputIds, constantIds, byId));
            unparsed |= check.Errors.Any(e => e.Code.StartsWith("F1", StringComparison.Ordinal));
            foreach (var id in check.UsedInputs) used.Add(id);
        }
        if (unparsed) return;
        foreach (var input in test.Inputs.Where(i => !used.Contains(i.Id)))
            problems.Add(new SuiteProblem("W502", ProblemSeverity.Warning, "base", test.Id, $"Input '{input.Id}' isn't used by the formula or limits."));
    }
}

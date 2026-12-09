using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The sample result of one suite test: the result text the testing dialog shows and its status (Pass, Fail, Recorded…).</summary>
public sealed record SampleResult(string Text, string Status)
{
    /// <summary>The status of a chip whose test is being worked out again after an edit (TST-05).</summary>
    public const string CheckingStatus = "Checking";

    /// <summary>The chip shown while the test waits to be worked out again (TST-05).</summary>
    public static readonly SampleResult Checking = new("Checking…", CheckingStatus);
}

/// <summary>
/// Works out a sample result for every test of a suite draft (redesign C1: the chips of the outline). It fills one throwaway trial
/// testing dialog on the base suite with the live preview's sample readings (an input's target, else 1; a checklist item passes) and the
/// demonstration values of each input page (<see cref="PageDemoData"/>), and reads each test card's result. Nothing is saved: the
/// dialog is in trial mode and is never registered with the crash handler.
/// </summary>
public static class SuiteSampleResults
{
    private const int SampleOpenReadings = 3;

    /// <summary>
    /// The sample result of each test by id. A suite the formula engine cannot work out may throw: the caller runs this through
    /// <c>ViewModelBase.Attempt</c> and keeps the chips it had.
    /// </summary>
    /// <param name="only">
    /// TST-05: work out only these tests (an edited test and the tests that read it); the trial dialog then holds just them and the
    /// tests they read (<see cref="SuiteFormulaGraph.TestsReadBy"/>), not the whole suite. Null: every test.
    /// </param>
    public static IReadOnlyDictionary<string, SampleResult> Compute(SuiteDefinition definition, string? modality,
        IReadOnlyCollection<string>? only = null)
    {
        var results = new Dictionary<string, SampleResult>(StringComparer.Ordinal);
        var resolved = SuiteResolver.ResolveLayers(definition, null, null);
        if (only is not null) resolved = Narrowed(resolved, Needed(definition, only));
        var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in resolved.Pages)
            foreach (var (key, value) in PageDemoData.Fill(page)) inputs[key] = value;
        var session = new TestSession
        {
            UnitType = modality ?? string.Empty,
            ProtocolName = "Sample results",
            FormulaRules = FormulaRuleSets.NewestStored
        };
        foreach (var rt in resolved.Tests)
        {
            var test = rt.Test;
            var readings = new Dictionary<string, string?>(inputs, StringComparer.OrdinalIgnoreCase);
            foreach (var input in test.Inputs)
            {
                if (string.IsNullOrWhiteSpace(input.Id)) continue;
                var count = test.IsChecklist || !input.IsMultiReading ? 1 : Math.Clamp(input.FixedReadingCount ?? SampleOpenReadings, 1, ReadingKeys.MaxOpenReadings);
                var sample = test.IsChecklist ? TestStatus.ItemPass : (input.Nominal ?? 1).ToString(CultureInfo.CurrentCulture);
                for (var i = 1; i <= count; i++)
                    readings[!test.IsChecklist && input.IsMultiReading ? ReadingKeys.Key(input.Id, i) : input.Id] = sample;
            }
            session.Results.Add(new TestResult { TestId = test.Id, TestName = test.Name, Inputs = readings });
        }

        var owner = new TestSessionEditorViewModel(new DialogManager(), new Sites(), new Units { Modality = modality }, resolved, session, mode: SessionMode.Trial);
        CrashHandler.UnregisterDraftSaver(owner);
        foreach (var card in owner.Tests)
            if (card.SuiteTest is { } test && (only is null || only.Contains(test.Id)))
                results[test.Id] = new SampleResult(card.ResultText, card.Status);
        return results;
    }

    /// <summary>The tests to work out and every test they read, so a reader never finds what it reads missing.</summary>
    private static HashSet<string> Needed(SuiteDefinition definition, IReadOnlyCollection<string> only)
    {
        var graph = SuiteFormulaGraph.Build(definition);
        var needed = new HashSet<string>(only, StringComparer.Ordinal);
        foreach (var id in only) needed.UnionWith(graph.TestsReadBy(id));
        return needed;
    }

    /// <summary>The resolved suite with only the <paramref name="needed"/> tests (pages, constants and the rest unchanged).</summary>
    private static ResolvedSuite Narrowed(ResolvedSuite resolved, HashSet<string> needed) => new()
    {
        Scope = resolved.Scope,
        Make = resolved.Make,
        Model = resolved.Model,
        Equipment = resolved.Equipment,
        GeneralNotes = resolved.GeneralNotes,
        Constants = resolved.Constants,
        Pages = resolved.Pages,
        Tests = resolved.Tests.Where(t => needed.Contains(t.Test.Id)).ToList(),
        Problems = resolved.Problems,
        Notices = resolved.Notices,
        LeftOutIds = resolved.LeftOutIds
    };
}

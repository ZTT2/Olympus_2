using System;
using System.Collections.Generic;
using System.Globalization;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The sample result of one suite test: the result text the testing dialog shows and its status (Pass, Fail, Recorded…).</summary>
public sealed record SampleResult(string Text, string Status);

/// <summary>
/// Works out a sample result for every test of a suite draft (redesign C1: the chips of the outline). It fills one throwaway trial
/// testing dialog on the base suite with the live preview's sample readings (an input's target, else 1; a checklist item passes) and the
/// demonstration values of each input page (<see cref="PageDemoData"/>), and reads each test card's result. Nothing is saved: the
/// dialog is in trial mode and is never registered with the crash handler.
/// </summary>
public static class SuiteSampleResults
{
    private const int SampleOpenReadings = 3;

    /// <summary>The sample result of each test by id; empty when the suite could not be worked out (never throws).</summary>
    public static IReadOnlyDictionary<string, SampleResult> Compute(SuiteDefinition definition, string? modality) => Compute(definition, modality, out _);

    /// <summary>As <see cref="Compute(SuiteDefinition, string?)"/>; <paramref name="error"/> says why the suite could not be worked out (null when it could).</summary>
    public static IReadOnlyDictionary<string, SampleResult> Compute(SuiteDefinition definition, string? modality, out string? error)
    {
        error = null;
        var results = new Dictionary<string, SampleResult>(StringComparer.Ordinal);
        try
        {
            var resolved = SuiteResolver.ResolveLayers(definition, null, null);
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
                if (card.SuiteTest is { } test) results[test.Id] = new SampleResult(card.ResultText, card.Status);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            error = e.GetType().Name + ": " + e.Message;
            results.Clear();
        }
        return results;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Training;

/// <summary>One test result of a report drill: what was measured against which limit, and the words that name the test.</summary>
public sealed record DrillTestResult(string Test, string Value, string Limit, bool Passed, IReadOnlyList<string> Names);

/// <summary>A report drill set (SPH.09): a unit and its test results.</summary>
public sealed record ReportDrillSet(string Key, string Unit, IReadOnlyList<DrillTestResult> Results);

/// <summary>One item a report needs, and whether the draft has it.</summary>
public sealed record ReportCheckItem(string Section, string Text, bool Done);

/// <summary>
/// The report-writing drill (SPH.09, pure): the trainee drafts the Findings and Recommendations of a set of test results; Olympus lists
/// what is missing: each failed test named in the findings with its measured value and its limit, and a recommendation (an action) for
/// each failed test. A passed test needs nothing.
/// </summary>
public static class ReportDrill
{
    /// <summary>Words that make a sentence a recommendation (an action to take).</summary>
    public static IReadOnlyList<string> ActionWords { get; } =
        ["service", "recalibrat", "calibrat", "repeat", "replace", "adjust", "repair", "realign", "retest", "re-test", "check", "investigat", "remove from use"];

    public static IReadOnlyList<ReportDrillSet> All { get; } =
    [
        new("ct-annual", "CT 2 · Revolution EVO · annual test",
        [
            new("CT number of water", "2 HU", "±5 HU", true, ["water", "ct number"]),
            new("Uniformity (edge − centre)", "9 HU", "5 HU", false, ["uniformity", "edge"]),
            new("Noise", "4.3 HU", "baseline +20 % (4.8 HU)", true, ["noise"]),
            new("CTDIvol (head)", "61.0 mGy", "±20 % of console (52.3 mGy, so 41.8–62.8)", true, ["ctdi"]),
            new("Slice thickness (5 mm)", "6.6 mm", "±1 mm", false, ["slice"])
        ]),
        new("rad-annual", "DX room 1 · annual test",
        [
            new("kV accuracy (80 kV)", "86.9 kV", "±5 %", false, ["kv", "kvp"]),
            new("Half-value layer (80 kV)", "3.1 mm Al", "≥ 2.9 mm Al", true, ["hvl", "half-value"]),
            new("Light field alignment", "2.6 cm", "2 % of SID (2.0 cm)", false, ["light field", "alignment", "collimat"]),
            new("Output reproducibility", "CV 0.8 %", "CV ≤ 5 %", true, ["reproducib"])
        ])
    ];

    /// <summary>What the draft must hold for <paramref name="set"/>, each marked done or missing (pure, case-insensitive).</summary>
    public static IReadOnlyList<ReportCheckItem> Check(ReportDrillSet set, string? findings, string? recommendations)
    {
        ArgumentNullException.ThrowIfNull(set);
        var f = (findings ?? string.Empty).ToLowerInvariant();
        var r = (recommendations ?? string.Empty).ToLowerInvariant();
        var items = new List<ReportCheckItem>();
        foreach (var t in set.Results.Where(t => !t.Passed))
        {
            items.Add(new ReportCheckItem("Findings", $"Name the failed test: {t.Test}", t.Names.Any(n => f.Contains(n, StringComparison.Ordinal))));
            items.Add(new ReportCheckItem("Findings", $"Give the measured value: {t.Value}", f.Contains(FirstNumber(t.Value), StringComparison.Ordinal)));
            items.Add(new ReportCheckItem("Findings", $"Give the limit: {t.Limit}", f.Contains(FirstNumber(t.Limit), StringComparison.Ordinal)));
            var sentences = r.Split(['.', '\n', ';'], StringSplitOptions.RemoveEmptyEntries);
            items.Add(new ReportCheckItem("Recommendations", $"Recommend an action for: {t.Test}",
                sentences.Any(s => t.Names.Any(n => s.Contains(n, StringComparison.Ordinal)) && ActionWords.Any(a => s.Contains(a, StringComparison.Ordinal)))));
        }

        return items;
    }

    /// <summary>The first number in a text ("±5 %" → "5", "9 HU" → "9"), or the text when it has none.</summary>
    public static string FirstNumber(string text)
    {
        var start = -1;
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsDigit(text[i])) { if (start < 0) start = i; }
            else if (start >= 0 && !(text[i] == '.' && i + 1 < text.Length && char.IsDigit(text[i + 1]))) return text[start..i];
        }

        return start >= 0 ? text[start..] : text.ToLowerInvariant();
    }

    /// <summary>The share of items done, 0–100.</summary>
    public static double Score(IReadOnlyList<ReportCheckItem> items) => items.Count == 0 ? 100 : 100.0 * items.Count(i => i.Done) / items.Count;
}

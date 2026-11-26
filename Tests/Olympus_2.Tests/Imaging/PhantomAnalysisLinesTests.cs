using System.Collections.Generic;
using System.Linq;
using Olympus.PhantomQa;
using Olympus.Simulation.Criteria;
using Olympus_2.ViewModels.PhantomAnalysis;

namespace Olympus_2.Tests.Imaging;

/// <summary>The Phantom analysis tab's lines: criteria verdicts, the baseline rule and confirmed manual values (pure).</summary>
public class PhantomAnalysisLinesTests
{
    private static readonly QaWindow Window = new("Uniformity", 100, 0);
    private static readonly CriteriaTable Acr2017 = CriteriaTables.Get(CriteriaTables.AcrCt2017), Acr2004 = CriteriaTables.Get(CriteriaTables.AcrCt2004);
    private static readonly Dictionary<string, double> None = new();

    private static QaMetric Metric(string test, string group, double? value, bool manual = false, double? expected = null) =>
        new(test, group, test, test == "noise" ? "HU" : "", value, expected, value, "", null, null, Window, manual);

    private static PhantomAnalysisLine Line(IReadOnlyList<QaMetric> metrics, string test, CriteriaTable table, Dictionary<string, double>? baseline = null,
        Dictionary<string, double>? confirmed = null) =>
        PhantomAnalysisLines.Build(metrics, baseline, confirmed ?? None, table, ProtocolFamily.AdultAbdomen, BaselineTolerances.Default)
            .SelectMany(g => g.Lines).Single(l => l.Test == test);

    [Fact]
    public void A_criteria_limit_judges_the_value()
    {
        var bone = Line([Metric("ct-number:bone", "CT number", 990)], "ct-number:bone", Acr2017);
        Assert.Equal("Fail", bone.Verdict!.Label);
        Assert.Contains("ACR 2017", bone.LimitText);
    }

    [Fact]
    public void Noise_without_a_limit_waits_for_a_baseline_then_is_judged_against_it()
    {
        var metrics = new[] { Metric("noise", "Noise", 5.0) };
        Assert.Equal(PhantomAnalysisLines.NoLimitNoBaseline, Line(metrics, "noise", Acr2017).LimitText);
        var within = Line(metrics, "noise", Acr2017, new Dictionary<string, double> { ["noise"] = 4.5 });
        Assert.Equal("Pass", within.Verdict!.Label);
        Assert.Contains("Δ +0.5", within.BaselineText);
        Assert.Equal("Fail", Line(metrics, "noise", Acr2017, new Dictionary<string, double> { ["noise"] = 3.0 }).Verdict!.Label);
    }

    [Fact]
    public void Resolution_without_a_limit_may_drop_by_the_tolerance()
    {
        // ACR 2017 has no resolution limit for adult head: the baseline decides
        var metrics = new[] { Metric("resolution", "Resolution", 6) };
        var line = PhantomAnalysisLines.Build(metrics, new Dictionary<string, double> { ["resolution"] = 7 }, None, Acr2017, ProtocolFamily.AdultHead,
            BaselineTolerances.Default).Single().Lines.Single();
        Assert.Equal("Pass", line.Verdict!.Label);
        line = PhantomAnalysisLines.Build(metrics, new Dictionary<string, double> { ["resolution"] = 8 }, None, Acr2017, ProtocolFamily.AdultHead,
            BaselineTolerances.Default).Single().Lines.Single();
        Assert.Equal("Fail", line.Verdict!.Label);
    }

    [Fact]
    public void A_manual_line_shows_its_suggestion_until_confirmed()
    {
        var metrics = new[] { Metric("slice-width", "Slice width", 4.0, manual: true, expected: 5.0) };
        var suggested = Line(metrics, "slice-width", Acr2004);
        Assert.Same(PhantomAnalysisLines.ConfirmChip, suggested.Verdict);
        Assert.StartsWith("Suggested", suggested.MeasuredText);
        var confirmed = Line(metrics, "slice-width", Acr2004, confirmed: new Dictionary<string, double> { ["slice-width"] = 4.5 });
        Assert.Equal("Pass", confirmed.Verdict!.Label); // |4.5 − 5| ≤ 1.5
        Assert.Equal("Fail", Line(metrics, "slice-width", Acr2004, confirmed: new Dictionary<string, double> { ["slice-width"] = 3.0 }).Verdict!.Label);
    }

    [Theory]
    [InlineData("ACR Head", "Adult Head")]
    [InlineData("ACR Ped Head", "Pediatric Head")]
    [InlineData("ACR Ped Abd", "Pediatric Abdomen")]
    [InlineData("ACR ABD PELV W", "Adult Abdomen")]
    [InlineData("HRCT chest", "High-Resolution Chest")]
    public void The_protocol_family_is_guessed_from_the_description(string description, string family) =>
        Assert.Equal(family, PhantomAnalysisLines.GuessFamily(description).Label);
}

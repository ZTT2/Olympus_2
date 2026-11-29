using Avalonia.Headless.XUnit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Services;

/// <summary>
/// WP-72: the dose report says when its recalculated steps disagree with the stored results (A14-09), and an SSDE whose
/// effective diameter is outside the AAPM Report 204 fit range is flagged beside the result, with the numbers unchanged (A04-06).
/// </summary>
public class DoseReportIntegrityTests
{
    public DoseReportIntegrityTests() => TestEnvironment.UseInvariantNumbers();

    private static Dictionary<string, string?> CtInputs(string ap, string lat, string phantom = "32") =>
        new(StringComparer.OrdinalIgnoreCase) { ["ctdi"] = "10", ["length"] = "40", ["phantom"] = phantom, ["ap"] = ap, ["lat"] = lat };

    private static DoseCalculation Ct(string ap, string lat, string phantom = "32") =>
        DoseWorksheet.Calculate(DoseReport.Ct, DoseWorksheet.CtDlp, CtInputs(ap, lat, phantom));

    private static DoseReport Stored(Dictionary<string, string?> inputs, Action<Dictionary<string, double?>>? change = null)
    {
        var calc = DoseWorksheet.Calculate(DoseReport.Ct, DoseWorksheet.CtDlp, inputs);
        var results = new Dictionary<string, double?>(calc.Results, StringComparer.OrdinalIgnoreCase);
        change?.Invoke(results);
        return new DoseReport { ExamType = DoseReport.Ct, Method = DoseWorksheet.CtDlp, Inputs = inputs, Results = results };
    }

    // ------------------------------------------------------------------ SSDE numbers (characterisation) and the flag

    [Theory]
    [InlineData("20", "30", 32)]
    [InlineData("8", "8", 32)]
    [InlineData("45", "45", 32)]
    [InlineData("300", "30", 32)]
    [InlineData("5", "5", 32)]
    [InlineData("6", "6", 16)]
    [InlineData("55", "55", 16)]
    [InlineData("60", "60", 16)]
    public void Characterisation_the_ssde_is_the_aapm_204_fit_at_any_diameter(string ap, string lat, int phantom)
    {
        var (a, b) = phantom == 32 ? (3.704369, 0.03671937) : (1.874799, 0.03871313);
        var deff = Math.Sqrt(double.Parse(ap) * double.Parse(lat));

        var calc = Ct(ap, lat, phantom.ToString());

        Assert.Null(calc.Problem);
        Assert.Equal(a * Math.Exp(-b * deff) * 10, calc.Results[DoseWorksheet.Ssde]);
        Assert.Equal(400, calc.Results[DoseWorksheet.Dlp]);
        Assert.Equal(2, calc.Steps.Count);
    }

    [Theory]
    [InlineData("20", "30", "32", null)]
    [InlineData("8", "8", "32", null)]          // the ends are inside the fit range
    [InlineData("45", "45", "32", null)]
    [InlineData("7.9", "8", "32", "outside the fit range (8–45 cm)")]
    [InlineData("45", "45.1", "32", "outside the fit range (8–45 cm)")]
    [InlineData("300", "30", "32", "outside the fit range (8–45 cm)")]
    [InlineData("6", "6", "16", null)]
    [InlineData("55", "55", "16", null)]
    [InlineData("5", "6", "16", "outside the fit range (6–55 cm)")]
    [InlineData("56", "55", "16", "outside the fit range (6–55 cm)")]
    public void An_ssde_outside_the_fit_range_is_flagged_beside_the_result(string ap, string lat, string phantom, string? flag)
    {
        var calc = Ct(ap, lat, phantom);
        var ssde = calc.Results[DoseWorksheet.Ssde]!.Value;

        var lines = DoseWorksheet.ResultLines(calc.Results, calc);

        Assert.Equal(flag, calc.ResultFlags.TryGetValue(DoseWorksheet.Ssde, out var f) ? f : null);
        Assert.Contains($"{DoseWorksheet.Ssde}: {DoseWorksheet.F(ssde)}" + (flag is null ? "" : $" — {flag}"), lines);
        Assert.Contains($"{DoseWorksheet.Dlp}: {DoseWorksheet.F(400)}", lines);   // other results are never flagged
        Assert.False(calc.ResultFlags.ContainsKey(DoseWorksheet.Dlp));
    }

    [Fact]
    public void The_fit_ranges_are_those_of_aapm_report_204()
    {
        Assert.Equal((8.0, 45.0), DoseCalculator.SsdeFitRangeCm(32));
        Assert.Equal((6.0, 55.0), DoseCalculator.SsdeFitRangeCm(16));
        Assert.Null(DoseCalculator.SsdeFitRangeCm(20));
    }

    [AvaloniaFact]
    public void The_worksheet_editor_shows_the_flag()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = new DoseReportEditorViewModel(new DialogManager(), site, new[] { unit }, null) { PatientMrn = "MRN-1", ExamType = DoseReport.Ct };
        foreach (var (key, value) in CtInputs("300", "30"))
            editor.Fields.Single(f => f.Field.Key == key).Value = value;

        Assert.Contains(editor.ResultLines, l => l.StartsWith(DoseWorksheet.Ssde) && l.EndsWith(" — outside the fit range (8–45 cm)"));

        editor.Fields.Single(f => f.Field.Key == "ap").Value = "30";
        Assert.Contains(editor.ResultLines, l => l.StartsWith(DoseWorksheet.Ssde) && !l.Contains("fit range"));
    }

    [Fact]
    public void The_report_prints_the_flag_beside_the_stored_ssde()
    {
        var report = Stored(CtInputs("300", "30"));

        var display = new DoseReportDisplay(report, "Site", []);

        Assert.Contains($"{DoseWorksheet.Ssde}: {DoseWorksheet.F(report.Results[DoseWorksheet.Ssde]!.Value)} — outside the fit range (8–45 cm)",
            display.Results);
        Assert.Null(display.RecalculationNote);
    }

    // ------------------------------------------------------------------ stored results against recalculated steps

    [Fact]
    public void A_report_whose_steps_agree_with_its_stored_results_is_unchanged()
    {
        var report = Stored(CtInputs("20", "30"));

        var display = new DoseReportDisplay(report, "Site", []);

        Assert.Null(display.RecalculationNote);
        Assert.False(display.HasRecalculationNote);
        Assert.Equal(report.Results.Select(r => $"{r.Key}: {DoseWorksheet.F(r.Value!.Value)}"), display.Results);
        Assert.Equal(DoseWorksheet.Calculate(report.ExamType, report.Method, report.Inputs).Steps, display.Steps);
    }

    [Fact]
    public void A_report_whose_steps_give_another_result_keeps_the_stored_one_and_says_so()
    {
        var report = Stored(CtInputs("20", "30"), r => r[DoseWorksheet.Dlp] = 380);

        var display = new DoseReportDisplay(report, "Site", []);

        Assert.Contains($"{DoseWorksheet.Dlp}: 380", display.Results);
        Assert.Equal("These steps were recalculated with the current worksheet and give " +
                     $"{DoseWorksheet.Dlp} 400; the stored result is {DoseWorksheet.Dlp} 380.", display.RecalculationNote);
        Assert.True(display.HasRecalculationNote);
        Assert.NotEmpty(DoseReportService.GeneratePdf(display));
    }

    [Fact]
    public void A_difference_hidden_by_the_printed_figures_is_no_mismatch()
    {
        var report = Stored(CtInputs("20", "30"), r => r[DoseWorksheet.Dlp] = 400.0000001);
        Assert.Null(new DoseReportDisplay(report, "Site", []).RecalculationNote);
    }

    [Fact]
    public void A_stored_result_the_worksheet_no_longer_gives_is_a_mismatch()
    {
        var report = Stored(CtInputs("20", "30"), r => r[DoseWorksheet.EffectiveDose] = 6);

        var note = new DoseReportDisplay(report, "Site", []).RecalculationNote;

        Assert.Equal("These steps were recalculated with the current worksheet and give " +
                     $"{DoseWorksheet.EffectiveDose} no value; the stored result is {DoseWorksheet.EffectiveDose} 6.00.", note);
    }
}

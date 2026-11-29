using System.Globalization;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>
/// WP-70 (A04-09): the CT worksheet's SSDE entry. Half an AP/lateral pair and a phantom other than 16 or 32 cm are
/// refused while typing; a stored report is rebuilt exactly as before (a stored 16.4 cm phantom still computes as 16).
/// </summary>
public class DoseWorksheetSsdeEntryTests
{
    private static Dictionary<string, string?> Ct(string? phantom = null, string? ap = null, string? lat = null)
    {
        var inputs = new Dictionary<string, string?> { ["ctdi"] = "10", ["length"] = "40" };
        if (phantom is not null) inputs["phantom"] = phantom;
        if (ap is not null) inputs["ap"] = ap;
        if (lat is not null) inputs["lat"] = lat;
        return inputs;
    }

    private static T Invariant<T>(Func<T> act)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            return act();
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Theory]
    [InlineData("20", null)]
    [InlineData(null, "30")]
    public void Typing_only_one_of_AP_and_lateral_asks_for_both(string? ap, string? lat)
    {
        var calc = DoseWorksheet.Calculate(DoseReport.Ct, DoseWorksheet.CtDlp, Ct("32", ap, lat), typed: true);

        Assert.Equal("Enter both AP and lateral to calculate SSDE.", calc.Problem);
        Assert.False(calc.Results.ContainsKey(DoseWorksheet.Ssde));
    }

    [Theory]
    [InlineData("16.4", "20", "30")]
    [InlineData("20", "20", "30")]
    [InlineData("24", null, null)]
    public void Typing_a_phantom_other_than_16_or_32_is_refused(string phantom, string? ap, string? lat)
    {
        var calc = DoseWorksheet.Calculate(DoseReport.Ct, DoseWorksheet.CtDlp, Ct(phantom, ap, lat), typed: true);

        Assert.Equal("CTDI phantom: enter 16 or 32 cm.", calc.Problem);
        Assert.False(calc.Results.ContainsKey(DoseWorksheet.Ssde));
    }

    [Theory]
    [InlineData("16")]
    [InlineData("32")]
    public void Typing_a_16_or_32_cm_phantom_with_both_dimensions_gives_the_SSDE(string phantom)
    {
        var calc = DoseWorksheet.Calculate(DoseReport.Ct, DoseWorksheet.CtDlp, Ct(phantom, "20", "30"), typed: true);

        Assert.Null(calc.Problem);
        Assert.True(calc.Results.ContainsKey(DoseWorksheet.Ssde));
    }

    [Fact]
    public void A_stored_report_with_a_16_4_cm_phantom_is_rebuilt_as_before()
    {
        var report = new DoseReport
        {
            ExamType = DoseReport.Ct, Method = DoseWorksheet.CtDlp, ExamDate = new DateTime(2026, 3, 2),
            Inputs = Ct("16.4", "20", "30"),
            Results = new Dictionary<string, double?> { [DoseWorksheet.Dlp] = 400, [DoseWorksheet.Ssde] = 7.263141132978449 }
        };

        var (calc, display) = Invariant(() => (DoseWorksheet.Calculate(report.ExamType, report.Method, report.Inputs),
            new DoseReportDisplay(report, "Site", Array.Empty<Olympus_2.Models.Units>())));

        Assert.Null(calc.Problem);
        Assert.Equal(7.263141132978449, calc.Results[DoseWorksheet.Ssde]!.Value, 12);
        Assert.Equal(new[]
        {
            "DLP = 10.0 mGy × 40.0 cm = 400 mGy·cm",
            "D_eff = √(20.0 × 30.0) = 24.5 cm; SSDE = f(D_eff, 16 cm phantom) × CTDIvol = 7.26 mGy (AAPM Report 204)"
        }, display.Steps);
        Assert.Equal(new[] { "Dose-length product (mGy·cm): 400", "Size-specific dose estimate (mGy): 7.26" }, display.Results);
    }

    [Fact]
    public void A_stored_report_with_only_the_AP_dimension_is_rebuilt_as_before()
    {
        var report = new DoseReport
        {
            ExamType = DoseReport.Ct, Method = DoseWorksheet.CtDlp, ExamDate = new DateTime(2026, 3, 2),
            Inputs = Ct("32", "20"),
            Results = new Dictionary<string, double?> { [DoseWorksheet.Dlp] = 400 }
        };

        var (calc, display) = Invariant(() => (DoseWorksheet.Calculate(report.ExamType, report.Method, report.Inputs),
            new DoseReportDisplay(report, "Site", Array.Empty<Olympus_2.Models.Units>())));

        Assert.Null(calc.Problem);
        Assert.True(calc.IsComplete);
        Assert.Equal(new[] { "DLP = 10.0 mGy × 40.0 cm = 400 mGy·cm" }, display.Steps);
    }
}

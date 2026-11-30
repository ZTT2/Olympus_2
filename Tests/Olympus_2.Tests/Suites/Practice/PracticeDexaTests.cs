using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's bone densitometry (DEXA) suite and report templates (<c>PracticeSuites/dexa</c>, built from the GE V5 and Hologic V6 Excel
/// templates) against the completed surveys and template samples: the suite validates, each template matches its make's suite, every golden
/// case reproduces the Excel's pass/fail, and the reports render.
/// </summary>
public class PracticeDexaTests
{
    private const string Folder = "dexa";
    private const string Suite = "dexa.olympus-suite.json";
    private const string GeTemplate = "dexa-ge.olympus-template.json";
    private const string HologicTemplate = "dexa-hologic.olympus-template.json";

    public static TheoryData<string> CaseIds() => PracticeHarness.CaseIds(Folder);

    [Fact]
    public void The_suite_reads_and_has_no_validation_error()
    {
        Assert.Equal(2, PracticeHarness.ReadSuite(Folder, Suite).Tests.Count);          // generic results and scatter; the make layers hold the rest
        var errors = PracticeHarness.ValidationErrors(Folder, Suite, Modalities.DEXA);
        Assert.True(errors == "", errors);
    }

    [Theory]
    [InlineData(GeTemplate, "GE", 5)]
    [InlineData(HologicTemplate, "Hologic", 6)]
    public void Each_template_has_no_problem_against_its_makes_suite(string template, string make, int tests)
    {
        Assert.Equal("", PracticeHarness.TemplateProblems(Folder, template, Suite, Modalities.DEXA, make));
        var resolved = Olympus_2.Models.Testing.Suites.SuiteResolver.Resolve(PracticeHarness.ReadSuite(Folder, Suite), make, "Any",
            new Dictionary<string, Olympus_2.Models.Testing.Suites.Formulas.UnitAttributeValue>());
        Assert.Equal(tests, resolved.TestList.Count);
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_completed_report_gives_the_Excel_results(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, $"{caseId} {run.Case.GetProperty("make")} {run.Case.GetProperty("model")}:\n" + string.Join("\n", problems));
    }

    private static PracticeHarness.Run Change(string caseId, Action<JsonNode> edit, string expected)
    {
        var node = JsonNode.Parse(PracticeHarness.Case(Folder, caseId).GetRawText())!;
        edit(node);
        node["expected"] = JsonNode.Parse(expected);
        node.AsObject().Remove("skip");
        return PracticeHarness.Evaluate(Folder, JsonDocument.Parse(node.ToJsonString()).RootElement);
    }

    [Fact]
    public void A_phantom_BMD_deviation_over_1_5_percent_fails_the_GE_results()
    {
        var run = Change("dexa-ge-01", n => n["cells"]!["geMedium.deviation"] = -1.8, """{ "geResults": { "status": "Fail" } }""");
        Assert.Empty(PracticeHarness.Compare(run));
    }

    [Fact]
    public void A_tissue_mean_outside_its_limits_fails_the_GE_composition_calibration_even_when_marked_Pass()
    {
        var run = Change("dexa-ge-01", n => n["tables"]!["geComp.rows.avg"]![2] = 13.2, """{ "geComp": { "status": "Fail" } }""");
        Assert.Empty(PracticeHarness.Compare(run));
    }

    [Fact]
    public void An_operator_station_within_1_m_fails_the_scatter_test()
    {
        var run = Change("dexa-hologic-01", n => n["tables"]!["scatter.rows.operator"]![0] = "No", """{ "hScatter": { "status": "Fail" } }""");
        Assert.Empty(PracticeHarness.Compare(run));
    }

    [Fact]
    public void A_plot_mean_more_than_1_5_percent_from_the_reference_fails_the_Hologic_trend_even_when_marked_Pass()
    {
        // The Excel computes the "< ±1.5%" column but its summary uses only the typed Pass / Fail.
        var run = Change("dexa-hologic-01", n => n["tables"]!["hTrend.plots.plotMean"]![1] = 49.5, """{ "hTrend": { "status": "Fail" } }""");
        Assert.Empty(PracticeHarness.Compare(run));
    }

    [Fact]
    public void A_plot_marked_NA_is_left_out_of_the_Hologic_trend()
    {
        var run = Change("dexa-hologic-01", n =>
        {
            n["tables"]!["hTrend.plots.plotMean"]![2] = 60.0;                 // Area off by 10 %, but the plot is not used
            n["tables"]!["hTrend.plots.answer"]![2] = "N/A";
        }, """{ "hTrend": { "status": "Pass" } }""");
        Assert.Empty(PracticeHarness.Compare(run));
    }

    [Fact]
    public void The_BMD_change_is_judged_against_the_baseline_and_recorded_against_the_previous_survey()
    {
        var pass = Change("dexa-hologic-01", n =>
        {
            n["tables"]!["results.total.bmd"] = JsonNode.Parse("[0.890]");
            n["tables"]!["results.total.area"] = JsonNode.Parse("[54.4]");
            n["tables"]!["results.total.bmc"] = JsonNode.Parse("[48.3]");
            n["cells"] = JsonNode.Parse("""{ "hChange.previous": 0.888 }""");
        }, """{ "hChange": { "status": "Pass", "value": 0.4515 }, "hResults": { "value": 0.89 } }""");   // (0.890 - 0.886) / 0.886
        Assert.Empty(PracticeHarness.Compare(pass));
        var fail = Change("dexa-hologic-01", n => n["tables"]!["results.total.bmd"] = JsonNode.Parse("[0.910]"), """{ "hChange": { "status": "Fail" } }""");
        Assert.Empty(PracticeHarness.Compare(fail));
    }

    private static (List<string> Pages, string Text) Render(string caseId, string template, Action<JsonNode>? edit = null, string[]? notPerformed = null)
    {
        var node = JsonNode.Parse(PracticeHarness.Case(Folder, caseId).GetRawText())!;
        edit?.Invoke(node);
        if (notPerformed is not null) node["notPerformed"] = new JsonArray(notPerformed.Select(id => (JsonNode)id).ToArray());
        var run = PracticeHarness.Evaluate(Folder, JsonDocument.Parse(node.ToJsonString()).RootElement);
        var (_, pages) = PracticeHarness.Render(Folder, template, Modalities.DEXA, run);
        return (pages, string.Join("\n", pages));
    }

    private static void AssertFrame(List<string> pages)
    {
        Assert.Contains("DEXA", pages[0]);                               // cover on its own page
        Assert.Contains("Physics", pages[0]);
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);     // the Credentials sheet is the last page
    }

    [Fact]
    public void The_GE_report_renders_every_section_and_row()
    {
        var (pages, text) = Render("dexa-ge-01", GeTemplate);
        AssertFrame(pages);
        foreach (var heading in new[] { "Quality Assurance Summary", "DEXA Results Summary", "BMD Calibration", "Composition Calibration", "Radiation Scatter Measurements" })
            Assert.Contains(heading, text);
        foreach (var row in new[] { "Startup Status", "X-Ray / Detector Status", "Phantom Status", "BMD High", "BMD Low", "Fat", "Normal", "Lean", "1 m from phantom", "Operator Station" })
            Assert.Contains(row, text);
        Assert.Contains("BMD Medium (3.000 mA)", text);
        Assert.Contains("25.3", text);
        Assert.DoesNotContain("Trend Summary", text);
    }

    [Fact]
    public void A_GE_test_marked_not_performed_hides_its_section()
    {
        // The name also appears on the summary page, so the sections' own pages (after the summary) are compared.
        static string Sections(List<string> pages) => string.Join("\n", pages.Skip(2).Take(pages.Count - 3));
        var on = Sections(Render("dexa-ge-01", GeTemplate).Pages);
        var (pages, _) = Render("dexa-ge-01", GeTemplate, notPerformed: ["geComp"]);
        AssertFrame(pages);
        var off = Sections(pages);
        Assert.Contains("Composition Calibration", on);
        Assert.DoesNotContain("Composition Calibration", off);
        Assert.Contains("BMD Calibration", off);
    }

    [Fact]
    public void The_Hologic_report_renders_every_section_and_row()
    {
        var (pages, text) = Render("dexa-hologic-01", HologicTemplate, n =>
        {
            n["tables"]!["results.total.area"] = JsonNode.Parse("[54.4]");
            n["tables"]!["results.total.bmc"] = JsonNode.Parse("[48.3]");
            n["tables"]!["results.total.bmd"] = JsonNode.Parse("[0.890]");
            n["cells"] = JsonNode.Parse("""{ "hChange.previous": 0.888 }""");
        });
        AssertFrame(pages);
        foreach (var heading in new[] { "Trend Summary", "DEXA Results Summary", "BMD Change", "Body Composition Calibration", "Radiographic Uniformity", "Radiation Scatter Measurements" })
            Assert.Contains(heading, text);
        foreach (var row in new[] { "Control Plot", "BMC", "Area", "Global SD", "High Air", "Low Air", "vs. Baseline", "vs. Previous", "1 m from phantom" })
            Assert.Contains(row, text);
        Assert.Contains("48.242", text);
        Assert.DoesNotContain("BMD Calibration", text);
        Assert.DoesNotContain("Quality Assurance Summary", text);
    }
}

using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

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
    public void A_calibration_chamber_more_than_0_030_from_its_expected_BMD_fails_the_GE_results()
    {
        // GE daily QA: the BMD of each chamber within 0.030 g/cm² of its expected value (1.500, 1.000, 0.500).
        var fail = Change("dexa-ge-01", n => n["tables"]!["geCal.rows.avg"]![1] = 1.031, """{ "geResults": { "status": "Fail", "value": 0.031 } }""");
        Assert.Empty(PracticeHarness.Compare(fail));
        // Exactly 0.030 passes, whichever way the floating point falls (1.53 - 1.5 = 0.030000000000000027).
        var edge = Change("dexa-ge-01", n => n["tables"]!["geCal.rows.avg"]![0] = 1.53, """{ "geResults": { "status": "Pass", "value": 0.03 } }""");
        Assert.Empty(PracticeHarness.Compare(edge));
        // A 2 % deviation of the Medium chamber (0.020 g/cm²) is within GE's tolerance; the old ±1.5 % limit would have failed it.
        var two = Change("dexa-ge-01", n => n["tables"]!["geCal.rows.avg"]![1] = 1.02, """{ "geResults": { "status": "Pass", "value": 0.02 } }""");
        Assert.Empty(PracticeHarness.Compare(two));
    }

    [Fact]
    public void An_operator_station_within_2_m_of_a_GE_Lunar_iDXA_fails_and_the_criterion_names_the_distance()
    {
        var run = Change("dexa-ge-05", _ => { }, """{ "geScatter": { "status": "Fail", "value": 1 } }""");
        Assert.Empty(PracticeHarness.Compare(run));
        Assert.Contains("2 m", run.Suite.TestList.Single(t => t.Id == "geScatter").Criteria);
        var prodigy = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, "dexa-ge-01"));
        Assert.DoesNotContain("Operator station at least 2 m", prodigy.Suite.TestList.Single(t => t.Id == "geScatter").Criteria);
    }

    [Theory]
    [InlineData("dexa-ge-01")]
    [InlineData("dexa-hologic-01")]
    public void An_untouched_session_is_not_a_Pass(string caseId)
    {
        // No answer defaults to Pass: with nothing entered no test is Pass or Fail.
        var source = PracticeHarness.Case(Folder, caseId);
        using var doc = JsonDocument.Parse($$"""{ "case": "empty", "suite": "dexa.olympus-suite.json", "make": "{{source.GetProperty("make").GetString()}}", "model": "{{source.GetProperty("model").GetString()}}", "tables": {}, "expected": {} }""");
        var run = PracticeHarness.Evaluate(Folder, doc.RootElement);
        foreach (var (id, result) in run.Results)
            Assert.True(result.Evaluation.Status != TestStatus.Pass && result.Evaluation.Status != TestStatus.Fail, $"{id} is {result.Evaluation.Status} on an empty session");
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
    public void The_BMD_change_is_judged_against_the_reference_mean_and_recorded_against_the_previous_survey()
    {
        // BMD reference mean 0.888, plot mean 0.886: 0.901 is 1.464 % above the reference mean (Pass) but 1.693 % above the plot mean.
        static void Scan(JsonNode n, string bmd)
        {
            n["tables"]!["results.total.bmd"] = JsonNode.Parse($"[{bmd}]");
            n["tables"]!["results.total.area"] = JsonNode.Parse("[54.4]");
            n["tables"]!["results.total.bmc"] = JsonNode.Parse("[48.3]");
            n["cells"] = JsonNode.Parse("""{ "hChange.previous": 0.888 }""");
        }
        var pass = Change("dexa-hologic-01", n => Scan(n, "0.901"), """{ "hChange": { "status": "Pass", "value": 1.464 }, "hResults": { "value": 0.901 } }""");
        Assert.Empty(PracticeHarness.Compare(pass));
        var fail = Change("dexa-hologic-01", n => Scan(n, "0.902"), """{ "hChange": { "status": "Fail", "value": 1.5766 } }""");
        Assert.Empty(PracticeHarness.Compare(fail));
        var low = Change("dexa-hologic-01", n => Scan(n, "0.874"), """{ "hChange": { "status": "Fail", "value": -1.5766 } }""");
        Assert.Empty(PracticeHarness.Compare(low));
    }

    private static (List<string> Pages, string Text) Render(string caseId, string template, Action<JsonNode>? edit = null, string[]? notPerformed = null, string? sampleName = null)
    {
        var node = JsonNode.Parse(PracticeHarness.Case(Folder, caseId).GetRawText())!;
        if (sampleName is not null) node["case"] = sampleName;      // the sample PDF is written under the case name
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
        var (pages, _) = Render("dexa-ge-01", GeTemplate, notPerformed: ["geComp"], sampleName: "dexa-ge-01-no-composition");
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
        foreach (var row in new[] { "Control Plot", "BMC", "Area", "Global SD", "High Air", "Low Air", "vs. Reference Mean", "vs. Baseline", "vs. Previous", "1 m from phantom" })
            Assert.Contains(row, text);
        Assert.Contains("48.242", text);
        Assert.DoesNotContain("BMD Calibration", text);
        Assert.DoesNotContain("Quality Assurance Summary", text);
    }

    [Fact]
    public void The_sections_print_only_their_tables_as_the_Excel_does()
    {
        foreach (var c in PracticeHarness.Cases(Folder))
        {
            var id = c.GetProperty("case").GetString()!;
            var template = id.Contains("hologic", StringComparison.OrdinalIgnoreCase) ? "dexa-hologic.olympus-template.json" : "dexa-ge.olympus-template.json";
            var run = PracticeHarness.Evaluate(Folder, c);
            var (_, pages) = PracticeHarness.Render(Folder, template, Modalities.DEXA, run);
            Assert.DoesNotContain("Limits", string.Join("\n", pages.Skip(2)));   // no Test / Result / Limits / Status table after the summary
        }
    }
}

using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's ultrasound suite and report template (<c>PracticeSuites/us</c>, built from the Ultrasound V5 Excel template)
/// against completed 2026 reports: the suite validates, the template matches its suite, every golden case reproduces the Excel's
/// pass/fail (except the faults the case's <c>skip</c> names), and the reports render.
/// </summary>
public class PracticeUltrasoundTests
{
    private const string Folder = "us";
    private const string Suite = "ultrasound.olympus-suite.json";
    private const string Template = "ultrasound.olympus-template.json";

    public static TheoryData<string> CaseIds() => PracticeHarness.CaseIds(Folder);

    [Fact]
    public void The_suite_reads_and_has_no_validation_error()
    {
        Assert.Equal(10, PracticeHarness.ReadSuite(Folder, Suite).Tests.Count);
        var errors = PracticeHarness.ValidationErrors(Folder, Suite, Modalities.Ultrasound);
        Assert.True(errors == "", errors);
    }

    [Fact]
    public void The_template_reads_and_has_no_problem_against_its_suite() =>
        Assert.Equal("", PracticeHarness.TemplateProblems(Folder, Template, Suite, Modalities.Ultrasound));

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_completed_report_gives_the_Excel_results(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, $"{caseId} {run.Case.GetProperty("make")} {run.Case.GetProperty("model")}:\n" + string.Join("\n", problems));
    }

    [Fact]
    public void A_negative_horizontal_error_over_5_percent_fails_the_geometric_accuracy_test()
    {
        // The Excel checks the horizontal error one-sided (-10 % passes); the suite uses the absolute error.
        var node = JsonNode.Parse(PracticeHarness.Case(Folder, "us-ge-01").GetRawText())!;
        node["tables"]!["transducers.eval.horizM"]![0] = 3.6;           // target 4.0 cm: -10 %
        node.AsObject().Remove("skip");
        node["expected"] = JsonNode.Parse("""{ "geometric": { "status": "Fail" } }""");
        var run = PracticeHarness.Evaluate(Folder, JsonDocument.Parse(node.ToJsonString()).RootElement);
        Assert.Empty(PracticeHarness.Compare(run));
    }

    private static PracticeHarness.Run Modified(string caseId, Action<JsonNode> change)
    {
        var node = JsonNode.Parse(PracticeHarness.Case(Folder, caseId).GetRawText())!;
        node.AsObject().Remove("skip");
        change(node);
        return PracticeHarness.Evaluate(Folder, JsonDocument.Parse(node.ToJsonString()).RootElement);
    }

    [Fact]
    public void A_distance_error_of_exactly_5_percent_passes_and_a_larger_one_fails()
    {
        // (4.2 - 4) / 4 * 100 is 5.000000000000004 in floating point: the limit check works on the rounded error.
        static void Exact(JsonNode n)
        {
            var t = n["tables"]!;
            foreach (var key in new[] { "horizM", "vertM" })
            {
                var target = t[$"transducers.eval.{key[..^1]}T"]!.AsArray();
                var measured = t[$"transducers.eval.{key}"]!.AsArray();
                for (var i = 0; i < 4; i++) measured[i] = target[i]!.GetValue<double>();
            }
        }
        var pass = Modified("us-ge-01", n => { Exact(n); n["tables"]!["transducers.eval.horizM"]![0] = 4.2; n["tables"]!["transducers.eval.horizT"]![0] = 4; });
        Assert.Equal(TestStatus.Pass, pass.Results["geometric"].Evaluation.Status);
        Assert.Equal(5.0, pass.Results["geometric"].CompareValue!.Value, 6);
        var fail = Modified("us-ge-01", n => { Exact(n); n["tables"]!["transducers.eval.horizM"]![0] = 4.21; n["tables"]!["transducers.eval.horizT"]![0] = 4; });
        Assert.Equal(TestStatus.Fail, fail.Results["geometric"].Evaluation.Status);
        Assert.Equal(5.25, fail.Results["geometric"].CompareValue!.Value, 6);
    }

    [Fact]
    public void A_transducer_marked_Fail_for_its_mechanical_inspection_fails_the_transducer_evaluation()
    {
        var run = Modified("us-ge-01", n => n["tables"]!["transducers.eval.mech"]![2] = "Fail");
        Assert.Equal(TestStatus.Fail, run.Results["transducerEval"].Evaluation.Status);
        Assert.Equal(1.0, run.Results["transducerEval"].CompareValue!.Value, 6);
        Assert.Equal(TestStatus.Pass, run.Results["mechanical"].Evaluation.Status);
    }

    [Fact]
    public void A_system_component_marked_Fail_fails_the_mechanical_inspection()
    {
        var run = Modified("us-ge-01", n => n["tables"]!["inspection.items.answer"]![3] = "Fail");
        Assert.Equal(TestStatus.Fail, run.Results["mechanical"].Evaluation.Status);
        Assert.Equal(TestStatus.Pass, run.Results["transducerEval"].Evaluation.Status);
    }

    [Fact]
    public void A_failing_luminance_or_uniformity_fails_the_image_display_test()
    {
        Assert.Equal(TestStatus.Fail, Modified("us-ge-01", n => { n["tables"]!["monitor.steps.lum"]![9] = 80.0; n["tables"]!["monitor.steps.lum"]![10] = 80.0; }).Results["monitor"].Evaluation.Status);     // max luminance < 90
        Assert.Equal(TestStatus.Fail, Modified("us-ge-01", n => n["tables"]!["monitor.uniformity.lum"]![4] = 90.0).Results["monitor"].Evaluation.Status); // deviation > 30 %
        Assert.Equal(TestStatus.Fail, Modified("us-ge-01", n => n["tables"]!["monitor.visual.answer"]![2] = "Fail").Results["monitor"].Evaluation.Status);
    }

    [Fact]
    public void An_untouched_session_is_not_a_Pass()
    {
        // No answer defaults to Pass: with nothing entered every judged test is Incomplete.
        using var doc = JsonDocument.Parse("""{ "case": "empty", "suite": "ultrasound.olympus-suite.json", "make": "GE", "model": "LOGIQ E9", "tables": {}, "expected": {} }""");
        var run = PracticeHarness.Evaluate(Folder, doc.RootElement);
        foreach (var (id, result) in run.Results)
            Assert.True(result.Evaluation.Status != TestStatus.Pass && result.Evaluation.Status != TestStatus.Fail,
                $"{id} is {result.Evaluation.Status} on an empty session");
    }

    private static (List<string> Pages, string Text) Render(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var (_, pages) = PracticeHarness.Render(Folder, Template, Modalities.Ultrasound, run);
        return (pages, string.Join("\n", pages));
    }

    private static void AssertFrame(List<string> pages)
    {
        Assert.Contains("Ultrasound", pages[0]);                         // cover on its own page
        Assert.Contains("Physics", pages[0]);
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);     // the Credentials sheet is the last page
    }

    private static readonly string[] Headings =
    [
        "Transducer Inventory and Summary", "Ultrasound System Mechanical Inspection", "Transducer Evaluation",
        "Geometric Accuracy", "Resolution & Contrast", "Image Display", "Luminance Uniformity",
    ];

    [Fact]
    public void A_four_transducer_system_renders_every_section_and_row()
    {
        var (pages, text) = Render("us-ge-01");
        AssertFrame(pages);
        foreach (var heading in Headings) Assert.Contains(heading, text);
        foreach (var model in new[] { "9L-D", "M5S-D", "C1-5", "ML6-15-D" }) Assert.Contains(model, text);
        Assert.Contains("Image Display Performance (Monitor)", text);   // the summary row
        Assert.DoesNotMatch(new Regex(@"\bE3\d\d\b"), text);            // no formula error code in a report
        // The summary page: the ACR statement and the unit's USAP number, not the generic regulatory statement.
        Assert.Contains("Ultrasound Accreditation Program Testing Instructions", Regex.Replace(pages[1], @"\s+", " "));
        Assert.DoesNotContain("American Association of Physicists in Medicine", pages[1]);
        Assert.Contains("USAP No.", pages[1]);
        Assert.Contains("0000", pages[1]);
        // The per-transducer result columns of the geometric accuracy and the resolution and contrast tables, and the inspection Comments.
        Assert.Contains("Within Limit", text);
        Assert.Contains("All Targets Observed", Regex.Replace(text, @"\s+", " "));
        Assert.Contains("Comments", text);
        // Image Display is one page: the table, the chart, the luminance cells and the uniformity table.
        var display = pages.Single(p => p.Contains("Lmax"));
        Assert.Contains("LUMINANCE RESPONSE CURVE", display.ToUpperInvariant());
        foreach (var part in new[] { "Image Display", "Max. Luminance", "Min. Luminance", "Luminance Uniformity", "Lmax", "Lmin", "% Deviation", "Visual Assessment" })
            Assert.Contains(part, display);
    }

    [Fact]
    public void A_two_transducer_system_prints_only_the_transducers_tested()
    {
        var (pages, text) = Render("us-philips-01");
        AssertFrame(pages);
        foreach (var heading in Headings) Assert.Contains(heading, text);
        Assert.Contains("eL18-4", text);
        Assert.DoesNotContain("ML6-15-D", text);
        Assert.DoesNotContain("mC12-3", text);
    }

    [Fact]
    public void Each_transducer_tested_prints_its_own_block_and_the_others_print_nothing()
    {
        var (_, text) = Render("us-philips-01");
        Assert.Contains("TRANSDUCER 1", text.ToUpperInvariant());
        Assert.Contains("TRANSDUCER 2", text.ToUpperInvariant());
        Assert.DoesNotMatch(new Regex(@"TRANSDUCER (3|1[0-2])\b"), text.ToUpperInvariant());
    }
}

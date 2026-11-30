using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;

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
}

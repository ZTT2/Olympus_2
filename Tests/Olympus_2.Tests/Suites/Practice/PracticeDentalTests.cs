using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's dental suites and report templates (<c>PracticeSuites/dental</c>, built from the Dexcowin V2, KaVo V1 and
/// MidmarkProgeny V1 Excel templates): the three suites validate, each template matches its suite, every golden case reproduces
/// the Excel's numbers and pass/fail, and the reports render the sections the unit's capabilities leave in.
/// </summary>
public class PracticeDentalTests
{
    private const string Folder = "dental";

    public static TheoryData<string> CaseIds() => PracticeHarness.CaseIds(Folder);

    [Theory]
    [InlineData("dental-intraoral.olympus-suite.json", Modalities.DentalIntraoral)]
    [InlineData("dental-panoramic.olympus-suite.json", Modalities.DentalPanoramic)]
    [InlineData("dental-cbct.olympus-suite.json", Modalities.DentalCBCT)]
    public void The_suite_reads_and_has_no_validation_error(string suite, string modality)
    {
        Assert.Equal(8, PracticeHarness.ReadSuite(Folder, suite).Tests.Count);
        var errors = PracticeHarness.ValidationErrors(Folder, suite, modality);
        Assert.True(errors == "", errors);
    }

    [Theory]
    [InlineData("dental-intraoral.olympus-template.json", "dental-intraoral.olympus-suite.json", Modalities.DentalIntraoral)]
    [InlineData("dental-panoramic.olympus-template.json", "dental-panoramic.olympus-suite.json", Modalities.DentalPanoramic)]
    [InlineData("dental-cbct.olympus-template.json", "dental-cbct.olympus-suite.json", Modalities.DentalCBCT)]
    public void The_template_reads_and_has_no_problem_against_its_suite(string template, string suite, string modality) =>
        Assert.Equal("", PracticeHarness.TemplateProblems(Folder, template, suite, modality));

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_completed_report_gives_the_Excel_results(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, $"{caseId} {run.Case.GetProperty("make")} {run.Case.GetProperty("model")}:\n" + string.Join("\n", problems));
    }

    private static JsonElement Edited(string caseId, Action<JsonNode> edit, string expected)
    {
        var node = JsonNode.Parse(PracticeHarness.Case(Folder, caseId).GetRawText())!;
        edit(node);
        node.AsObject().Remove("skip");
        node["expected"] = JsonNode.Parse(expected);
        return JsonDocument.Parse(node.ToJsonString()).RootElement;
    }

    [Fact]
    public void A_negative_timer_error_over_10_percent_fails_the_timer_accuracy_test()
    {
        // The Excel checks the timer error one-sided (ABS of a comparison): -15 % passes; the suite uses the absolute error.
        var c = Edited("dental-kavo-sample", n => n["tables"]!["technique.time.m1"]![0] = 85.0, """{ "timerAccuracy": { "status": "Fail" } }""");
        Assert.Empty(PracticeHarness.Compare(PracticeHarness.Evaluate(Folder, c)));
    }

    [Fact]
    public void A_negative_kVp_error_over_5_percent_fails_the_kVp_accuracy_test()
    {
        var c = Edited("dental-kavo-sample", n => n["tables"]!["technique.kvp.m1"]![2] = 55.0, """{ "kvpAccuracy": { "status": "Fail" } }""");
        Assert.Empty(PracticeHarness.Compare(PracticeHarness.Evaluate(Folder, c)));
    }

    [Fact]
    public void An_HVL_below_the_minimum_for_the_kVp_fails()
    {
        var c = Edited("dental-dex-2025", n => n["tables"]!["technique.hvl.hvl"]![0] = 1.7, """{ "hvl": { "status": "Fail" } }""");   // 70 kV needs 1.8 mm Al
        Assert.Empty(PracticeHarness.Compare(PracticeHarness.Evaluate(Folder, c)));
    }

    [Fact]
    public void A_unit_with_no_selectable_mAs_leaves_linearity_not_applicable()
    {
        var c = Edited("dental-kavo-sample", n => n["unit"]!["selectableMas"] = "No", """{ "linearity": { "status": "N/A" } }""");
        Assert.Empty(PracticeHarness.Compare(PracticeHarness.Evaluate(Folder, c)));
    }

    private static (List<string> Pages, string Text) Render(string caseId, string template, string modality)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var (_, pages) = PracticeHarness.Render(Folder, template, modality, run);
        return (pages, string.Join("\n", pages));
    }

    private static void AssertFrame(List<string> pages)
    {
        Assert.Contains("Dental", pages[0]);                             // cover on its own page
        Assert.Contains("Physics", pages[0]);
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);     // the Credentials sheet is the last page
    }

    [Fact]
    public void A_unit_with_every_capability_renders_every_section()
    {
        var (pages, text) = Render("dental-kavo-sample", "dental-intraoral.olympus-template.json", Modalities.DentalIntraoral);
        AssertFrame(pages);
        Assert.Contains("kVp Accuracy and Reproducibility", text);
        Assert.Contains("Timer Accuracy and Reproducibility", text);
        Assert.Contains("Half-Value Layer (Beam Quality)", text);
        Assert.Contains("Exposure Linearity", text);
        Assert.Contains("Exposure Reproducibility", text);
    }

    [Fact]
    public void A_unit_with_no_selectable_time_prints_the_timer_reproducibility_section_only()
    {
        var (pages, text) = Render("dental-nomad-2026", "dental-intraoral.olympus-template.json", Modalities.DentalIntraoral);
        AssertFrame(pages);
        Assert.Contains("Timer Reproducibility", text);
        Assert.DoesNotContain("Timer Accuracy and Reproducibility", text);
        Assert.Contains("Exposure Linearity", text);
    }

    [Theory]
    [InlineData("dental-shared-pano-from-kavo-sample", "dental-panoramic.olympus-template.json", Modalities.DentalPanoramic)]
    [InlineData("dental-shared-cbct-from-midmark-sample", "dental-cbct.olympus-template.json", Modalities.DentalCBCT)]
    public void The_panoramic_and_CBCT_reports_render_the_shared_sections(string caseId, string template, string modality)
    {
        var (pages, text) = Render(caseId, template, modality);
        AssertFrame(pages);
        Assert.Contains("kVp Accuracy and Reproducibility", text);
        Assert.Contains("Half-Value Layer (Beam Quality)", text);
    }
}

using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's dental suites and report templates (<c>PracticeSuites/dental</c>): intraoral (Dexcowin V2, KaVo V1 and
/// MidmarkProgeny V1 Excel templates), panoramic (the Panorex annual survey form) and CBCT (the Carestream CS 8100 3D and iCAT FLX
/// workbooks). The three suites validate, each template matches its suite, every golden case reproduces the source's numbers and
/// pass/fail (with synthetic failing cases), and the reports render the sections the unit's capabilities leave in.
/// </summary>
public class PracticeDentalTests
{
    private const string Folder = "dental";

    public static TheoryData<string> CaseIds() => PracticeHarness.CaseIds(Folder);

    [Theory]
    [InlineData("dental-intraoral.olympus-suite.json", Modalities.DentalIntraoral, 8)]
    [InlineData("dental-panoramic.olympus-suite.json", Modalities.DentalPanoramic, 10)]
    [InlineData("dental-cbct.olympus-suite.json", Modalities.DentalCBCT, 20)]
    public void The_suite_reads_and_has_no_validation_error(string suite, string modality, int tests)
    {
        Assert.Equal(tests, PracticeHarness.ReadSuite(Folder, suite).Tests.Count);
        var errors = PracticeHarness.ValidationErrors(Folder, suite, modality);
        Assert.True(errors == "", errors);
    }

    [Theory]
    [InlineData("dental-intraoral.olympus-template.json", "dental-intraoral.olympus-suite.json", Modalities.DentalIntraoral, "Any", "Any")]
    [InlineData("dental-intraoral.olympus-template.json", "dental-intraoral.olympus-suite.json", Modalities.DentalIntraoral, "Dexcowin", "Cocoon DX-7017")]
    [InlineData("dental-intraoral.olympus-template.json", "dental-intraoral.olympus-suite.json", Modalities.DentalIntraoral, "Progeny", "Preva Mobile")]
    [InlineData("dental-panoramic.olympus-template.json", "dental-panoramic.olympus-suite.json", Modalities.DentalPanoramic, "Any", "Any")]
    [InlineData("dental-cbct.olympus-template.json", "dental-cbct.olympus-suite.json", Modalities.DentalCBCT, "Any", "Any")]
    [InlineData("dental-cbct.olympus-template.json", "dental-cbct.olympus-suite.json", Modalities.DentalCBCT, "Carestream", "CS 8100 3D")]
    [InlineData("dental-cbct.olympus-template.json", "dental-cbct.olympus-suite.json", Modalities.DentalCBCT, "iCAT", "FLX")]
    public void The_template_reads_and_has_no_problem_against_its_suite(string template, string suite, string modality, string make, string model) =>
        Assert.Equal("", PracticeHarness.TemplateProblems(Folder, template, suite, modality, make, model));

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
    public void A_negative_kVp_error_over_the_templates_limit_fails_the_kVp_accuracy_test()
    {
        var c = Edited("dental-kavo-sample", n => n["tables"]!["technique.kvp.m1"]![2] = 52.0, """{ "kvpAccuracy": { "status": "Fail" } }""");   // -13 %: the KaVo template's printed limit is 10 %
        Assert.Empty(PracticeHarness.Compare(PracticeHarness.Evaluate(Folder, c)));
    }

    [Fact]
    public void An_HVL_below_the_minimum_for_the_kVp_fails()
    {
        var c = Edited("dental-dex-2025", n => n["tables"]!["technique.hvl.hvl"]![0] = 1.4, """{ "hvl": { "status": "Fail" } }""");   // 70 kV needs 1.5 mm Al in the dental column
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

    [Fact]
    public void The_panoramic_report_prints_the_generator_beam_quality_and_dose_sections()
    {
        var (pages, text) = Render("dental-pano-syn-pass", "dental-panoramic.olympus-template.json", Modalities.DentalPanoramic);
        AssertFrame(pages);
        foreach (var heading in new[] { "kVp Accuracy and Reproducibility", "Timer Accuracy and Reproducibility", "Half-Value Layer", "Exposure Reproducibility", "Patient Dose" })
            Assert.Contains(heading, text);
        Assert.Contains("Pass Criteria", text);
        Assert.DoesNotMatch(@"\bE3\d\d\b", text);
    }

    [Fact]
    public void The_panoramic_report_prints_the_state_checklist_and_the_exposure_values()
    {
        var (pages, text) = Render("dental-pano-alaska-2024", "dental-panoramic.olympus-template.json", Modalities.DentalPanoramic);
        AssertFrame(pages);
        Assert.Contains("Dental Unit Evaluation", text);
        Assert.Contains("dead-man", text);
        Assert.Contains("Above 70 kVp", text);
        Assert.Contains("Exposure Values", text);
        Assert.Contains("Standard Panoramic", text);
        Assert.Contains("13.8", text);
        Assert.DoesNotMatch(@"\bE3\d\d\b", text);
    }

    [Fact]
    public void The_CBCT_report_prints_the_carestream_sections_and_not_the_iCAT_ones()
    {
        var (pages, text) = Render("dental-cbct-cs8100-2020", "dental-cbct.olympus-template.json", Modalities.DentalCBCT);
        AssertFrame(pages);
        foreach (var heading in new[] { "kVp Accuracy and Reproducibility", "Half-Value Layer (Beam Quality)", "Dose at the Receptor", "CT Dose (CTDIw)", "Image Quality Testing",
                     "Acquisition Display", "X-Ray Beam Collimation" })
            Assert.Contains(heading, text);
        Assert.DoesNotContain("CT Number", text.Replace("CT Number Accuracy", "").Replace("CT Number Uniformity", ""));
        Assert.DoesNotMatch(@"\bE3\d\d\b", text);
    }

    [Fact]
    public void The_iCAT_report_prints_its_image_quality_sections_and_leaves_out_the_carestream_ones()
    {
        var (pages, text) = Render("dental-cbct-icat-flx-2019", "dental-cbct.olympus-template.json", Modalities.DentalCBCT);
        AssertFrame(pages);
        Assert.Contains("Outside Reference", text);
        Assert.Contains("Variance from Center", text);
        Assert.DoesNotContain("Dose at the Receptor", text);
        Assert.DoesNotContain("Contrast Value", text);
        Assert.DoesNotMatch(@"\bE3\d\d\b", text);
    }

    [Fact]
    public void An_intraoral_report_prints_no_error_code_and_has_the_excels_columns()
    {
        var (_, text) = Render("dental-kavo-sample", "dental-intraoral.olympus-template.json", Modalities.DentalIntraoral);
        Assert.DoesNotMatch(@"\bE3\d\d\b", text);
        Assert.Contains("Pass Criteria", text);   // the HVL table
        Assert.Contains("COV", text);
        Assert.Contains("Allowable", text);
    }

    [Fact]
    public void The_panoramic_and_CBCT_suites_are_not_the_intraoral_generator_form()
    {
        // The old placeholder suites were the eight intraoral tests under another modality name.
        // The panoramic suite has the generator tests but not the intraoral linearity, and its HVL minimum is the other-systems column.
        var pano = PracticeHarness.ReadSuite(Folder, "dental-panoramic.olympus-suite.json");
        Assert.DoesNotContain(pano.Tests, t => t.Id == "linearity");
        Assert.Contains("other x-ray systems", pano.Tests.Single(t => t.Id == "hvl").Criteria);
        Assert.DoesNotContain(PracticeHarness.ReadSuite(Folder, "dental-cbct.olympus-suite.json").Tests, t => t.Id == "linearity");
        Assert.Contains(PracticeHarness.ReadSuite(Folder, "dental-cbct.olympus-suite.json").Tests, t => t.Id == "ctdiw");
    }
}

using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's stereotactic biopsy suite and report template (<c>PracticeSuites/stereo</c>, built from the Hologic Affirm Upright V10,
/// Affirm Prone Biopsy V1 and GE Serena V3 Excel templates) against completed reports: the suite validates, the template matches it,
/// every golden case reproduces the Excel's results (except the faults the case's <c>skip</c> names), the Prone and GE layers change
/// what they should, and the reports render.
/// </summary>
public class PracticeStereoTests
{
    private const string Folder = "stereo";
    private const string Suite = "stereo.olympus-suite.json";
    private const string Template = "stereo.olympus-template.json";

    public static TheoryData<string> CaseIds() => PracticeHarness.CaseIds(Folder);

    [Fact]
    public void The_suite_reads_and_has_no_validation_error()
    {
        Assert.Equal(71, PracticeHarness.ReadSuite(Folder, Suite).Tests.Count);
        var errors = PracticeHarness.ValidationErrors(Folder, Suite, Modalities.MammoStereotactic);
        Assert.True(errors == "", errors);
    }

    [Fact]
    public void The_template_reads_and_has_no_problem_against_its_suite()
    {
        var problems = PracticeHarness.TemplateProblems(Folder, Template, Suite, Modalities.MammoStereotactic);
        Assert.True(problems == "", problems);
    }

    [Fact]
    public void The_Prone_layer_gives_the_prone_table_its_own_stations_and_the_GE_layer_swaps_the_tests()
    {
        var definition = PracticeHarness.ReadSuite(Folder, Suite);
        var upright = SuiteResolver.Resolve(definition, "Hologic", "Affirm");
        var prone = SuiteResolver.Resolve(definition, "Hologic", "Affirm Prone Biopsy System");
        var ge = SuiteResolver.Resolve(definition, "GE HealthCare", "Pristina Serena");
        Assert.Equal(7, upright.Pages.Single(p => p.Id == "kvp").Tables.Single().Rows.Labels!.Count);
        Assert.Equal(6, prone.Pages.Single(p => p.Id == "kvp").Tables.Single().Rows.Labels!.Count);
        Assert.NotNull(upright.Find("aecContact"));
        Assert.Null(upright.Find("geSnr"));                                // the Hologic layer drops the GE tests and their pages
        Assert.DoesNotContain(upright.Pages, p => p.Id == "geFlat");
        Assert.NotNull(SuiteResolver.Resolve(definition, "Any", "Any").Find("geSnr")!.Test.When);   // the base keeps them, gated to the GE make
        Assert.Null(ge.Find("aecContact"));                                // and the Hologic-only ones for GE
        Assert.NotNull(ge.Find("geSnr"));
        Assert.DoesNotContain(ge.Pages, p => p.Id == "aec");               // a page follows its test
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_completed_report_gives_the_Excel_results(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, $"{caseId} {run.Case.GetProperty("make")} {run.Case.GetProperty("model")}:\n" + string.Join("\n", problems));
    }

    private static (List<string> Pages, string Text) Render(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var (_, pages) = PracticeHarness.Render(Folder, Template, Modalities.MammoStereotactic, run);
        return (pages, string.Join("\n", pages));
    }

    private static void AssertFrame(List<string> pages)
    {
        Assert.Contains("Biopsy", pages[0]);         // cover on its own page
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);     // the Credentials sheet is the last page
    }

    [Fact]
    public void An_upright_unit_with_tomosynthesis_and_CEDM_renders_every_Hologic_section()
    {
        var (pages, text) = Render("stx-upright-01");
        AssertFrame(pages);
        foreach (var heading in new[] { "Stereotactic Equipment Evaluation", "Mammographic Unit Assembly Evaluation", "Collimation Assessment", "System Limiting Spatial Resolution",
                     "kVp Accuracy and Reproducibility", "Beam Quality Assessment - HVL Measurement", "Automatic Exposure Control (AEC) Function Performance",
                     "Digital Receptor Uniformity", "Flat Field Conventional Mode", "Tomosynthesis Option", "Contrast Enhanced Digital Mammography (CEDM) Option",
                     "Phantom Image Quality Evaluation", "Artifact Evaluation", "Localization Accuracy" })
            Assert.Contains(heading, text);
        Assert.DoesNotContain("AOP and SNR Check", text);                // GE sections stay out
        Assert.DoesNotContain("Flat Field and Detector Calibration Update", text);
        Assert.Matches(@"Hardcopy Output Quality Test\s+N/A", text);     // no DICOM printer: the hardcopy QC task is Not performed
    }

    [Fact]
    public void A_prone_unit_without_CEDM_leaves_the_CEDM_page_out()
    {
        var (pages, text) = Render("stx-prone-01");
        AssertFrame(pages);
        Assert.Contains("Automatic Exposure Control (AEC) Function Performance", text);
        Assert.Contains("Tomosynthesis Option", text);
        Assert.DoesNotContain("Contrast Enhanced Digital Mammography (CEDM) Option", text);
        Assert.Matches(@"Total Average Glandular Dose \(CEDM\)\s+N/A", text);
    }

    [Fact]
    public void A_GE_Serena_renders_its_own_sections_and_leaves_the_Hologic_ones_out()
    {
        var (pages, text) = Render("stx-ge-01");
        AssertFrame(pages);
        foreach (var heading in new[] { "Flat Field and Detector Calibration Update", "AOP and SNR Check", "Needle Holder Accuracy and Gantry Alert Check", "Localization Accuracy",
                     "Digital Receptor Uniformity", "System Limiting Spatial Resolution", "Phantom Image Quality Evaluation" })
            Assert.Contains(heading, text);
        Assert.DoesNotContain("Automatic Exposure Control (AEC) Function Performance", text);
        Assert.DoesNotContain("Contrast Enhanced Digital Mammography (CEDM) Option", text);
    }

    [Fact]
    public void The_summary_fits_on_one_page_as_the_Excel_does()
    {
        var c = PracticeHarness.Case(Folder, "stx-upright-01");
        var (_, pages) = PracticeHarness.Render(Folder, "stereo.olympus-template.json", Modalities.MammoStereotactic, PracticeHarness.Evaluate(Folder, c));
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("Stereotactic Equipment Evaluation", pages[2]);   // the body starts on the page after the summary
    }
}

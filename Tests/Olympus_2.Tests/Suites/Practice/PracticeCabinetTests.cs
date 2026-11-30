using Olympus_2.Data;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's cabinet x-ray suite and report template (<c>PracticeSuites/cabinet</c>, built from the Radiographic Cabinet V6,
/// Cabinet Brevera V1 and Baggage Scanner V1 Excel templates). No completed cabinet reports exist, so the golden cases are the
/// templates' own sample data (plus synthetic failing cases): the suite validates, the template matches it for every kind of
/// cabinet, every case matches, and the reports render what each kind of cabinet shows.
/// </summary>
public class PracticeCabinetTests
{
    private const string Folder = "cabinet";
    private const string Suite = "xray-cabinet.olympus-suite.json";
    private const string Template = "xray-cabinet.olympus-template.json";

    public static TheoryData<string> CaseIds() => PracticeHarness.CaseIds(Folder);

    [Fact]
    public void The_suite_reads_and_has_no_validation_error()
    {
        Assert.Equal(9, PracticeHarness.ReadSuite(Folder, Suite).Tests.Count);
        var errors = PracticeHarness.ValidationErrors(Folder, Suite, Modalities.XRayCabinet);
        Assert.True(errors == "", errors);
    }

    [Theory]
    [InlineData("Any", "Any")]
    [InlineData("Smiths Heimann", "HS7555i")]
    [InlineData("Faxitron", "BioVision")]
    [InlineData("Hologic", "Brevera")]
    public void The_template_reads_and_has_no_problem_against_its_suite(string make, string model) =>
        Assert.Equal("", PracticeHarness.TemplateProblems(Folder, Template, Suite, Modalities.XRayCabinet, make, model));

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_report_gives_the_expected_results(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, $"{caseId} {run.Case.GetProperty("make")} {run.Case.GetProperty("model")}:\n" + string.Join("\n", problems));
    }

    [Fact]
    public void A_baggage_scanner_has_no_conditioning_phantom_or_uniformity_test_in_its_suite()
    {
        // The Excel's baggage summary has three rows (cleaning, lights, survey), so the other tests are dropped, not listed as N/A.
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, "cab-04"));
        foreach (var id in new[] { "conditioning", "phantomMeanDiff", "phantomSnrDiff", "phantomSnr", "uniformity" })
            Assert.DoesNotContain(run.Suite.TestList, t => t.Id == id);
        Assert.Contains(run.Suite.TestList, t => t.Id == "survey");
    }

    [Fact]
    public void A_Brevera_keeps_the_imaging_tests_as_not_applicable_and_adds_the_gain_calibration()
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, "cab-03"));
        Assert.Contains(run.Suite.TestList, t => t.Id == "gainCalibration");
        Assert.True(run.Results["conditioning"].NotApplicable);
    }

    private static (List<string> Pages, string Text) Render(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var (_, pages) = PracticeHarness.Render(Folder, Template, Modalities.XRayCabinet, run);
        return (pages, string.Join("\n", pages));
    }

    private static void AssertFrame(List<string> pages)
    {
        Assert.Contains("Radiographic", pages[0]);                       // cover on its own page
        Assert.Contains("Physics", pages[0]);
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);     // the Credentials sheet is the last page
    }

    [Fact]
    public void A_specimen_cabinet_renders_every_section()
    {
        var (pages, text) = Render("cab-01");
        AssertFrame(pages);
        foreach (var heading in new[] { "System Cleaning", "System Maintenance", "Indicator Light Testing", "X-Ray Tube Conditioning",
                     "ACR Wax Phantom Evaluation", "Field-of-View Uniformity Evaluation", "Radiation Survey" })
            Assert.Contains(heading, text);
        Assert.DoesNotContain("Gain calibration", text.Replace("Gain Calibration Procedure", ""), StringComparison.OrdinalIgnoreCase);   // the Brevera's section (the survey settings text names the procedure)
        Assert.Contains("manufacturer's technical manual", text);       // the statement does not name the BioVision manual for every unit
        Assert.DoesNotContain("BioVision Technical Manual", text);
        Assert.DoesNotMatch(@"\bE3\d\d\b", text);                        // no error code prints in a sample report
    }

    [Fact]
    public void A_Brevera_drops_the_conditioning_and_phantom_sections_and_adds_the_gain_calibration()
    {
        var (pages, text) = Render("cab-03");
        AssertFrame(pages);
        foreach (var heading in new[] { "System Cleaning", "System Maintenance", "Indicator Light Testing", "Gain Calibration", "Radiation Survey" })
            Assert.Contains(heading, text);
        Assert.DoesNotContain("Image Averaging", text);                  // the conditioning table
        Assert.DoesNotContain("ACR Wax Phantom Evaluation", text);
        Assert.DoesNotContain("Artifacts Observed?", text);              // the uniformity table
    }

    [Fact]
    public void A_baggage_scanner_prints_only_the_cleaning_lights_and_survey()
    {
        var (pages, text) = Render("cab-04");
        AssertFrame(pages);
        foreach (var heading in new[] { "System Cleaning", "System Maintenance", "Indicator Light Testing", "Radiation Survey" })
            Assert.Contains(heading, text);
        Assert.Contains("Background", text);
        Assert.DoesNotContain("Image Averaging", text);
        Assert.DoesNotContain("ACR Wax Phantom Evaluation", text);
        Assert.DoesNotContain("Gain Calibration", text);
        Assert.DoesNotContain("Standby", text);                          // only Power, X-Ray On and Stop, as the baggage Excel
    }
}

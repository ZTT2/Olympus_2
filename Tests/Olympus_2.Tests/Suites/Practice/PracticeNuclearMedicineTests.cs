using Olympus_2.Data;

namespace Olympus_2.Tests.Suites.Practice;

public class PracticeNuclearMedicineTests
{
    private const string Folder = "nm";
    private const string GammaSuite = "nm-gamma-camera.olympus-suite.json";

    [Fact]
    public void The_gamma_camera_suite_validates_with_no_error()
    {
        var errors = PracticeHarness.ValidationErrors(Folder, GammaSuite, Modalities.NMGammaCamera);
        Assert.True(errors.Length == 0, errors);
    }

    [Fact]
    public void The_gamma_camera_template_reads_and_has_no_problem_against_the_suite()
    {
        var problems = PracticeHarness.TemplateProblems(Folder, "nm-gamma-camera.olympus-template.json", GammaSuite, Modalities.NMGammaCamera);
        Assert.True(problems.Length == 0, problems);
    }

    public static TheoryData<string> CaseIds => PracticeHarness.CaseIds(Folder);

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_completed_report_replays_to_the_excel_results(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void The_pet_suite_validates_with_no_error()
    {
        var errors = PracticeHarness.ValidationErrors(Folder, "nm-pet.olympus-suite.json", Modalities.NMPET);
        Assert.True(errors.Length == 0, errors);
    }

    [Fact]
    public void The_pet_template_reads_and_has_no_problem_against_the_suite()
    {
        var problems = PracticeHarness.TemplateProblems(Folder, "nm-pet.olympus-template.json", "nm-pet.olympus-suite.json", Modalities.NMPET);
        Assert.True(problems.Length == 0, problems);
    }

    [Fact]
    public void A_gamma_camera_report_renders_the_sections_its_tests_give()
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, "nm-gc-01"));
        var (_, pages) = PracticeHarness.Render(Folder, "nm-gamma-camera.olympus-template.json", Modalities.NMGammaCamera, run);
        var text = string.Join("\n", pages);

        Assert.Contains("Gamma Camera", pages[0]);
        Assert.Contains("Physics", pages[0]);
        Assert.Contains("Evaluation", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "Intrinsic Uniformity & Artifact Evaluation", "System Uniformity & Artifact Evaluation", "Intrinsic Spatial Resolution",
                     "Extrinsic Spatial Resolution", "Sensitivity", "Energy Resolution", "Count Rate Performance", "Video Display",
                     "System Performance for SPECT Systems", "System Interlocks", "Dose Calibrator & Counting Systems", "Technologist QC Evaluation",
                     "Annual Performance Test Descriptions" })
            Assert.Contains(heading, text);
        Assert.DoesNotContain("(CZT)", text);        // cardiac CZT pages are for those models only
        Assert.DoesNotContain("(MBI)", text);
        Assert.DoesNotContain("(D-SPECT)", text);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
    }

    [Fact]
    public void A_pet_report_renders_the_sections_its_tests_give()
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, "nm-pet-01"));
        var (_, pages) = PracticeHarness.Render(Folder, "nm-pet.olympus-template.json", Modalities.NMPET, run);
        var text = string.Join("\n", pages);

        Assert.Contains("PET Physics", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "Spatial Resolution", "Image Quality Phantom", "Accuracy of SUV Measurement", "Processing Monitor", "Camera Interlocks & Safety Evaluation" })
            Assert.Contains(heading, text);
        Assert.DoesNotContain("Accuracy of CT Number", string.Join("\n", pages.Skip(2)));    // not performed on this report: only the summary lists it
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
    }
}

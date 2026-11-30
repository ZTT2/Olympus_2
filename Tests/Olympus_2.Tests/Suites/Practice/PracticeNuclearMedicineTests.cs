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
        Assert.DoesNotContain("Spectrum, rising edge", text);      // the 16-point spectrum is for Siemens and Philips cameras only
        Assert.DoesNotContain("Copper Plates", text);              // this report has no copper series: its test is not performed
        Assert.DoesNotContain("Video Display - Right", text);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
    }

    private static (string[] pages, string body) RenderGamma(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var (_, pages) = PracticeHarness.Render(Folder, "nm-gamma-camera.olympus-template.json", Modalities.NMGammaCamera, run);
        return (pages.ToArray(), string.Join("\n", pages.Skip(2)));
    }

    [Fact]
    public void A_siemens_report_prints_the_energy_spectrum_and_only_the_sections_it_performed()
    {
        var (pages, body) = RenderGamma("nm-gc-09");
        Assert.Contains("Gamma Camera", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "Intrinsic Uniformity & Artifact Evaluation", "System Uniformity & Artifact Evaluation", "Energy Resolution",
                     "Spectrum, rising edge", "Spectrum, falling edge", "Count Rate Performance", "Annual Performance Test Descriptions" })
            Assert.Contains(heading, body);
        // the summary page lists every test, so the hidden sections are told by what only their tables carry
        foreach (var hidden in new[] { "SMPTE Steps", "Reconstruction Techniques", "Checklist Item", "Well Counter", "Test Frequency", "Copper Plates", "Extrinsic Spatial Resolution",
                     "Head Alignment Verification" })
            Assert.DoesNotContain(hidden, body);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
    }

    [Fact]
    public void A_2025_ge_report_prints_the_copper_series_and_the_air_sensitivity_and_no_interlocks()
    {
        var (pages, body) = RenderGamma("nm-gc-03");
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "Copper Plates", "Count Rate vs. Copper Attenuation".ToUpperInvariant(), "10 cm in Air", "Video Display", "System Performance for SPECT Systems",
                     "Technologist QC Evaluation" })
            Assert.Contains(heading, body, StringComparison.OrdinalIgnoreCase);
        foreach (var hidden in new[] { "System Interlocks", "Spectrum, rising edge", "Video Display - Right" })
            Assert.DoesNotContain(hidden, body);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
    }

    [Fact]
    public void A_cardiac_czt_report_prints_the_module_pages_and_none_of_the_planar_ones()
    {
        var (pages, body) = RenderGamma("nm-gc-06");
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "System Uniformity & Artifact Evaluation", "Energy Resolution", "Count Rate Performance", "Sensitivity", "System Performance for SPECT Systems",
                     "System Interlocks", "Technologist QC Evaluation" })
            Assert.Contains(heading, body);
        foreach (var hidden in new[] { "Intrinsic Uniformity & Artifact Evaluation", "Intrinsic Spatial Resolution", "Extrinsic Spatial Resolution", "Head Alignment Verification",
                     "Spectrum, rising edge", "Copper Plates" })
            Assert.DoesNotContain(hidden, body);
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

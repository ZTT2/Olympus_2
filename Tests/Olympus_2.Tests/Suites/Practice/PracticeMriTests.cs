using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's MRI suite and report template (<c>PracticeSuites/mri</c>), built from the Siemens V4, GE V3 and Siemens 0.55T V1 templates:
/// the suite validates, the template has no problem against it, completed reports replay to the Excel's results (except the faults named in
/// the README) and a rendered report has the sections the unit's tests give.
/// </summary>
public class PracticeMriTests
{
    private const string Folder = "mri";
    private const string SuiteFile = "mri.olympus-suite.json";
    private const string TemplateFile = "mri.olympus-template.json";

    public static TheoryData<string> CaseIds => PracticeHarness.CaseIds(Folder);

    [Fact]
    public void The_suite_validates_with_no_error()
    {
        var errors = PracticeHarness.ValidationErrors(Folder, SuiteFile, Modalities.MRI);
        Assert.True(errors.Length == 0, errors);
    }

    [Fact]
    public void The_template_reads_and_has_no_problem_against_the_suite()
    {
        var problems = PracticeHarness.TemplateProblems(Folder, TemplateFile, SuiteFile, Modalities.MRI);
        Assert.True(problems.Length == 0, problems);
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_completed_report_replays_to_the_excel_results(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Theory]
    [InlineData("mri-03", true)]   // Siemens Sola 1.5 T: extra volume and surface coils, no vendor QA list
    [InlineData("mri-05", false)]  // Siemens Sola 1.5 T 2026: vendor coil QA list, no surface coils
    public void A_completed_report_renders_the_sections_its_tests_give(string caseId, bool surfaceCoils)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var (_, pages) = PracticeHarness.Render(Folder, TemplateFile, Modalities.MRI, run);
        var text = string.Join("\n", pages);

        Assert.Contains("MRI Physics", pages[0]);
        Assert.Contains("Evaluation", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "Review of MRI Protocols", "Setup and Table Position Accuracy", "Center Frequency and Transmitter Gain or Attenuation",
                     "Geometric Accuracy Measurements", "High Contrast Spatial Resolution", "Low Contrast Detectability", "Artifact Evaluation",
                     "Visual Checklist", "Magnetic Field Homogeneity", "Slice Position Accuracy", "Slice Thickness Accuracy", "Technologist QC Evaluation",
                     "ACR Volume Coil Checks", "Video Display", "Annual Performance Test Descriptions" })
            Assert.Contains(heading, text);
        Assert.Equal(surfaceCoils, text.Contains("Surface Coils"));
        Assert.DoesNotContain("LV Shim", text);                    // GE only
        Assert.DoesNotContain("Phantom Shim Check", text);          // this unit uses the spectral peak method
        Assert.DoesNotContain("MR Safety Program", text);           // a separate audit
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Matches(new Regex(@"Siemens MAGNETOM"), pages[0]);
    }
}

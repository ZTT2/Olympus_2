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
        var (_, pages) = PracticeHarness.Render(Folder, TemplateFile, Modalities.MRI, run, instruments: []);
        var text = string.Join("\n", pages);

        Assert.Contains("MRI Physics", pages[0]);
        Assert.Contains("Evaluation", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        // The summary page carries the ACR statement and the unit panel fields of the Excel summary (and no x-ray meter).
        var summary = Regex.Replace(pages[1], @"\s+", " ");
        Assert.Contains("American College of Radiology (ACR) MRI Accreditation Program Testing Instructions", summary);
        Assert.DoesNotContain("applicable state and federal", summary);
        Assert.Contains("MRAP No.", pages[1]);
        Assert.Contains("0000-00", pages[1]);
        Assert.Contains("Phantom Serial No.", pages[1]);
        Assert.Contains("1.5 T", pages[1]);
        Assert.Contains("MRI Safety Program Assessment", pages[1]);
        Assert.DoesNotContain("Unfors", text);
        foreach (var heading in new[] { "Review of MRI Protocols", "Setup and Table Position Accuracy", "Center Frequency and Transmitter Gain or Attenuation",
                     "Geometric Accuracy Measurements", "High Contrast Spatial Resolution", "Low Contrast Detectability", "Artifact Evaluation",
                     "Visual Checklist", "Magnetic Field Homogeneity", "Slice Position Accuracy", "Slice Thickness Accuracy", "Technologist QC Evaluation",
                     "ACR Volume Coil Checks", "Video Display", "Luminance Uniformity", "MR Safety Program Assessment Checklist", "ACR Criteria for Compliance",
                     "Annual Performance Test Descriptions" })
            Assert.Contains(heading, text);
        Assert.Equal(surfaceCoils, text.Contains("Surface Coils"));
        Assert.DoesNotContain("LV Shim", text);                    // GE only
        Assert.DoesNotContain("(Phantom Shim Check)", text);        // this unit uses the spectral peak method
        Assert.DoesNotMatch(new Regex(@"\bE3\d\d\b"), text);       // no error code in a sample report
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Matches(new Regex(@"Siemens MAGNETOM"), pages[0]);
    }

    [Theory]
    [InlineData("mri-06", "LV Shim", "Phantom Shim Check")]   // GE: the LV shim test replaces the spectral peak method
    [InlineData("mri-07", "Phantom Shim Check", "LV Shim")]   // Siemens 3 T with the Phantom Shim Check
    public void The_homogeneity_section_follows_the_make_and_the_shim_check(string caseId, string shown, string hidden)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var (_, pages) = PracticeHarness.Render(Folder, TemplateFile, Modalities.MRI, run, instruments: []);
        var text = string.Join("\n", pages);
        Assert.Contains(shown, text);
        Assert.DoesNotContain(hidden, text);
        Assert.DoesNotContain("Spectral Peak Method", text);
        Assert.DoesNotMatch(new Regex(@"\bE3\d\d\b"), text);
    }

    [Fact]
    public void An_untouched_session_is_not_a_pass()
    {
        // No readings and no answers: a checklist, choice or reading test must be Incomplete (or Not performed), never Pass.
        using var doc = System.Text.Json.JsonDocument.Parse(
            """{ "case": "blank", "suite": "mri.olympus-suite.json", "make": "Siemens", "model": "MAGNETOM Sola", "unit": { "fieldStrength": 1.5, "phantomShimCheck": "No" }, "expected": {} }""");
        var run = PracticeHarness.Evaluate(Folder, doc.RootElement.Clone());
        var passing = run.Results.Where(r => r.Value.Evaluation.Status == TestStatus.Pass).Select(r => r.Key).ToList();
        Assert.True(passing.Count == 0, "Pass without any entry: " + string.Join(", ", passing));
    }

    [Fact]
    public void Only_the_acr_head_coil_rows_judge_uniformity_and_ghosting()
    {
        // mri-03: the TxRx Knee coil has a PIU of 56 % and the Excel types Pass; the other volume coils are recorded only.
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, "mri-03"));
        Assert.Equal(TestStatus.Pass, run.Results["piu"].Evaluation.Status);
        Assert.True(run.Results["piu"].StoredValue > 90);
    }
}

using Olympus_2.Data;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's mammography review workstation monitor suite and report templates (<c>PracticeSuites/monitors</c>, built from the
/// Monitors ACR, Barco, Barco Oversight, DBI, Eizo and JVC Excel templates): the suite validates, the templates match it, every
/// golden case reproduces the Excel's pass/fail, and the reports render.
/// </summary>
public class PracticeMonitorTests
{
    private const string Folder = "monitors";
    private const string Suite = "mammography-monitor.olympus-suite.json";
    private const string Template = "mammography-monitor.olympus-template.json";
    private const string Oversight = "mammography-monitor-oversight.olympus-template.json";

    public static TheoryData<string> CaseIds() => PracticeHarness.CaseIds(Folder);

    [Fact]
    public void The_suite_reads_and_has_no_validation_error()
    {
        Assert.Equal(17, PracticeHarness.ReadSuite(Folder, Suite).Tests.Count);
        var errors = PracticeHarness.ValidationErrors(Folder, Suite, Modalities.MammoMonitor);
        Assert.True(errors == "", errors);
    }

    [Theory]
    [InlineData(Template)]
    [InlineData(Oversight)]
    public void The_templates_read_and_have_no_problem_against_the_suite(string template) =>
        Assert.Equal("", PracticeHarness.TemplateProblems(Folder, template, Suite, Modalities.MammoMonitor));

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_completed_report_gives_the_Excel_results(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, $"{caseId} {run.Case.GetProperty("make")} {run.Case.GetProperty("model")}:\n" + string.Join("\n", problems));
    }

    private static (List<string> Pages, string Text) Render(string caseId, string template = Template)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var (_, pages) = PracticeHarness.Render(Folder, template, Modalities.MammoMonitor, run);
        return (pages, string.Join("\n", pages));
    }

    private static void AssertFrame(List<string> pages, string title = "Monitor")
    {
        // No error code (E3xx) may print in a sample report.
        Assert.DoesNotMatch(@"\bE3\d\d\b", string.Join("\n", pages));
        Assert.Contains(title, pages[0]);                                // cover on its own page
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);     // the Credentials sheet is the last page
    }

    /// <summary>An untouched session has no answers: nothing may pass or fail (the Excel templates pre-fill Pass; the suite does not).</summary>
    [Theory]
    [InlineData("untouched-barco-v9")]
    [InlineData("untouched-dbi-v4")]
    [InlineData("untouched-eizo-v1")]
    [InlineData("untouched-jvc-v1")]
    [InlineData("untouched-acr-v1")]
    public void An_untouched_session_passes_nothing(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var decided = run.Results.Values.Where(r => !(r.NotApplicable || r.MarkedNotPerformed) && r.Evaluation.Status is "Pass" or "Fail").Select(r => r.TestId).ToList();
        Assert.True(decided.Count == 0, $"{caseId} decided without any entry: {string.Join(", ", decided)}");
        Assert.Contains(run.Results.Values, r => r.Evaluation.Status == "Incomplete");
    }

    [Fact]
    public void A_Barco_report_renders_the_Barco_sections_and_hides_the_others()
    {
        var (pages, text) = Render("barco-v5-2025");
        AssertFrame(pages);
        foreach (var heading in new[] { "Display Screen Cleanliness", "Viewing Conditions Check and Setting", "Compliance Test", "Image Quality (Visual Test)",
                     "TG18 Pattern Assessment", "Visual Check of Temporal Response", "Luminance Check" })
            Assert.Contains(heading, text);
        foreach (var hidden in new[] { "DICOM GSDF Calibration and Conformance Test", "Luminance & Grayscale Calibration", "SMPTE Pattern Assessment", "Radiologist Workstation (RW) Monitor QC" })
            Assert.DoesNotContain(hidden, text);
    }

    [Fact]
    public void An_Oversight_report_leaves_out_the_photometer_sections_and_carries_the_Oversight_title()
    {
        var (pages, text) = Render("oversight-v6-2025", Oversight);
        AssertFrame(pages);
        Assert.Contains("Oversight", pages[0]);
        Assert.Contains("Compliance Test", text);
        Assert.DoesNotContain("Visual Check of Temporal Response*", text);
        Assert.DoesNotContain("Luminance Check**", text);
    }

    [Fact]
    public void A_Double_Black_Imaging_ACR_report_renders_the_DBI_pages_and_the_ACR_form()
    {
        var (pages, text) = Render("acr-dbi-2024");
        AssertFrame(pages);
        foreach (var heading in new[] { "Uniformity Test", "Visual Acceptance Check", "Radiologist Workstation (RW) Monitor QC" })
            Assert.Contains(heading, text);
        Assert.DoesNotContain("DICOM GSDF Calibration and Conformance Test", text);   // the white level test was not performed: no calibration table
        Assert.DoesNotContain("Compliance Test", text);
        Assert.DoesNotContain("Display Screen Cleanliness", text);
    }

    [Fact]
    public void A_Double_Black_Imaging_report_prints_the_calibration_table_when_the_white_level_was_measured()
    {
        var (pages, text) = Render("dbi-synth-pass");
        AssertFrame(pages);
        foreach (var heading in new[] { "DICOM GSDF Calibration and Conformance Test", "Uniformity Test", "Visual Acceptance Check" }) Assert.Contains(heading, text);
        Assert.DoesNotContain("Radiologist Workstation (RW) Monitor QC", text);
    }

    [Fact]
    public void An_Eizo_and_a_JVC_report_render_their_own_pages()
    {
        var (pages, text) = Render("eizo-synth-pass");
        AssertFrame(pages);
        foreach (var heading in new[] { "Luminance & Grayscale Calibration", "SMPTE Pattern Assessment", "Image Quality Check" }) Assert.Contains(heading, text);
        Assert.DoesNotContain("Compliance Test", text);
        (pages, text) = Render("jvc-synth-pass");
        AssertFrame(pages);
        foreach (var heading in new[] { "Calibration", "SMPTE Pattern Assessment", "Image Quality Check" }) Assert.Contains(heading, text);
        Assert.DoesNotContain("Radiologist Workstation (RW) Monitor QC", text);
    }

    [Theory]
    [InlineData("barco-v9-2026", false)]
    [InlineData("acr-dbi-2024", false)]
    [InlineData("acr-synth-two-monitors-pass", true)]
    public void The_Monitor_2_column_prints_only_on_a_two_monitor_workstation(string caseId, bool twoMonitors)
    {
        var (_, text) = Render(caseId);
        Assert.Equal(twoMonitors, text.Contains("Monitor 2", StringComparison.Ordinal));
    }
}

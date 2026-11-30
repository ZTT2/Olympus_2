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
        Assert.Contains(title, pages[0]);                                // cover on its own page
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);     // the Credentials sheet is the last page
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
        foreach (var heading in new[] { "DICOM GSDF Calibration and Conformance Test", "Uniformity Test", "Visual Acceptance Check", "Radiologist Workstation (RW) Monitor QC" })
            Assert.Contains(heading, text);
        Assert.DoesNotContain("Compliance Test", text);
        Assert.DoesNotContain("Display Screen Cleanliness", text);
    }

    [Fact]
    public void An_Eizo_and_a_JVC_report_render_their_own_pages()
    {
        var (pages, text) = Render("eizo-template-2025");
        AssertFrame(pages);
        foreach (var heading in new[] { "Luminance & Grayscale Calibration", "SMPTE Pattern Assessment", "Image Quality Check" }) Assert.Contains(heading, text);
        Assert.DoesNotContain("Compliance Test", text);
        (pages, text) = Render("jvc-template-2024");
        AssertFrame(pages);
        foreach (var heading in new[] { "Calibration", "SMPTE Pattern Assessment", "Image Quality Check" }) Assert.Contains(heading, text);
        Assert.DoesNotContain("Radiologist Workstation (RW) Monitor QC", text);
    }
}

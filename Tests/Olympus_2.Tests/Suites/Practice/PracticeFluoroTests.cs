using Olympus_2.Data;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's fluoroscopy suites and report templates (<c>PracticeSuites/fluoro</c>, built from the Fluoroscopic V11, O-Arm V3
/// and Mini C-Arm V6 Excel templates) against completed 2026 reports: the suites validate, the templates match their suites, every
/// golden case reproduces the Excel's pass/fail (except the faults the case's <c>skip</c> names), and the reports render.
/// </summary>
public class PracticeFluoroTests
{
    private const string Folder = "fluoro";

    public static TheoryData<string> CaseIds() => PracticeHarness.CaseIds(Folder);

    [Theory]
    [InlineData("fluoro-room.olympus-suite.json", "Fluoroscopy (Room)", 13)]
    [InlineData("fluoro-c-arm.olympus-suite.json", "Fluoroscopy (C-Arm)", 13)]
    [InlineData("fluoro-cath-lab.olympus-suite.json", "Fluoroscopy (Cath Lab)", 13)]
    [InlineData("fluoro-mini-c-arm.olympus-suite.json", "Fluoroscopy (Mini C-Arm)", 9)]
    public void The_suite_reads_and_has_no_validation_error(string file, string modality, int tests)
    {
        Assert.Equal(tests, PracticeHarness.ReadSuite(Folder, file).Tests.Count);
        Assert.Equal("", PracticeHarness.ValidationErrors(Folder, file, modality));
    }

    [Theory]
    [InlineData("fluoro-room.olympus-template.json", "fluoro-room.olympus-suite.json", "Fluoroscopy (Room)")]
    [InlineData("fluoro-c-arm.olympus-template.json", "fluoro-c-arm.olympus-suite.json", "Fluoroscopy (C-Arm)")]
    [InlineData("fluoro-cath-lab.olympus-template.json", "fluoro-cath-lab.olympus-suite.json", "Fluoroscopy (Cath Lab)")]
    [InlineData("fluoro-mini-c-arm.olympus-template.json", "fluoro-mini-c-arm.olympus-suite.json", "Fluoroscopy (Mini C-Arm)")]
    public void The_template_reads_and_has_no_problem_against_its_suite(string template, string suite, string modality) =>
        Assert.Equal("", PracticeHarness.TemplateProblems(Folder, template, suite, modality));

    [Fact]
    public void The_Medtronic_layer_adds_the_artifact_evaluation_to_the_C_arm_suite()
    {
        var definition = PracticeHarness.ReadSuite(Folder, "fluoro-c-arm.olympus-suite.json");
        var other = Olympus_2.Models.Testing.Suites.SuiteResolver.Resolve(definition, "GE", "OEC Elite");
        var oArm = Olympus_2.Models.Testing.Suites.SuiteResolver.Resolve(definition, "Medtronic", "O-Arm O2");
        Assert.Null(other.Find("artifactEval"));
        Assert.NotNull(oArm.Find("artifactEval"));
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_completed_report_gives_the_Excel_results(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, $"{caseId} {run.Case.GetProperty("make")} {run.Case.GetProperty("model")}:\n" + string.Join("\n", problems));
    }

    private static (List<string> Pages, string Text) Render(string caseId, string template, string modality)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var (_, pages) = PracticeHarness.Render(Folder, template, modality, run);
        return (pages, string.Join("\n", pages));
    }

    private static void AssertFrame(List<string> pages)
    {
        Assert.Contains("X-Ray Physics", pages[0]);                      // cover on its own page
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);     // the Credentials sheet is the last page
    }

    [Fact]
    public void A_C_arm_with_a_high_level_control_and_cine_renders_every_section()
    {
        var (pages, text) = Render("fl-carm-01", "fluoro-c-arm.olympus-template.json", Modalities.FluoroCArm);
        AssertFrame(pages);
        foreach (var heading in new[] { "General Fluoroscopic Requirements Checklist", "Physical and Mechanical Checklist", "kVp Accuracy",
                     "Half-Value Layer (Beam Quality)", "Entrance Skin Exposure (ESE)", "Estimated Time to Notification Values",
                     "Maximum Exposure Rate", "High Contrast Resolution", "Low Contrast Resolution" })
            Assert.Contains(heading, text);
        Assert.Contains("Maximum Exposure Rate (Boost/HLC)", text);      // the summary row of a unit with HLC
        Assert.DoesNotContain("Image Quality - 3D", text);               // no 3D on a plain C-arm
    }

    [Fact]
    public void A_unit_without_a_high_level_control_leaves_the_HLC_rows_out()
    {
        var (pages, text) = Render("fl-cath-01", "fluoro-cath-lab.olympus-template.json", Modalities.FluoroCathLab);
        AssertFrame(pages);
        Assert.Matches(@"Maximum Exposure Rate \(Boost/HLC\)\s+Not", text);   // Not performed: no high-level control
        Assert.DoesNotContain("Image Quality - 3D", text);
    }

    [Fact]
    public void The_mini_C_arm_renders_without_HLC_and_3D_sections()
    {
        var (pages, text) = Render("fl-mini-01", "fluoro-mini-c-arm.olympus-template.json", Modalities.FluoroMiniCArm);
        AssertFrame(pages);
        Assert.Contains("Entrance Skin Exposure (ESE)", text);
        Assert.DoesNotContain("Boost/HLC", text);
        Assert.DoesNotContain("Image Quality - 3D", text);
    }
}

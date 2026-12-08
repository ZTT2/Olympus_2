using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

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
    [InlineData("fluoro-room.olympus-suite.json", "Fluoroscopy (Room)", 11)]
    [InlineData("fluoro-c-arm.olympus-suite.json", "Fluoroscopy (C-Arm)", 26)]
    [InlineData("fluoro-cath-lab.olympus-suite.json", "Fluoroscopy (Cath Lab)", 11)]
    [InlineData("fluoro-mini-c-arm.olympus-suite.json", "Fluoroscopy (Mini C-Arm)", 10)]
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

    private static Dictionary<string, UnitAttributeValue> Unit(string make, bool cbct)
    {
        var u = new Dictionary<string, UnitAttributeValue>
        {
            ["make"] = new("Make", FormulaValue.Of(make)),
            ["brand"] = new("Brand", FormulaValue.Of(MakeNames.Brand(make))),
            ["cbct"] = new("3D", FormulaValue.Of(cbct)),
        };
        return u;
    }

    [Fact]
    public void The_Medtronic_layer_adds_the_artifact_evaluation_to_the_C_arm_suite()
    {
        var definition = PracticeHarness.ReadSuite(Folder, "fluoro-c-arm.olympus-suite.json");
        var other = SuiteResolver.Resolve(definition, "GE", "OEC Elite");
        var oArm = SuiteResolver.Resolve(definition, "Medtronic", "O-Arm O2");
        Assert.Null(other.Find("artifactEval"));
        Assert.NotNull(oArm.Find("artifactEval"));
    }

    [Fact]
    public void The_3D_tests_are_only_in_the_C_arm_suite_and_only_for_units_with_cone_beam_CT()
    {
        foreach (var file in new[] { "fluoro-room.olympus-suite.json", "fluoro-cath-lab.olympus-suite.json", "fluoro-mini-c-arm.olympus-suite.json" })
        {
            var suite = PracticeHarness.ReadSuite(Folder, file);
            Assert.DoesNotContain(suite.Tests, t => t.Id.EndsWith("3d", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(suite.Pages, p => p.Id.StartsWith("iq3d", StringComparison.Ordinal) || p.Id.StartsWith("rad", StringComparison.Ordinal));
        }
        var carm = PracticeHarness.ReadSuite(Folder, "fluoro-c-arm.olympus-suite.json");
        var with3d = SuiteResolver.Resolve(carm, "Philips", "Zenition 70", Unit("Philips", true));
        var without3d = SuiteResolver.Resolve(carm, "Philips", "Zenition 70", Unit("Philips", false));
        Assert.NotNull(with3d.Find("hcIq3d"));
        Assert.Null(without3d.Find("hcIq3d"));
        Assert.DoesNotContain(without3d.Pages, p => p.Id == "iq3dHigh");
    }

    [Fact]
    public void The_radiographic_mode_tests_are_only_for_Medtronic_units()
    {
        var carm = PracticeHarness.ReadSuite(Folder, "fluoro-c-arm.olympus-suite.json");
        var ge = SuiteResolver.Resolve(carm, "GE HealthCare", "OEC Elite", Unit("GE HealthCare", false));
        var medtronic = SuiteResolver.Resolve(carm, "Medtronic", "O-arm O2", Unit("Medtronic", false));
        Assert.Null(ge.Find("radKvpAccuracy"));
        Assert.NotNull(medtronic.Find("radKvpAccuracy"));
        Assert.Contains(medtronic.Pages, p => p.Id == "radEse");
    }

    [Fact]
    public void An_untouched_session_passes_nothing()
    {
        // No checklist answer or reading is entered: no test may come out Pass (an untouched checklist is Incomplete, not Pass).
        using var doc = System.Text.Json.JsonDocument.Parse("{\"case\":\"empty\",\"suite\":\"fluoro-c-arm.olympus-suite.json\",\"make\":\"GE\",\"model\":\"OEC Elite\","
            + "\"unit\":{\"hlc\":\"Yes\",\"rateDisplay\":\"Yes\"},\"tables\":{},\"expected\":{}}");
        var run = PracticeHarness.Evaluate(Folder, doc.RootElement.Clone());
        foreach (var id in new[] { "generalChecklist", "physicalChecklist", "kvpAccuracy", "hvl", "hcIq", "lcIq" })
            Assert.NotEqual(TestStatus.Pass, run.Results[id].Evaluation.Status);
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
        Assert.Contains("Fluoroscopic Physics", pages[0]);                      // cover on its own page
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);     // the Credentials sheet is the last page
        Assert.DoesNotMatch(@"\bE3\d\d\b", string.Join("\n", pages));    // no formula error code in a sample report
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
        Assert.DoesNotContain("Radiographic Mode", text);                // the O-arm's radiographic mode is Medtronic only
        Assert.Contains("30 cm from II", text);                          // the ESE setup values print (IRP default)
        Assert.Contains("Continuous", text);
    }

    [Fact]
    public void A_unit_with_no_dose_rate_display_still_prints_the_measured_rates_and_notification_times()
    {
        var (pages, text) = Render("fl-carm-03", "fluoro-c-arm.olympus-template.json", Modalities.FluoroCArm);
        AssertFrame(pages);
        Assert.Matches(@"Entrance Skin Exposure\s+N/A", text);            // the summary: the display accuracy is not performed
        Assert.Contains("Entrance Skin Exposure (ESE)", text);
        Assert.Contains("Estimated Time to Notification Values", text);
        Assert.Contains("14.11", text);                                   // the measured HLC/Boost rate
        Assert.DoesNotContain("% Error", text.Split("Estimated Time to Notification")[0].Split("Entrance Skin Exposure (ESE)")[^1]);
    }

    [Fact]
    public void A_Medtronic_O_arm_with_3D_prints_the_3D_and_radiographic_mode_sections()
    {
        var (pages, text) = Render("fl-oarm-02", "fluoro-c-arm.olympus-template.json", Modalities.FluoroCArm);
        AssertFrame(pages);
        foreach (var heading in new[] { "Image Quality - 3D", "Radiographic Mode: kVp Accuracy and Reproducibility", "Radiographic Mode: Timer Accuracy and Reproducibility",
                     "Radiographic Mode: Half-Value Layer (Beam Quality)", "Radiographic Mode: Exposure Linearity", "Radiographic Mode: Table AEC Reproducibility and Balance",
                     "Radiographic Mode: Entrance Skin Exposure (ESE)" })
            Assert.Contains(heading, text);
        Assert.Contains("Radiographic: kVp Accuracy", text);              // the summary rows
        Assert.Contains("Artifact Evaluation - 3D", text);
    }

    [Fact]
    public void A_unit_without_a_high_level_control_leaves_the_HLC_rows_out()
    {
        var (pages, text) = Render("fl-cath-01", "fluoro-cath-lab.olympus-template.json", Modalities.FluoroCathLab);
        AssertFrame(pages);
        Assert.Matches(@"Maximum Exposure Rate \(Boost/HLC\)\s+N/A", text);   // Not performed: no high-level control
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

    [Fact]
    public void The_kVp_ESE_and_image_quality_tables_print_their_pass_criteria_and_the_kVp_table_its_tube_current()
    {
        var (_, text) = Render("fl-carm-01", "fluoro-c-arm.olympus-template.json", Modalities.FluoroCArm);
        var flat = Regex.Replace(text, @"\s+", " ");
        Assert.Contains("Pass Criteria", flat);
        foreach (var criterion in new[] { "± 5 %", "± 35 %", "≥ 24 mesh", "≤ 3.1 mm" }) Assert.Contains(criterion, flat);
        var body = flat[flat.IndexOf("General Fluoroscopic Requirements Checklist", StringComparison.Ordinal)..];   // after the summary page
        var kvp = body.Split("kVp Accuracy")[1].Split("kVp vs.")[0];      // the kVp accuracy table, before the output table
        Assert.Contains("mA", kvp);
    }

    [Fact]
    public void The_O_arm_radiographic_mode_tables_print_a_pass_or_fail_per_row()
    {
        var (_, text) = Render("fl-oarm-02", "fluoro-c-arm.olympus-template.json", Modalities.FluoroCArm);
        var flat = Regex.Replace(text, @"\s+", " ");
        var radiographic = flat[flat.IndexOf("Radiographic Mode: kVp Accuracy", StringComparison.Ordinal)..];
        Assert.True(Regex.Matches(radiographic, "Pass / Fail").Count >= 5, radiographic[..Math.Min(400, radiographic.Length)]);
    }

    [Fact]
    public void The_notification_values_print_as_gauges_with_the_minutes_to_each_value()
    {
        var (_, text) = Render("fl-carm-01", "fluoro-c-arm.olympus-template.json", Modalities.FluoroCArm);
        var flat = Regex.Replace(text, @"\s+", " ");
        var notify = flat[flat.IndexOf("Estimated Time to Notification Values", StringComparison.Ordinal)..];
        foreach (var gy in new[] { "2 Gy:", "5 Gy:", "15 Gy:" }) Assert.Contains(gy, notify);
        Assert.Contains(" min", notify);
    }
}

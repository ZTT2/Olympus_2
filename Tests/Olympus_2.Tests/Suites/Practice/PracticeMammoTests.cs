using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's mammography suites and report templates (<c>PracticeSuites/mammo</c>): the suites validate, the report templates have
/// no problem against their suites, completed 2026 reports (Hologic Selenia Dimensions, Hologic Affirm upright and prone) give the
/// Excel's numbers and pass/fail except for the template faults the README lists, and a completed report renders
/// the sections its unit has.
/// </summary>
public class PracticeMammoTests
{
    private const string Folder = "mammo";

    [Theory]
    [InlineData("mammo-room.olympus-suite.json", "Mammography (Room)", 40)]
    public void The_suite_reads_and_has_no_validation_error(string file, string modality, int tests)
    {
        var definition = PracticeHarness.ReadSuite(Folder, file);
        var errors = PracticeHarness.ValidationErrors(Folder, file, modality);
        Assert.True(errors.Length == 0, errors);
        if (tests > 0) Assert.Equal(tests, definition.Tests.Count);
    }

    [Theory]
    [InlineData("mammography.olympus-template.json", "mammo-room.olympus-suite.json", "Mammography (Room)", "Any", "Any")]
    [InlineData("mammography-siemens.olympus-template.json", "mammo-room.olympus-suite.json", "Mammography (Room)", "Siemens", "MAMMOMAT Revelation")]
    [InlineData("mammography-ge.olympus-template.json", "mammo-room.olympus-suite.json", "Mammography (Room)", "GE", "Senographe Pristina")]
    [InlineData("mammography-ge.olympus-template.json", "mammo-room.olympus-suite.json", "Mammography (Room)", "GE", "SenoClaire")]
    public void The_template_reads_and_has_no_problem_against_its_suite(string template, string suite, string modality, string make, string model)
    {
        var problems = PracticeHarness.TemplateProblems(Folder, template, suite, modality, make, model);
        Assert.True(problems.Length == 0, problems);
    }

    public static TheoryData<string> CaseIds() => PracticeHarness.CaseIds(Folder);

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_completed_report_gives_the_excels_numbers_and_pass_fail(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Theory]
    [InlineData("mam-01", "mammography.olympus-template.json", "Mammography (Room)")]
    [InlineData("mam-02", "mammography.olympus-template.json", "Mammography (Room)")]
    [InlineData("mam-sie-01", "mammography-siemens.olympus-template.json", "Mammography (Room)")]
    [InlineData("mam-ge-01", "mammography-ge.olympus-template.json", "Mammography (Room)")]
    public void A_completed_report_renders_the_sections_its_unit_has(string caseId, string template, string modality)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var (_, pages) = PracticeHarness.Render(Folder, template, modality, run, "MG-01");
        var text = string.Join("\n", pages);
        var c = run.Case;

        Assert.Contains("Mammography", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        var make = c.GetProperty("make").GetString();
        if (make != "GE")
        {
            Assert.Contains("Collimation Assessment", text);
            Assert.Contains("Artifact Evaluation", text);
            Assert.Contains("kVp Accuracy and Reproducibility", text);
        }
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
        Assert.Contains("Olympic Health Physics, INC", pages[0]);
        Assert.Contains($"{c.GetProperty("make").GetString()} {c.GetProperty("model").GetString()}", pages[0]);
        Assert.Contains("200 Medical Center Way, Springfield, IL 62701", pages[0]);
        var dbt = c.GetProperty("unit").TryGetProperty("dbt", out var d) && d.GetString() == "Yes";
        var cedm = c.GetProperty("unit").TryGetProperty("cedm", out var e) && e.GetString() == "Yes";
        var mag = c.GetProperty("unit").TryGetProperty("magMode", out var m) && m.GetString() == "Yes";
        // The macro switches hide the CEDM and magnification sections of the Hologic report (the Siemens and GE reports have none).
        if (make == "Hologic")
        {
            Assert.Equal(cedm, text.Contains("Contrast Enhanced Digital Mammography (CEDM) Option"));
            Assert.Equal(mag, text.Contains("Magnification Imaging, Small Focal Spot without Grid"));
            Assert.Equal(dbt, text.Contains("Tomosynthesis Imaging, Large Focal Spot with Grid"));
            Assert.Equal(dbt, text.Contains("Tomosynthesis Option"));
            Assert.Equal(dbt, text.Contains("Combo Mode (Conventional and Tomosynthesis)"));
        }
        Assert.Equal(make == "Siemens", text.Contains("Siemens Mean Glandular Dose"));
        Assert.Equal(make == "GE", text.Contains("GE Collimation and Compression Paddle"));
    }
}

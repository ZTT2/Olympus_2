using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Reporting;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's CT suite and report template (<c>PracticeSuites/ct</c>, built from the Siemens, GE, Canon, Philips and Fuji CT
/// Excel templates) against completed reports: the Excel's own numbers and pass/fail, except the template faults in the README.
/// </summary>
public class PracticeCtTests
{
    private const string Folder = "ct", Suite = "ct.olympus-suite.json", Template = "ct.olympus-template.json", Modality = "CT";

    [Fact]
    public void The_suite_reads_and_has_no_validation_error()
    {
        var errors = PracticeHarness.ValidationErrors(Folder, Suite, Modality);
        Assert.True(errors.Length == 0, errors);
        Assert.Equal(29, PracticeHarness.ReadSuite(Folder, Suite).Tests.Count);   // 26 + the three spectral CT tests (B4.01)
    }

    // The makes as the built-in CT reference models spell them (ReferenceModels/built-in-models.json) and the short brand names.
    [Theory]
    [InlineData("Siemens", "SOMATOM go.Top", "Quality Reference mAs")]
    [InlineData("Siemens Healthineers", "SOMATOM Definition AS", "Quality Reference mAs")]
    [InlineData("GE", "Revolution Maxima", "Noise Index")]
    [InlineData("GE HealthCare", "Revolution", "Noise Index")]
    [InlineData("GE Medical Systems", "LightSpeed VCT", "Noise Index")]
    [InlineData("Canon", "Aquilion Prime SP", "SURE Exposure Control")]
    [InlineData("Canon Medical Systems", "Aquilion Serve SP", "SURE Exposure Control")]
    [InlineData("Toshiba", "Aquilion ONE", "SURE Exposure Control")]
    [InlineData("Philips", "Big Bore", "Noise Index")]
    [InlineData("Fujifilm", "Scenaria View", "IntelliEC Target SD")]
    public void Every_vendor_layer_resolves_for_the_makes_the_catalogue_uses(string make, string model, string refLabel)
    {
        var resolved = SuiteResolver.Resolve(PracticeHarness.ReadSuite(Folder, Suite), make, model, new Dictionary<string, UnitAttributeValue>());
        Assert.True(resolved.Problems.Count == 0, string.Join("\n", resolved.Problems.Select(p => $"{p.Code} {p.TestId}: {p.Message}")));
        if (!MakeNames.SameBrand(make, "Siemens")) Assert.NotEqual("base", resolved.Scope);
        var column = resolved.Pages.Single(p => p.Id == "protocols").Tables.Single(t => t.Id == "recon").Columns.Single(c => c.Id == "ref1");
        Assert.Equal(refLabel, column.Label);
    }

    public static TheoryData<string> CaseIds() => PracticeHarness.CaseIds("ct");

    [Fact]
    public void The_template_reads_and_has_no_problem_against_its_suite()
    {
        var problems = PracticeHarness.TemplateProblems(Folder, Template, Suite, Modality);
        Assert.True(problems.Length == 0, problems);
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void The_suite_gives_the_Excels_results(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>Calculated table cells (CTDIw, CTDIvol, difference, DLP, SSDE, effective dose, percent of limit) against the Excel's cached numbers.</summary>
    [Theory]
    [MemberData(nameof(CaseIds))]
    public void The_calculated_dosimetry_cells_match_the_Excel(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        if (!run.Case.TryGetProperty("calc", out var calc)) return;
        var problems = new List<string>();
        // Only the cells a test reads are worked out by the suite run; ask for every cell the fixture lists.
        var asked = calc.EnumerateObject().Select((p, i) => new SuiteTest { Id = $"cell{i}", Name = p.Name, Formula = "{data." + p.Name + "}" }).ToList();
        PageEvaluator.Evaluate(run.Pages!, asked, run.Suite.Constants, run.Unit);
        foreach (var p in calc.EnumerateObject())
        {
            var parts = p.Name.Split('.');
            var table = run.Pages![parts[0]].Tables[parts[1]];
            var row = 0;
            foreach (var v in p.Value.EnumerateArray())
            {
                row++;
                if (v.ValueKind != System.Text.Json.JsonValueKind.Number) continue;
                var cell = table.Cell(parts[2], row);
                var actual = cell.Value is { } fv && fv.IsNumber ? fv.Number : (double?)null;
                if (actual is null) problems.Add($"{p.Name} row {row}: no value ({cell.Error?.Code} {cell.Error?.Message})");
                else if (Math.Abs(actual.Value - v.GetDouble()) > 0.006 + 1e-4 * Math.Abs(v.GetDouble()))
                    problems.Add($"{p.Name} row {row}: {actual:G6} vs Excel {v.GetDouble():G6}");
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Theory]
    [InlineData("ct-05")]  // Siemens SOMATOM Definition AS, all tests
    [InlineData("ct-08")]  // Canon: helical dosimetry
    [InlineData("ct-11")]  // GE Revolution (older layout)
    [InlineData("ct-13")]  // synthetic: every limit failed
    public void A_completed_report_renders_every_section(string caseId)
    {
        var (_, pages) = Render(caseId);
        var text = string.Join("\n", pages);
        Assert.Contains("CT Physics", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("CT Accreditation Program Testing Instructions", Regex.Replace(pages[1], @"\s+", " "));
        foreach (var heading in new[] { "ACR Data Sheet", "CT Protocols", "Image Thickness", "CT Number Uniformity", "Low Contrast Performance",
                     "CT Number Accuracy", "Radiation Beam Width", "Head Dosimetry", "Body Dosimetry", "Technologist QC Evaluation", "Video Display",
                     "Regulatory Compliance Assessment", "Radiation Shielding Verification", "Radiation Dose Benchmarking",
                     "Displayed Radiation Dosimetry Benchmarking", "Annual Performance Test Descriptions" })
            Assert.Contains(heading, text);
        Assert.DoesNotMatch(new Regex(@"\bE3\d\d\b"), text);   // no error code in a sample report
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
        if (caseId == "ct-13") Assert.Contains("Fail", text);
    }

    private static (byte[] Pdf, List<string> Pages) Render(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        // The fixture cannot hold checklist answers: the sample has every item Pass (N/A for the laser checks).
        return PracticeHarness.Render(Folder, Template, Modality, run, "CT-01", null, session =>
        {
            foreach (var result in session.Results)
            {
                var test = run.Suite.TestList.Single(t => t.Id == result.TestId);
                if (!test.IsChecklist) continue;
                var laser = test.Id is "qcWetLaser" or "qcDryLaser";
                result.Method = TestMethods.Checklist;
                result.Status = laser ? TestStatus.NotPerformed : TestStatus.Pass;
                foreach (var item in test.Inputs) result.Inputs[item.Id] = laser ? TestStatus.ItemNotApplicable : TestStatus.ItemPass;
            }
        });
    }
}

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
        Assert.Equal(25, PracticeHarness.ReadSuite(Folder, Suite).Tests.Count);
    }

    [Theory]
    [InlineData("Siemens", "SOMATOM go.Top")]
    [InlineData("GE", "Revolution Maxima")]
    [InlineData("Canon", "Aquilion Prime SP")]
    [InlineData("Philips", "Big Bore")]
    [InlineData("Fujifilm", "Scenaria View")]
    public void Every_vendor_layer_resolves_without_a_problem(string make, string model)
    {
        var resolved = SuiteResolver.Resolve(PracticeHarness.ReadSuite(Folder, Suite), make, model, new Dictionary<string, UnitAttributeValue>());
        Assert.True(resolved.Problems.Count == 0, string.Join("\n", resolved.Problems.Select(p => $"{p.Code} {p.TestId}: {p.Message}")));
        if (make != "Siemens") Assert.NotEqual("base", resolved.Scope);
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

    [Theory]
    [InlineData("ct-05")]  // Siemens SOMATOM Definition AS, all tests
    [InlineData("ct-08")]  // Canon: the vendor layer's dosimetry
    public void A_completed_report_renders_every_section(string caseId)
    {
        var (_, pages) = Render(caseId);
        var text = string.Join("\n", pages);
        Assert.Contains("CT Physics", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "ACR Data Sheet", "CT Protocols", "Image Thickness", "CT Number Uniformity", "Low Contrast Performance",
                     "CT Number Accuracy", "Radiation Beam Width", "Video Display", "Annual Performance Test Descriptions" })
            Assert.Contains(heading, text);
        Assert.Equal(caseId == "ct-08", text.Contains("CTDIvol equals CTDIw"));
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
    }

    /// <summary>
    /// The harness's render, with the protocol the app gives a suite-based session (the readings block lists a test's own inputs only with
    /// it) and every checklist item answered Pass (N/A for the laser checks): the harness cannot set checklist answers.
    /// </summary>
    private static (byte[] Pdf, List<string> Pages) Render(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var read = PracticeHarness.ReadTemplate(Folder, Template);
        var protocol = new TestProtocol
        {
            Name = read.Name, Version = 1, UnitType = Modality,
            Tests = run.Suite.TestList.Select(t => new TestDefinition
            {
                Id = t.Id, Name = t.Name, Section = t.Section, Reference = t.Reference,
                Method = t.IsChecklist ? TestMethods.Checklist : t.IsInformational ? "informational" : "formula",
                ResultUnit = t.ResultUnit, Decimals = t.Decimals, Criteria = t.Criteria, Walkthrough = t.Walkthrough,
                Inputs = t.Inputs.Select(i => new TestInput { Id = i.Id, Label = i.Label, Unit = i.Unit, Nominal = i.Nominal }).ToList(),
            }).ToList(),
        };
        var session = new TestSession { Id = 1, UnitId = 1, UnitType = Modality, TestType = "Annual survey", Physicist = "Pat Physicist",
            TestDate = new DateTime(2026, 4, 22), ProtocolName = read.Name, ProtocolVersion = 1,
            Notes = "The evaluation identified no problems, issues, or defects with this imaging system that would affect the quality of diagnostic scans." };
        session.Instruments.Add(new SessionInstrument(1, "Multimeter", "Unfors X2", "348914", null));
        var order = 0;
        foreach (var test in run.Suite.TestList)
        {
            var r = run.Results[test.Id];
            var laser = test.Id is "qcWetLaser" or "qcDryLaser";
            var result = new TestResult
            {
                Id = ++order, SessionId = 1, TestId = test.Id, TestName = test.Name, Section = test.Section, SortOrder = order,
                ResultValue = r.StoredValue, ResultUnit = test.ResultUnit, Decimals = test.Decimals, LimitMin = r.LimitMin, LimitMax = r.LimitMax,
                Method = test.IsChecklist ? TestMethods.Checklist : null,
                Status = laser ? TestStatus.NotPerformed : test.IsChecklist ? TestStatus.Pass : r.NotApplicable || r.MarkedNotPerformed ? TestStatus.NotPerformed : r.Evaluation.Status,
            };
            if (test.IsChecklist) foreach (var item in test.Inputs) result.Inputs[item.Id] = laser ? TestStatus.ItemNotApplicable : TestStatus.ItemPass;
            foreach (var (page, pageEntries) in run.Entries)
            {
                foreach (var ((table, column, row), value) in pageEntries.Values) result.Inputs[PageKeys.TableCell(page, table, column, row)] = value;
                foreach (var (cell, value) in pageEntries.Cells) result.Inputs[PageKeys.Cell(page, cell)] = value;
            }
            session.Results.Add(result);
        }
        var sample = ReportTestContext.Sample();
        sample.Site.AddressLine1 = "200 Medical Center Way";
        var context = sample with
        {
            Unit = new Units { id = 1, SiteID = 1, Modality = Modality, Make = run.Case.GetProperty("make").GetString(), Model = run.Case.GetProperty("model").GetString(),
                Room = "Room 1", SerialNumber = "SN-1", LocalID = "CT-01" },
            Session = session, Suite = run.Suite, UnitAttributes = run.Unit, Protocol = protocol,
            Bitmaps = read.Images.ToDictionary(kv => "image:" + kv.Key, kv => kv.Value),
        };
        var pdf = ReportRenderer.Render(read.Layout!, context, new RenderOptions());
        if (Environment.GetEnvironmentVariable("OLYMPUS_PRACTICE_PDF_DIR") is { Length: > 0 } dir)
            File.WriteAllBytes(Path.Combine(dir, $"practice-{caseId}.pdf"), pdf);
        return (pdf, PdfText.PageTexts(pdf).ToList());
    }
}

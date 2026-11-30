using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Reporting;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's Radiographic report templates (<c>PracticeSuites/xray</c>): they read and validate against their suites, and a
/// completed report renders with the same sections the Excel macros show or hide for that unit.
/// </summary>
public class PracticeXRayReportTests
{
    private static string Folder()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Olympus_2.sln"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return Path.Combine(dir!, "PracticeSuites", "xray");
    }

    private static TemplateFileRead ReadTemplate(string file)
    {
        var read = TemplateExchange.Read(File.ReadAllBytes(Path.Combine(Folder(), file)));
        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => $"{e.Path}: {e.Message}")));
        return read;
    }

    [Theory]
    [InlineData("radiographic.olympus-template.json", "xray-room.olympus-suite.json", "X-Ray (Room)")]
    [InlineData("radiographic-portable.olympus-template.json", "xray-portable.olympus-suite.json", "X-Ray (Portable)")]
    public void The_template_reads_and_has_no_problem_against_its_suite(string template, string suite, string modality)
    {
        var read = ReadTemplate(template);
        Assert.Equal(modality, read.Scope);
        var resolved = SuiteResolver.Resolve(PracticeXRaySuiteTests.ReadSuite(suite), "Any", "Any", new Dictionary<string, UnitAttributeValue>());
        var problems = TemplateValidator.Validate(read.Layout!, modality, resolved).Where(p => p.Severity != "Info").ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems.Select(p => $"{p.Code} {p.BlockId}: {p.Message}")));
    }

    [Theory]
    [InlineData("rad-13", true)]   // Siemens Ysio Max: wall and table AEC, timer, small focal spot
    [InlineData("rad-02", false)]  // Fuji FDR Go portable: no AEC, no timer control
    public void A_completed_report_renders_the_sections_its_unit_has(string caseId, bool room)
    {
        var c = PracticeXRaySuiteTests.Cases().Single(x => x.GetProperty("case").GetString() == caseId);
        var results = PracticeXRaySuiteTests.Evaluate(c, out var resolved, out var entries, out var unit, out _);
        var read = ReadTemplate(room ? "radiographic.olympus-template.json" : "radiographic-portable.olympus-template.json");
        var modality = room ? Modalities.XRayRoom : Modalities.XRayPortable;

        var session = new TestSession { Id = 1, UnitId = 1, UnitType = modality, TestType = "Annual survey", Physicist = "Pat Physicist",
            TestDate = new DateTime(2026, 4, 22), ProtocolName = "Radiographic", ProtocolVersion = 1,
            Notes = "The evaluation identified no problems, issues, or defects with this imaging system that would affect the quality of "
                    + "diagnostic scans. This unit can be used for clinical studies.",
            Instruments = { new SessionInstrument(1, "Multimeter", "Unfors X2", "348914", null), new SessionInstrument(2, "R/F sensor", "Unfors R/F Probe", "273502", null) } };
        var order = 0;
        foreach (var test in resolved.TestList)
        {
            var r = results[test.Id];
            var result = new TestResult
            {
                Id = ++order, SessionId = 1, TestId = test.Id, TestName = test.Name, Section = test.Section, SortOrder = order,
                ResultValue = r.StoredValue, ResultUnit = test.ResultUnit, Decimals = test.Decimals,
                LimitMin = r.LimitMin, LimitMax = r.LimitMax,
                Status = r.NotApplicable || r.MarkedNotPerformed ? TestStatus.NotPerformed : r.Evaluation.Status,
            };
            foreach (var (page, pageEntries) in entries)
            {
                foreach (var ((table, column, row), value) in pageEntries.Values) result.Inputs[PageKeys.TableCell(page, table, column, row)] = value;
                foreach (var (cell, value) in pageEntries.Cells) result.Inputs[PageKeys.Cell(page, cell)] = value;
            }
            session.Results.Add(result);
        }

        var bitmaps = read.Images.ToDictionary(kv => "image:" + kv.Key, kv => kv.Value);
        var sample = ReportTestContext.Sample();
        sample.Site.AddressLine1 = "200 Medical Center Way";
        var context = sample with
        {
            Unit = new Units { id = 1, SiteID = 1, Modality = modality, Make = c.GetProperty("make").GetString(), Model = c.GetProperty("model").GetString(), Room = "Room 1", SerialNumber = "SN-1", LocalID = "XR-01" },
            Session = session, Suite = resolved, UnitAttributes = unit, Bitmaps = bitmaps,
        };
        var pdf = ReportRenderer.Render(read.Layout!, context, new RenderOptions());
        if (Environment.GetEnvironmentVariable("OLYMPUS_PRACTICE_PDF_DIR") is { Length: > 0 } dir)
            File.WriteAllBytes(Path.Combine(dir, $"practice-{caseId}.pdf"), pdf);
        var pages = PdfText.PageTexts(pdf).ToList();
        var text = string.Join("\n", pages);

        Assert.Contains("X-Ray Physics", pages[0]);                // cover on its own page
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        Assert.Contains("kVp Accuracy and Reproducibility", text);
        Assert.Contains("Half-Value Layer (Beam Quality)", text);
        Assert.Contains("Entrance Skin Exposure (ESE)", text);
        Assert.Matches(new Regex(@"y = -?\d+\.\d+x [+-] \d+\.\d+"), text); // the mR/mAs fit label
        Assert.Equal(room, text.Contains("AEC Reproducibility and Balance"));
        Assert.Contains("Exposure Linearity", text);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);   // the template's Credentials sheet is the last page
        Assert.Contains("Olympic Health Physics, INC", pages[0]);      // the cover's line under the band
        Assert.Contains($"{c.GetProperty("make").GetString()} {c.GetProperty("model").GetString()}", pages[0]); // cover subtitle: the unit
        Assert.Contains("200 Medical Center Way, Springfield, IL 62701", pages[0]);
    }
}

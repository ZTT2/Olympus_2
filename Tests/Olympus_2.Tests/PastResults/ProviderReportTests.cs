using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.PastResults;

/// <summary>Q38: units, dates and results read from the text of another provider's report; what is in doubt is a check, never a guess.</summary>
public class ProviderReportTests
{
    private static readonly DateTime Today = new(2026, 12, 15);
    private static readonly PastUnit Room1 = new(1, "North Clinic · Siemens Ysio (S/N SN12345)", "SN12345", null, "X-Ray (Room)");
    private static readonly PastUnit Room2 = new(2, "North Clinic · GE Revolution (S/N GE-778)", "GE-778", null, "CT");

    private static SuiteTest Test(string id, string name, string? unit) => new() { Id = id, Name = name, ResultUnit = unit };

    private static readonly SuiteTest[] Suite =
    {
        Test("kvp", "kVp accuracy", "%"), Test("hvl", "Half-value layer at 80 kVp", "mm Al"), Test("noise", "Image noise", "HU"),
        Test("rep", "Exposure reproducibility", "COV"), Test("lin", "mAs linearity", null)
    };

    private static ProviderReport Read(string text, PastUnit? opened = null) => ProviderReportReader.Read(text.Split('\f'), [Room1, Room2], opened, Today);

    private static ReportResult Line(string text) => Assert.Single(ProviderReportLines.Match([new ReportLine(1, 1, text)], Suite).Results);

    [Fact]
    public void A_clear_report_is_matched()
    {
        var report = Read("""
            Old Physics Ltd
            Report date: 2021-04-30
            Testing company: Old Physics Ltd
            Make: Siemens  Model: Ysio  Serial number: SN12345
            Tube serial number: T-99
            Date of survey: 2021-03-04   Physicist: R. Moss, MS
            kVp accuracy 2.1 % Limit ≤ 5 % Pass
            Overall result: Pass
            Calibration due: 2022-01-01
            """);
        var section = Assert.Single(report.Sections);
        Assert.Empty(section.Checks);
        Assert.Equal((Room1, "2021-03-04", "R. Moss, MS", "Pass"), (section.Unit!, section.DateText!, section.Physicist!, section.Overall!));
        Assert.Equal("Old Physics Ltd", report.Company);
        Assert.Null(report.NoTextNotice);
        var result = Assert.Single(ProviderReportLines.Match(section.Body, Suite).Results);
        Assert.Empty(result.Checks);
        Assert.Equal(("kvp", "2.1", "%", "Pass", null, "5"), (result.TestId!, result.Value!, result.ResultUnit!, result.Status!, result.LimitMin, result.LimitMax!));
        Assert.Equal((1, "kVp accuracy 2.1 % Limit ≤ 5 % Pass"), (result.Page, result.Source));
    }

    [Theory]
    [InlineData("1.2 Half-value layer at 80 kVp: 3.1 mm Al (min 2.9 mm Al) PASS", "hvl", "3.1", "Pass", "2.9", null)]
    [InlineData("kVp accuracy (%) -1.8 Limit ±5 Pass", "kvp", "-1.8", "Pass", "-5", "5")]
    [InlineData("Image noise 4.9 HU 3.0 - 6.0 HU acceptable", "noise", "4.9", "Pass", "3.0", "6.0")]
    [InlineData("mAs linearity 0.08 not more than 0.10 Fail", "lin", "0.08", "Fail", null, "0.10")]
    public void A_line_is_read_with_its_limits(string text, string test, string value, string status, string? min, string? max)
    {
        var line = Line(text);
        Assert.Equal((test, value, status, min, max), (line.TestId!, line.Value!, line.Status!, line.LimitMin, line.LimitMax));
        // The last one says fail inside its limits: that is said, not corrected.
        if (status == "Fail") Assert.Contains("inside the limits", Assert.Single(line.Checks));
        else Assert.Empty(line.Checks);
    }

    [Theory]
    [InlineData("kVp accuracy 2.1 % ≤ 5 %", "No pass or fail")]
    [InlineData("kVp accuracy 2.1 Pass", "No unit on the line")]
    [InlineData("kVp accuracy 7.5 % ≤ 5 % Pass", "outside the limits")]
    [InlineData("kVp accuracy 1.7 kV Pass", "Olympus keeps this test in %")]
    [InlineData("kVp accuracy Pass", "No value")]
    [InlineData("kVp accuracy 2.1 % did not pass", "not")]
    [InlineData("kVp accuracy 2.1 % Pass/Fail", "Pass and Fail")]
    [InlineData("kVp accuracy at 120 kVp 2.1 % Pass", "numbers on the line")]
    [InlineData("kVp accuracy large focus 2.1 % Pass", "Not read: \"large focus\"")]
    [InlineData("HVL 3.1 mm Al Pass", "short name of Half-value layer")]
    [InlineData("kVp accuracy 2.1 ± 0.3 % Pass", "more than one way")]
    [InlineData("Grid alignment 1 mm Pass", "Choose the test")]
    public void What_is_in_doubt_is_a_check(string text, string reason)
    {
        var line = Line(text);
        Assert.False(line.IsMatched);
        Assert.Contains(line.Checks, c => c.Contains(reason));
    }

    [Fact]
    public void Several_numbers_leave_the_value_empty()
    {
        var line = Line("kVp accuracy 80 81.2 1.5 Pass");
        Assert.Null(line.Value);
        Assert.Contains(line.Checks, c => c.Contains("3 numbers on the line: 80, 81.2, 1.5"));
    }

    [Fact]
    public void Cells_on_their_own_lines_are_joined_and_checked()
    {
        var report = Read("Serial number\nSN12345\nTest date\n4 March 2021\nTest\nResult\nLimit\nkVp accuracy\n2.1 %\n≤ 5 %\nPass\nImage noise\n4.9 HU\nPass\n");
        var section = Assert.Single(report.Sections);
        Assert.Equal((Room1, "4 March 2021"), (section.Unit!, section.DateText!));
        var results = ProviderReportLines.Match(section.Body, Suite).Results;
        Assert.Equal(new[] { ("kvp", "2.1", "Pass"), ("noise", "4.9", "Pass") }, results.Select(r => (r.TestId!, r.Value!, r.Status!)));
        Assert.All(results, r => Assert.Contains("on the lines after", Assert.Single(r.Checks)));
    }

    [Fact]
    public void Each_unit_of_a_report_is_its_own_section()
    {
        var report = Read("Survey date: 2021-03-04\nPhysicist: R. Moss\fSerial number: SN12345\nkVp accuracy 2.1 % Pass\fSerial number: GE-778\nImage noise 4.9 HU Pass\fSerial number: ZZ-1\nImage noise 5.1 HU Fail");
        Assert.Equal(new[] { Room1, Room2, null }, report.Sections.Select(s => s.Unit));
        Assert.All(report.Sections, s => Assert.Equal(("2021-03-04", "R. Moss"), (s.DateText!, s.Physicist!)));
        Assert.Contains(report.Sections[2].Checks, c => c.Contains("No unit in Olympus has the serial number ZZ-1"));
        Assert.Equal(new[] { 1, 1, 1 }, report.Sections.Select(s => ProviderReportLines.Match(s.Body, Suite).Results.Count));
    }

    [Fact]
    public void Another_units_report_is_said_and_a_missing_serial_number_is_never_filled_in_silence()
    {
        var other = Assert.Single(Read("Serial number: GE-778\nTest date: 2021-03-04\nImage noise 4.9 HU Pass", Room1).Sections);
        Assert.Equal(Room2, other.Unit);
        Assert.Contains("another unit", Assert.Single(other.Checks));
        var none = Assert.Single(Read("Test date: 2021-03-04\nkVp accuracy 2.1 % Pass", Room1).Sections);
        Assert.Equal(Room1, none.Unit);
        Assert.Contains("no serial number", Assert.Single(none.Checks));
        Assert.Null(Assert.Single(Read("Test date: 2021-03-04\nkVp accuracy 2.1 % Pass").Sections).Unit);
    }

    [Theory]
    [InlineData("Report date: 2021-04-30\nCalibration date: 2020-01-01\nNext test due date: 2022-03-04", "No test date found")]
    [InlineData("Date: 2021-03-04", "says only \"Date\"")]
    [InlineData("Test date: 2031-03-04", "in the future")]
    [InlineData("Test date: 2021-03-04\nSurvey date: 2021-03-05", "two test dates")]
    public void Another_date_is_never_the_test_date(string facts, string reason)
    {
        var section = Assert.Single(Read($"Serial number: SN12345\n{facts}\nkVp accuracy 2.1 % Pass").Sections);
        Assert.Contains(section.Checks, c => c.Contains(reason));
    }

    [Fact]
    public void Two_survey_days_of_a_unit_are_two_sections()
    {
        var report = Read("Serial number: SN12345\nTest date: 2020-03-04\nkVp accuracy 2.1 % Pass\nTest date: 2021-03-04\nkVp accuracy 2.4 % Pass");
        Assert.Equal(new[] { "2020-03-04", "2021-03-04" }, report.Sections.Select(s => s.DateText));
        Assert.All(report.Sections, s => Assert.Equal(Room1, s.Unit));
    }

    [Fact]
    public void A_test_named_twice_is_a_check_and_other_numbers_are_counted()
    {
        var found = ProviderReportLines.Match([new(1, 1, "kVp accuracy 2.1 % Pass"), new(2, 1, "kVp accuracy 2.4 % Pass"), new(3, 1, "80 81.2 82.0"), new(4, 1, "12 Main Street")], Suite);
        Assert.All(found.Results, r => Assert.Contains(r.Checks, c => c.Contains("more than once")));
        Assert.Equal(2, found.OtherLines);
    }

    [Fact]
    public void Pages_without_text_are_named_and_a_huge_text_stays_quick()
    {
        Assert.Equal("Page 2 of 3 has no text (a scan or a picture). Nothing was read from it.", Read("a\f \fb").NoTextNotice);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var report = Read(string.Join("\n", Enumerable.Repeat(new string('1', 5000) + " kVp accuracy " + new string('-', 5000), 10_000)));
        _ = ProviderReportLines.Match(report.Sections[0].Body, Suite);
        Assert.True(report.MoreText);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"{watch.Elapsed}");
    }
}

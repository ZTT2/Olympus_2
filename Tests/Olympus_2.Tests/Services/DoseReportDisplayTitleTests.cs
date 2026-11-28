using System.Globalization;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>The dose report title prints the same exam date as the list column, whatever the machine's calendar (A14-10).</summary>
public class DoseReportDisplayTitleTests
{
    [Fact]
    public void Title_uses_the_gregorian_year_under_a_buddhist_calendar_culture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
            var report = new DoseReport { ExamType = DoseReport.Radiography, ExamDate = new DateTime(2026, 3, 2) };

            var display = new DoseReportDisplay(report, "Site", Array.Empty<Olympus_2.Models.Units>());

            Assert.Equal("2026-03-02", display.ExamDateText);
            Assert.EndsWith(display.ExamDateText, display.Title);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }
}

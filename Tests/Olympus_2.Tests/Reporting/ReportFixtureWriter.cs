using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// Saves the text of today's test reports for the sample sessions (<see cref="ReportFixtureSessions"/>) as the golden
/// fixtures in Tests/Olympus_2.Tests/Fixtures/reports. It runs only when the environment variable
/// OLYMPUS_WRITE_REPORT_FIXTURES is 1, so the normal test run does nothing.
/// </summary>
public class ReportFixtureWriter
{
    private const string SwitchVariable = "OLYMPUS_WRITE_REPORT_FIXTURES";
    private const string PageMarker = "=== PAGE ===";

    [Fact]
    public void Writes_the_report_text_fixtures_when_asked()
    {
        if (Environment.GetEnvironmentVariable(SwitchVariable) != "1") return;

        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            CultureInfo.CurrentUICulture = new CultureInfo("en-US");

            using var database = TestDatabase.Create(includeSuites: true);
            database.SkipAdminPasswordChange();

            var folder = Path.Combine(SolutionFolder(), "Tests", "Olympus_2.Tests", "Fixtures", "reports");
            Directory.CreateDirectory(folder);
            foreach (var fixture in ReportFixtureSessions.Create())
            {
                var pdf = TestReportService.GeneratePdf(new TestReportData(fixture.Site, fixture.Unit, fixture.Session,
                    TestReportService.ProtocolFor(fixture.Session))
                {
                    Images = fixture.Images,
                    Letterhead = fixture.Letterhead
                });
                var pages = PdfText.PageTexts(pdf).Select(ReportFixtureText.Normalise);
                File.WriteAllText(Path.Combine(folder, fixture.Name + ".txt"), string.Join("\n" + PageMarker + "\n", pages) + "\n",
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }

    /// <summary>The folder that holds Olympus_2.sln: the source tree, not the build output.</summary>
    private static string SolutionFolder()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Olympus_2.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Olympus_2.sln was not found above the test output folder.");
    }
}

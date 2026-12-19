using System.Text.Json;
using Avalonia;
using Olympus_2.Services;
using Olympus_2.Tests.Ui;

namespace Olympus_2.Tests.Services;

/// <summary>The release smoke test's pieces (B3.14): its arguments, the scale check, the report and its page list.</summary>
public sealed class ReleaseSmokeTests
{
    [Fact]
    public void The_argument_names_the_output_folder_and_a_normal_start_has_none()
    {
        Assert.Null(ReleaseSmoke.FolderFrom([]));
        Assert.Null(ReleaseSmoke.FolderFrom(["--open-unit", "12"]));
        var folder = Path.Combine(Path.GetTempPath(), "smoke-here");
        Assert.Equal(Path.GetFullPath(folder), ReleaseSmoke.FolderFrom([ReleaseSmoke.Argument, folder]));
        Assert.StartsWith(Path.Combine(Path.GetTempPath(), "olympus-smoke-"), ReleaseSmoke.FolderFrom([ReleaseSmoke.Argument]));
        Assert.False(ReleaseSmoke.IsRunning);
    }

    [Fact]
    public void The_scale_check_catches_a_zoomed_window_a_wrong_scale_and_oversized_content()
    {
        var client = new Size(1600, 900);
        Assert.Null(ReleaseSmoke.CheckScale(0.8, 0.8, 0.6, 2.5, false, new Size(1600, 900), client));
        Assert.Equal("UI scale 2.6 outside 0.6 to 2.5", ReleaseSmoke.CheckScale(2.6, 2.6, 0.6, 2.5, false, new Size(1600, 900), client));
        Assert.Null(ReleaseSmoke.CheckScale(3, 3, 0.6, 2.5, true, new Size(1600, 900), client));   // a forced scale may be outside
        Assert.Equal("UI scale 2.4 but the scale service says 1", ReleaseSmoke.CheckScale(2.4, 1, 0.6, 2.5, false, new Size(1600, 900), client));
        Assert.Equal("content 3840x2160 is larger than the window 1600x900",
            ReleaseSmoke.CheckScale(1.5, 1.5, 0.6, 2.5, false, new Size(3840, 2160), client));
        Assert.Equal("no UI scale on the main window", ReleaseSmoke.CheckScale(double.NaN, 1, 0.6, 2.5, false, default, client));
    }

    [Fact]
    public void The_report_passes_only_with_pages_and_no_failure_and_is_written_as_json_and_text()
    {
        var ok = new ReleaseSmokePage("Dashboard", 412, null, 0.8);
        var bad = new ReleaseSmokePage("Shielding", 530, "UI scale 2.4 outside 0.6 to 2.5", 2.4);
        Assert.False(new ReleaseSmokeReport("2.90.0", DateTime.Now, [], []).Passed);
        Assert.False(new ReleaseSmokeReport("2.90.0", DateTime.Now, [ok], ["InvalidOperationException: no admin"]).Passed);
        var failed = new ReleaseSmokeReport("2.90.0", new DateTime(2026, 12, 18, 10, 0, 0), [ok, bad], []);
        Assert.False(failed.Passed);
        Assert.Equal(1, failed.Failed);

        var folder = Path.Combine(Path.GetTempPath(), "olympus-smoke-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            ReleaseSmoke.Write(failed, folder);
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, ReleaseSmoke.ReportFile)));
            Assert.False(json.RootElement.GetProperty("Passed").GetBoolean());
            Assert.Equal(2, json.RootElement.GetProperty("Pages").GetArrayLength());
            var text = File.ReadAllText(Path.Combine(folder, ReleaseSmoke.TextReportFile));
            Assert.Contains("ok   Dashboard  412 ms  scale 0.8", text);
            Assert.Contains("FAIL Shielding  530 ms  scale 2.4  UI scale 2.4 outside 0.6 to 2.5", text);
            Assert.Contains("FAILED: 1 of 2 pages", text);

            ReleaseSmoke.Write(new ReleaseSmokeReport("2.90.0", DateTime.Now, [ok], []), folder);
            // The release scripts look for this text (release.sh: grep '"Passed": *true').
            Assert.Contains("\"Passed\": true", File.ReadAllText(Path.Combine(folder, ReleaseSmoke.ReportFile)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_smoke_test_opens_every_sidebar_page_the_screenshot_tests_open_from_the_sidebar()
    {
        var sidebar = PageScreenshotTests.Pages
            .Where(p => p.Page is not (Olympus_2.Data.ApplicationPageNames.DailyQc or Olympus_2.Data.ApplicationPageNames.Logbook))
            .Select(p => p.Command).ToList();
        Assert.Equal(sidebar, ReleaseSmoke.Pages.Select(p => p.Command).ToList());
        foreach (var (_, command) in ReleaseSmoke.Pages)
            Assert.NotNull(typeof(Olympus_2.ViewModels.HomeViewModel).GetProperty(command));
    }
}

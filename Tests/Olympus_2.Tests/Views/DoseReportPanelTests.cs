using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>A25-07 (WP-75): the dose report panel of the Client Report Viewer shows the exam date and the site, as the Dosimetry page's pane does.</summary>
public class DoseReportPanelTests
{
    [AvaloniaFact]
    public void The_panel_shows_the_exam_date_and_the_site_beside_their_labels()
    {
        var report = new DoseReport { ExamType = DoseReport.Radiography, ExamDate = new DateTime(2026, 3, 2), PatientName = "Test Patient", PatientMrn = "MRN-1" };
        var display = new DoseReportDisplay(report, "North Clinic", Array.Empty<Olympus_2.Models.Units>());
        var panel = new DoseReportPanel { DataContext = display };
        var window = TestWindows.Show(panel, 900, 700);
        try
        {
            var texts = panel.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            Assert.Contains("Exam date", texts);
            Assert.Contains("2026-03-02", texts);
            Assert.Contains("Site", texts);
            Assert.Contains("North Clinic", texts);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_report_without_a_site_name_shows_a_dash()
    {
        var report = new DoseReport { ExamType = DoseReport.Radiography, ExamDate = new DateTime(2026, 3, 2) };
        var panel = new DoseReportPanel { DataContext = new DoseReportDisplay(report, null, Array.Empty<Olympus_2.Models.Units>()) };
        var window = TestWindows.Show(panel, 900, 700);
        try
        {
            var texts = panel.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            Assert.Contains("Site", texts);
            Assert.Contains("—", texts);
        }
        finally { window.Close(); }
    }
}

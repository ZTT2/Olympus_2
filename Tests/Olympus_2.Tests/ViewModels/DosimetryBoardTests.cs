using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Dosimetry page's filter chips, chart, view switch and detail pane (redesign C3, the detail-pane rule, the notification-levels decision).</summary>
public class DosimetryBoardTests
{
    private static int Save(int siteId, string mrn, string examType, string key, double mgy, DateTime? date = null) =>
        DoseReports.Save(new DoseReport
        {
            SiteId = siteId, PatientMrn = mrn, ExamType = examType, ExamDate = date ?? DateTime.Today,
            Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [key] = mgy }
        });

    private static int Seed(TestDatabase db)
    {
        var (site, _) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        Save(siteId, "F-1", DoseReport.Fluoroscopy, DoseWorksheet.SkinDose, 1800);
        Save(siteId, "F-2", DoseReport.Fluoroscopy, DoseWorksheet.SkinDose, 600);
        Save(siteId, "C-1", DoseReport.Ct, DoseWorksheet.Dlp, 812);
        Save(siteId, "P-1", DoseReport.Fetal, DoseWorksheet.FetalDose, 12.4);
        Save(siteId, "R-OLD", DoseReport.Radiography, DoseWorksheet.EsdPerExposure, 2.1, DateTime.Today.AddYears(-2));
        DoseNotificationLevels.Set(DoseReport.Fluoroscopy, new[] { 1.0, 3, 5 });
        DoseNotificationLevels.Set(DoseReport.Fetal, new[] { 50.0, 100 });
        return siteId;
    }

    [AvaloniaFact]
    public void The_chips_count_the_reports_against_the_practices_levels()
    {
        using var db = TestDatabase.Create();
        Seed(db);
        var page = new DosimetryViewModel();

        Assert.Equal(1, page.Filters.Chip(DosimetryViewModel.ChipAbove)!.Count);
        Assert.Equal(1, page.Filters.Chip(DosimetryViewModel.ChipFetal)!.Count);
        Assert.Equal(4, page.Filters.Chip(DosimetryViewModel.ChipThisYear)!.Count);
        Assert.Equal("Above level", DosimetryViewModel.LevelWord(page.Items.Single(i => i.Report.PatientMrn == "F-1").Level));
        Assert.Equal("Below level", DosimetryViewModel.LevelWord(page.Items.Single(i => i.Report.PatientMrn == "F-2").Level));
        Assert.Equal("No level set", DosimetryViewModel.LevelWord(page.Items.Single(i => i.Report.PatientMrn == "C-1").Level));
        Assert.Equal("Above 1 Gy", page.Items.Single(i => i.Report.PatientMrn == "F-1").Level!.ChipText);
        Assert.Equal("No level set", page.Items.Single(i => i.Report.PatientMrn == "C-1").Level!.ChipText);
        Assert.Equal("5 of 5", page.ShownText);
    }

    [AvaloniaFact]
    public void A_chip_filters_the_list_dims_the_chart_and_clear_filters_shows_everything()
    {
        using var db = TestDatabase.Create();
        Seed(db);
        var page = new DosimetryViewModel();
        page.IsLevelsView = true;
        var above = page.Filters.Chip(DosimetryViewModel.ChipAbove)!;

        above.IsActive = true;
        Assert.Equal("F-1", GroupedRows.Items(page.Groups).Single().Report.PatientMrn);
        Assert.Equal("1 of 5", page.ShownText);
        Assert.Equal("1 of 5 reports", page.Filters.ResultText);
        var fluoro = page.ChartSeries.Single(s => s.ExamType == DoseReport.Fluoroscopy);
        Assert.Equal(new[] { false, true }, fluoro.Points.OrderBy(p => p.Report.Report.PatientMrn).Select(p => p.IsDimmed));
        Assert.Contains("dimmed", page.ChartHint);

        // A chip and a search that leave nothing: "no match", and Clear Filters clears both.
        page.Filters.SearchText = "C-1";
        Assert.True(page.NoMatches);
        page.ClearFilterCommand.Execute(null);
        Assert.False(above.IsActive);
        Assert.False(page.Filters.HasActiveFilters);
        Assert.Equal("5 of 5", page.ShownText);
    }

    [AvaloniaFact]
    public void The_chart_has_one_series_per_exam_type_with_the_levels_and_a_scale_above_them()
    {
        using var db = TestDatabase.Create();
        Seed(db);
        var page = new DosimetryViewModel();
        Assert.Empty(page.ChartSeries);   // List is the default view: no chart is built (DOS-07)
        Assert.False(page.ShowChart);

        page.IsLevelsView = true;
        Assert.True(page.ShowChart);
        Assert.Equal(DoseReport.ExamTypes, page.ChartSeries.Select(s => s.ExamType));
        var fluoro = page.ChartSeries.Single(s => s.ExamType == DoseReport.Fluoroscopy);
        Assert.Equal(new[] { 1.0, 3, 5 }, fluoro.Levels);
        Assert.True(fluoro.Scale.Max >= 5 * 1.2 - 1e-9);
        Assert.False(page.ChartSeries.Single(s => s.ExamType == DoseReport.Ct).HasLevels);
        Assert.NotNull(page.ChartWindow);
        Assert.False(page.ChartWindow!.Contains(DateTime.Today.AddYears(-2)));   // the old radiograph is in the list only
        Assert.True(page.ChartWindow.Contains(DateTime.Today));

        Assert.False(page.IsTimeline);
        Assert.Equal("Dose against Notification Levels", page.ChartTitle);
        page.IsTimeline = true;
        Assert.False(page.IsLevelsView);
        Assert.Equal("Dose Reports over Time", page.ChartTitle);
    }

    [Fact]
    public void The_scale_rounds_up_to_three_even_steps()
    {
        var s = DoseChartScale.For(new[] { 1.8 }, new[] { 1.0, 3, 5 });
        Assert.Equal(new[] { 0.0, 2, 4, 6 }, s.Ticks);
        Assert.Equal(new[] { 0.0, 300, 600, 900 }, DoseChartScale.For(new[] { 812.0 }, Array.Empty<double>()).Ticks);
        Assert.Equal(new[] { 0.0, 0.4, 0.8, 1.2 }, DoseChartScale.For(Array.Empty<double>(), Array.Empty<double>()).Ticks);
        Assert.Equal(1, s.Fraction(99));

        var window = DoseChartWindow.For(new[] { new DateTime(2026, 8, 31) }, new DateTime(2026, 12, 4));
        Assert.Equal(new DateTime(2026, 8, 1), window.Start);
        Assert.Equal(new DateTime(2027, 1, 1), window.End);
        Assert.Equal(5, window.Months().Count());
        var oneReport = DoseChartWindow.For(new[] { new DateTime(2026, 12, 1) }, new DateTime(2026, 12, 4));
        Assert.Equal(new DateTime(2026, 10, 1), oneReport.Start);
        var old = DoseChartWindow.For(new[] { new DateTime(2020, 1, 1) }, new DateTime(2026, 12, 4));
        Assert.Equal(new DateTime(2026, 1, 1), old.Start);
    }

    [AvaloniaFact]
    public void Picking_a_point_opens_the_detail_pane_and_closing_it_clears_the_selection()
    {
        using var db = TestDatabase.Create();
        Seed(db);
        var page = new DosimetryViewModel();
        page.IsLevelsView = true;
        Assert.False(page.HasSelected);   // no selection: no detail pane (the detail-pane rule)

        var point = page.ChartSeries.Single(s => s.ExamType == DoseReport.Fluoroscopy).Points.Single(p => p.Report.Report.PatientMrn == "F-1");
        page.SelectReportCommand.Execute(point.Report);
        Assert.True(page.HasSelected);
        Assert.True(page.SelectedIsAbove);
        Assert.Equal("Above 1 Gy", page.SelectedLevelChip);
        Assert.Equal("Above level", page.SelectedLevelWord);
        Assert.Equal(new[] { 1.0, 3, 5 }, page.SelectedGaugeLevels);
        Assert.NotNull(page.SelectedGaugeScale);
        Assert.Equal("F-1", page.Source.RowSelection!.SelectedItem!.Item!.Report.PatientMrn);

        // A report the chips leave out of the list can still be picked on the chart.
        page.Filters.Chip(DosimetryViewModel.ChipExamType)!.Choose(DoseReport.Ct);
        var below = page.ChartSeries.Single(s => s.ExamType == DoseReport.Fluoroscopy).Points.Single(p => p.Report.Report.PatientMrn == "F-2");
        page.SelectReportCommand.Execute(below.Report);
        Assert.Equal("F-2", page.Selected?.Report.PatientMrn);
        Assert.Equal("Below 1 Gy", page.SelectedLevelChip);

        page.CloseDetailCommand.Execute(null);
        Assert.False(page.HasSelected);
    }

    [AvaloniaFact]
    public void Duplicate_opens_a_new_report_with_the_values_and_todays_date()
    {
        using var db = TestDatabase.Create();
        var siteId = Seed(db);
        var site = EquipmentManager.GetSites().Single(s => s.SiteID == siteId);
        var source = DoseReports.ForSites(new[] { siteId }).Single(r => r.PatientMrn == "R-OLD");

        var editor = new DoseReportEditorViewModel(new ShadUI.DialogManager(), site, Array.Empty<Units>(), source, copy: true);
        Assert.StartsWith("New Dose Report", editor.DialogTitle);
        Assert.Equal("R-OLD", editor.PatientMrn);
        Assert.Equal(DateTime.Today, editor.ExamDate);
        Assert.Equal(DoseReport.Radiography, editor.ExamType);
    }

    [AvaloniaFact]
    public void Administration_saves_typed_levels_and_keeps_a_bad_entry_with_its_problem()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var admin = new AdminViewModel();
            admin.SelectedTab = AdminViewModel.PracticeTab;   // read when the tab opens (ADM-09)
            Assert.Equal(DoseReport.ExamTypes, admin.NotificationLevels.Select(r => r.ExamType));
            var fluoro = admin.NotificationLevels.Single(r => r.ExamType == DoseReport.Fluoroscopy);
            Assert.Equal("Estimated skin dose (Gy)", fluoro.QuantityLabel);
            Assert.False(fluoro.ApplyCommand.CanExecute(null));

            fluoro.Text = "1; lots";
            fluoro.ApplyCommand.Execute(null);
            Assert.True(fluoro.HasProblem);
            Assert.Empty(DoseNotificationLevels.GetAll()[DoseReport.Fluoroscopy]);

            fluoro.Text = "5; 1; 3";
            Assert.False(fluoro.HasProblem);
            fluoro.ApplyCommand.Execute(null);
            Assert.Equal(new[] { 1.0, 3, 5 }, DoseNotificationLevels.GetAll()[DoseReport.Fluoroscopy]);
            Assert.False(fluoro.IsChanged);
            admin.Dispose();
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void A_filter_that_hides_a_list_selection_closes_the_pane_and_clear_filters_always_refreshes()
    {
        using var db = TestDatabase.Create();
        Seed(db);
        var page = new DosimetryViewModel();
        GroupedRows.Select(page.Source, page.Groups, r => r.Report.PatientMrn == "C-1");
        Assert.Equal("C-1", page.Selected?.Report.PatientMrn);

        page.Filters.SearchText = "F-";
        Assert.False(page.HasSelected);   // picked in the list, now hidden by the filter

        page.Filters.SearchText = string.Empty;
        page.Filters.Chip(DosimetryViewModel.ChipExamType)!.Choose(DoseReport.Ct);
        Assert.Equal("1 of 5", page.ShownText);
        page.ClearFilterCommand.Execute(null);   // the filter box is already empty
        Assert.Equal("5 of 5", page.ShownText);
        Assert.Equal(5, GroupedRows.Items(page.Groups).Count());
    }
}

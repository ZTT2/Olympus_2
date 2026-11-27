using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The QC page's day grid and single-unit view on the view model: the batched read, picking a mark, the Unit
/// drop-down (Open This Unit, All Units), and recording through the grid exactly as before.
/// </summary>
public class QualityControlGridTests
{
    private sealed record Setup(TestDatabase Db, Sites Site, int FirstUnit, int SecondUnit, int Output, int Phantom);

    /// <summary>A site with two units: a daily judged check on the first, a weekly check on the second.</summary>
    private static Setup Create()
    {
        var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, first) = db.AddSiteAndUnit();
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = "SN-2", Room = "9",
            Department = "Radiology"
        });
        var second = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-2").id!.Value;
        // The daily check is new today (so it is due, not missed); the weekly one is older, so last week counts as missed.
        var created = DateTime.Today.AddDays(-40);
        var output = QualityControl.AddCheck(new QcCheck
        {
            UnitId = first.id!.Value, Name = "Output constancy", Frequency = QcCheck.Daily, LowLimit = 1, HighLimit = 2, Units = "cGy",
            CreatedDate = DateTime.Today, WorkingDays = QcWorkingDays.EveryDay   // every day: the real clock's weekday doesn't matter
        });
        var phantom = QualityControl.AddCheck(new QcCheck
        {
            UnitId = second, Name = "Water phantom", Frequency = QcCheck.Weekly, CreatedDate = created
        });
        GlobalConfig.currentUser = new User { UserId = 96, Username = "phys.grid", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        return new Setup(db, site, first.id!.Value, second, output, phantom);
    }

    private static QualityControlViewModel Open(Setup s)
    {
        var page = new QualityControlViewModel();
        page.SelectedSite = page.Sites.Single(x => x.SiteID == s.Site.SiteID);
        return page;
    }

    private static QcGridRow Row(QualityControlViewModel page, int checkId) =>
        page.GridUnits.SelectMany(u => u.Rows).Single(r => r.CheckId == checkId);

    [AvaloniaFact]
    public void The_batched_read_returns_the_same_records_as_each_checks_history_for_the_range()
    {
        var s = Create();
        using (s.Db)
        {
            try
            {
                var today = DateTime.Today;
                for (var d = 0; d < 35; d += 3) QualityControl.Record(s.Output, today.AddDays(-d), 1.5, "Tech");
                QualityControl.Record(s.Phantom, today.AddDays(-8), null, "Tech");
                QualityControl.Record(s.Phantom, today.AddDays(-60), null, "Tech");   // before the range
                var (_, elsewhere) = s.Db.AddSiteAndUnit("Other Clinic", "SN-9");
                var other = QualityControl.AddCheck(new QcCheck { UnitId = elsewhere.id!.Value, Name = "Other", CreatedDate = today });
                QualityControl.Record(other, today, null, "Tech");                    // another site

                var from = QcDayGrid.FirstDay(today, QcDayGrid.FourWeeks);
                var to = from.AddDays(QcDayGrid.FourWeeks);
                var batched = QualityControl.RecordsForSite(s.Site.SiteID!.Value, from, to);
                var perCheck = new[] { s.Output, s.Phantom }.SelectMany(id => QualityControl.History(id))
                    .Where(r => r.Performed.Date >= from && r.Performed.Date < to)
                    .OrderBy(r => r.Performed).ThenBy(r => r.Id).ToList();

                Assert.NotEmpty(batched);
                Assert.Equal(perCheck, batched);
                Assert.DoesNotContain(batched, r => r.CheckId == other);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_grid_shows_every_unit_over_two_weeks_with_the_records_as_marks()
    {
        var s = Create();
        using (s.Db)
        {
            try
            {
                var yesterday = QualityControl.Record(s.Output, DateTime.Today.AddDays(-1), 3, "Tech");   // out of limit
                var page = Open(s);

                Assert.True(page.IsAllUnits);
                Assert.Equal(QcDayGrid.TwoWeeks, page.GridDays.Count);
                Assert.Equal(QcDayGrid.FirstDay(DateTime.Today, QcDayGrid.TwoWeeks), page.GridDays[0]);
                Assert.Equal(2, page.GridUnits.Count);
                Assert.All(page.GridUnits, u => Assert.True(u.ShowsBar));
                var output = Row(page, s.Output);
                Assert.Equal(14, output.Cells.Count);
                Assert.Equal(QcMark.Fail, output.Cells.Single(c => c.Record?.Id == yesterday.Id).Mark);
                Assert.Equal(QcMark.Due, output.Cells.Single(c => c.Day == DateTime.Today).Mark);
                var phantom = Row(page, s.Phantom);
                Assert.Equal(2, phantom.Cells.Count);
                Assert.Equal(QcMark.Missed, phantom.Cells[0].Mark);   // no record last week
                Assert.Equal(new[] { "All units" }.Concat(page.Units.Select(u => u.Label)), page.UnitChoices.Select(c => c.Label));
                Assert.Equal(page.Units.Sum(u => u.Missed), page.SiteMissed);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Picking_a_mark_selects_its_check_and_record_and_picking_a_row_forgets_the_day()
    {
        var s = Create();
        using (s.Db)
        {
            try
            {
                var yesterday = DateTime.Today.AddDays(-1);
                var record = QualityControl.Record(s.Output, yesterday, 1.5, "Tech");
                QualityControl.Record(s.Output, DateTime.Today.AddDays(-2), 1.6, "Tech");
                var page = Open(s);

                var output = Row(page, s.Output);
                output.SelectCellCommand.Execute(output.Cells.Single(c => c.Record?.Id == record.Id));

                Assert.Equal(s.FirstUnit, page.SelectedUnit?.Unit.id);
                Assert.Equal(s.Output, page.SelectedCheck?.Check.Id);
                Assert.Equal(yesterday, page.SelectedDay);
                Assert.True(Row(page, s.Output).IsSelected);
                Assert.Equal(yesterday, Row(page, s.Output).SelectedDay);
                Assert.False(Row(page, s.Phantom).IsSelected);
                Assert.Single(page.History, h => h.IsHighlighted);
                Assert.True(page.History.Single(h => h.Record.Id == record.Id).IsHighlighted);

                Row(page, s.Phantom).SelectCommand.Execute(null);

                Assert.Equal(s.SecondUnit, page.SelectedUnit?.Unit.id);
                Assert.Equal(s.Phantom, page.SelectedCheck?.Check.Id);
                Assert.Null(page.SelectedDay);
                Assert.Null(Row(page, s.Output).SelectedDay);
                Assert.False(Row(page, s.Output).IsSelected);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_unit_drop_down_open_this_unit_and_all_units_switch_views_and_keep_the_selection()
    {
        var s = Create();
        using (s.Db)
        {
            try
            {
                var page = Open(s);
                Row(page, s.Phantom).SelectCommand.Execute(null);
                Assert.Equal(s.Phantom, page.SelectedCheck?.Check.Id);

                // Open This Unit on the second unit's bar.
                page.GridUnits.Single(u => u.Unit.Unit.id == s.SecondUnit).OpenCommand.Execute(null);
                Assert.True(page.IsSingleUnit);
                Assert.Equal(QcDayGrid.FourWeeks, page.GridDayCount);
                Assert.Equal(QcDayGrid.FourWeeks, page.GridDays.Count);
                var shown = Assert.Single(page.GridUnits);
                Assert.Same(shown, page.ShownUnit);
                Assert.False(shown.ShowsBar);
                Assert.Equal(4, Row(page, s.Phantom).Cells.Count);
                Assert.Equal(s.Phantom, page.SelectedCheck?.Check.Id);   // kept
                Assert.True(Row(page, s.Phantom).IsSelected);

                // A reload keeps the single-unit view (for the session).
                page.LoadUnitsCommand.Execute(null);
                Assert.True(page.IsSingleUnit);
                Assert.Equal(s.SecondUnit, page.SelectedUnitChoice?.Unit?.Unit.id);
                Assert.Equal(s.Phantom, page.SelectedCheck?.Check.Id);

                // All Units goes back and keeps the selection.
                page.ShowAllUnitsCommand.Execute(null);
                Assert.True(page.IsAllUnits);
                Assert.Equal(QcDayGrid.TwoWeeks, page.GridDays.Count);
                Assert.Equal(2, page.GridUnits.Count);
                Assert.Null(page.ShownUnit);
                Assert.Equal(s.Phantom, page.SelectedCheck?.Check.Id);

                // The drop-down itself: choosing the first unit selects it (and its first check).
                page.SelectedUnitChoice = page.UnitChoices.Single(c => c.Unit?.Unit.id == s.FirstUnit);
                Assert.True(page.IsSingleUnit);
                Assert.Equal(s.FirstUnit, page.SelectedUnit?.Unit.id);
                Assert.Equal(s.Output, page.SelectedCheck?.Check.Id);
                Assert.Equal(28, Row(page, s.Output).Cells.Count);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Recording_after_picking_in_the_grid_saves_as_before_and_updates_the_marks()
    {
        var s = Create();
        using (s.Db)
        {
            try
            {
                var page = Open(s);
                var today = Row(page, s.Output).Cells.Single(c => c.Day == DateTime.Today);
                Row(page, s.Output).SelectCellCommand.Execute(today);
                Assert.Equal(s.Output, page.SelectedCheck?.Check.Id);
                Assert.Null(page.SelectedDay);   // a Due cell holds no record

                page.SelectedCheck!.Value = "1.5";
                page.SelectedCheck.RecordCommand.Execute(null);

                var saved = Assert.Single(QualityControl.History(s.Output));
                Assert.Equal(QualityControl.Pass, saved.Status);
                Assert.Equal((double?)1.5, saved.Value);
                Assert.Equal(DateTime.Today, saved.Performed);
                Assert.Equal(s.Output, page.SelectedCheck?.Check.Id);
                Assert.Equal(QcMark.Pass, Row(page, s.Output).Cells.Single(c => c.Day == DateTime.Today).Mark);
                Assert.Equal("Done today", Row(page, s.Output).StateText);

                page.SelectedCheck!.Value = "3";
                page.SelectedCheck.RecordCommand.Execute(null);

                Assert.Equal(2, QualityControl.History(s.Output).Count);
                Assert.Equal(QualityControl.Fail, page.History[0].Record.Status);
                Assert.Equal(QcMark.Fail, Row(page, s.Output).Cells.Single(c => c.Day == DateTime.Today).Mark);
                Assert.Equal("Out of limit today", Row(page, s.Output).StateText);
                Assert.Equal("Out of limit today", page.SelectedCheck!.StateText);
                Assert.True(page.SelectedCheck.IsDoneOutOfLimit);
                Assert.Equal(1, page.SiteFailed);
                Assert.Equal(2, page.TrendRecords.Count);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void A_unit_with_no_checklist_offers_the_standard_checks_on_its_line()
    {
        var s = Create();
        using (s.Db)
        {
            try
            {
                QualityControl.Retire(s.Phantom);   // the CT unit has standard checks
                var page = Open(s);
                var ct = page.GridUnits.Single(u => u.Unit.Unit.id == s.SecondUnit);
                Assert.True(ct.HasNoChecklist);
                Assert.True(ct.ShowsNoChecklistLine);
                Assert.True(ct.CanAddStandard);
                Assert.Equal("No checklist", ct.StatusText);

                ct.AddStandardChecksCommand.Execute(null);

                Assert.Equal(3, QualityControl.ChecksFor(s.SecondUnit).Count);
                Assert.Equal(3, page.GridUnits.Single(u => u.Unit.Unit.id == s.SecondUnit).Rows.Count);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }
}

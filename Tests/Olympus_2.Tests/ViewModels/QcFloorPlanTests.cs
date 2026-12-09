using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
///     The QC page's floor plan: the site cards first when there is more than one site, a room tile per unit grouped by
///     modality, the details bar under the open room's row, the model families, the overview's health rings and
///     calendars, and a day picked in a calendar. <see cref="QcSiteOverview"/> is checked on cells built by hand.
/// </summary>
public class QcFloorPlanTests
{
    private static readonly DateTime Monday = new(2026, 11, 30);

    private static QcCheck Check(string frequency = QcCheck.Daily) => new() { Id = 1, Name = "Output", Frequency = frequency, CreatedDate = Monday.AddDays(-28) };

    private static QcDayCell Cell(int column, QcMark mark, int span = 1) =>
        new(column, span, Monday.AddDays(column), mark, null, string.Empty, null);

    private static QcCheckCells Daily(params QcMark[] marks) =>
        new(Check(), marks.Select((m, i) => Cell(i, m)).ToList(), Monday);

    [Fact]
    public void A_units_status_is_the_worst_of_its_checks_that_day()
    {
        var a = Daily(QcMark.Pass, QcMark.Pass, QcMark.Due);
        var b = Daily(QcMark.Pass, QcMark.Fail, QcMark.Future);

        var today = Monday.AddDays(2);
        Assert.Equal(QcDayStatus.NoChecklist, QcSiteOverview.StatusOn([], Monday, today));
        Assert.Equal(QcDayStatus.Done, QcSiteOverview.StatusOn([a, b], Monday, today));
        Assert.Equal(QcDayStatus.OutOfLimit, QcSiteOverview.StatusOn([a, b], Monday.AddDays(1), today));
        Assert.Equal(QcDayStatus.Due, QcSiteOverview.StatusOn([a, b], today, today));
        Assert.Equal(QcDayStatus.NothingScheduled, QcSiteOverview.StatusOn([a], Monday.AddDays(9), today));
        Assert.Equal(1, QcSiteOverview.DueOn([a, b], today, today));
        Assert.Equal("2 due", QcSiteOverview.StatusText(QcDayStatus.Due, 2));
        Assert.Equal("Due", QcSiteOverview.StatusText(QcDayStatus.Due, 1));
    }

    [Fact]
    public void A_weekly_check_due_or_missed_counts_once_on_its_weeks_last_day_up_to_today()
    {
        var weekly = new QcCheckCells(Check(QcCheck.Weekly), [Cell(0, QcMark.Missed, 7), Cell(7, QcMark.Due, 7)], Monday);
        var today = Monday.AddDays(9);   // Wednesday of the second week

        var counted = Enumerable.Range(0, 10).Select(d => QcSiteOverview.CountsOn([weekly], Monday.AddDays(d), today)).ToList();
        Assert.Equal(1, counted.Sum(c => c.Missed));
        Assert.Equal(1, counted[6].Missed);   // last week's Sunday
        Assert.Equal(1, counted.Sum(c => c.Due));
        Assert.Equal(1, counted[9].Due);      // this week: today
    }

    [Fact]
    public void Days_before_a_check_was_created_have_nothing_scheduled()
    {
        // A check added on Thursday: the grid calls Monday to Wednesday "No record", the overview leaves them out.
        var check = new QcCheck { Id = 1, Name = "Output", Frequency = QcCheck.Daily, CreatedDate = Monday.AddDays(3) };
        var cells = new QcCheckCells(check, new[] { QcMark.NoRecord, QcMark.NoRecord, QcMark.NoRecord, QcMark.Pass, QcMark.Pass }
            .Select((m, i) => Cell(i, m)).ToList(), Monday);
        var today = Monday.AddDays(5);

        Assert.Equal(QcDayStatus.NothingScheduled, QcSiteOverview.StatusOn([cells], Monday, today));
        Assert.Equal(0, QcSiteOverview.CountsOn([cells], Monday.AddDays(1), today).Scheduled);
        Assert.Equal(1.0, QcSiteOverview.OnTimeShare([cells], today));
    }

    [Fact]
    public void A_weekly_check_shows_its_record_only_from_the_day_it_was_made()
    {
        // This week (from Monday) recorded on Wednesday, out of limit; today is Friday.
        var record = new QcRecord(1, 1, 1, Monday.AddDays(2), "Tech", 3, QualityControl.Fail, null);
        var weekly = new QcCheckCells(Check(QcCheck.Weekly), [new QcDayCell(0, 7, Monday, QcMark.Fail, record, string.Empty, null)], Monday);
        var today = Monday.AddDays(4);

        Assert.Equal(QcDayStatus.NothingScheduled, QcSiteOverview.StatusOn([weekly], Monday.AddDays(1), today));
        Assert.Equal(QcDayStatus.OutOfLimit, QcSiteOverview.StatusOn([weekly], Monday.AddDays(2), today));
        Assert.Equal(QcDayStatus.OutOfLimit, QcSiteOverview.StatusOn([weekly], today, today));
        Assert.Equal(1, QcSiteOverview.CountsOn([weekly], Monday.AddDays(2), today).OutOfLimit);
        Assert.Equal(0, QcSiteOverview.CountsOn([weekly], today, today).OutOfLimit);
    }

    [Fact]
    public void The_on_time_share_counts_the_seven_days_before_today_and_is_null_with_nothing_scheduled()
    {
        // Days 0-7: six records, one missed, one not recorded; today (day 8) is due and not counted.
        var daily = Daily(QcMark.Pass, QcMark.Pass, QcMark.Fail, QcMark.Missed, QcMark.Recorded, QcMark.NoRecord, QcMark.Pass, QcMark.Pass, QcMark.Due);
        var today = Monday.AddDays(8);

        Assert.Equal(5.0 / 7, QcSiteOverview.OnTimeShare([daily], today)!.Value, 6);
        Assert.Null(QcSiteOverview.OnTimeShare([Daily(QcMark.Future, QcMark.Future)], Monday));
        Assert.Null(QcSiteOverview.OnTimeShare([], today));
    }

    private static (TestDatabase Db, Units Unit, int CheckId) Setup(bool secondSite = false)
    {
        var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        for (var i = 2; i <= 3; i++)
            EquipmentManager.AddUnit(new Units
            {
                SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = $"SN-{i}", Room = $"CT {i}",
                Department = "Radiology"
            });
        if (secondSite) db.AddSiteAndUnit("North Clinic", "SN-N1");
        var check = QualityControl.AddCheck(new QcCheck
        {
            UnitId = unit.id!.Value, Name = "Output constancy", Frequency = QcCheck.Daily, LowLimit = 1, HighLimit = 2, Units = "cGy",
            CreatedDate = DateTime.Today.AddDays(-30), WorkingDays = QcWorkingDays.EveryDay
        });
        for (var d = 1; d <= 20; d++) QualityControl.Record(check, DateTime.Today.AddDays(-d), d == 2 ? 3 : 1.5, "Tech");
        GlobalConfig.currentUser = new User { UserId = 96, Username = "phys.plan", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        return (db, unit, check);
    }

    private static QcRoomTile Tile(QualityControlViewModel page, int unitId) =>
        page.FloorGroups.SelectMany(g => g.Rows).SelectMany(r => r.Tiles).Single(t => t.UnitId == unitId);

    [AvaloniaFact]
    public void One_site_opens_straight_on_its_floor_plan_grouped_by_modality()
    {
        var (db, unit, _) = Setup();
        using (db)
        {
            try
            {
                var page = new QualityControlViewModel();

                Assert.False(page.IsSitePickerOpen);
                Assert.True(page.IsSiteOpen);
                Assert.Equal(new[] { Modalities.CT, Modalities.XRayRoom }.Order(), page.FloorGroups.Select(g => g.Title).Order());
                Assert.Equal(3, page.FloorGroups.SelectMany(g => g.Rows).SelectMany(r => r.Tiles).Count());
                Assert.All(page.FloorGroups.SelectMany(g => g.Rows), r => Assert.False(r.HasDetail));

                var tile = Tile(page, unit.id!.Value);
                Assert.Equal("3", tile.Room);
                Assert.Contains(page.FloorGroups, g => g.Hint == "0 of 2 set up");
                Assert.True(Tile(page, page.Units.First(u => u.Unit.Modality == Modalities.CT).Unit.id!.Value).HasNoChecklist);
                Assert.Equal(2, page.UnitsWithoutChecklist);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void A_tile_opens_its_unit_under_its_row_and_again_closes_it()
    {
        var (db, unit, checkId) = Setup();
        using (db)
        {
            try
            {
                var page = new QualityControlViewModel();
                Tile(page, unit.id!.Value).OpenCommand.Execute(null);

                Assert.True(page.IsSingleUnit);
                Assert.Equal(unit.id, page.SelectedUnitChoice?.Unit?.Unit.id);
                var row = Assert.Single(page.FloorGroups.SelectMany(g => g.Rows), r => r.HasDetail);
                Assert.Same(page, row.DetailHost);
                Assert.Contains(row.Tiles, t => t.UnitId == unit.id && t.IsSelected);
                Assert.Contains(page.Checks, c => c.Check.Id == checkId);
                Assert.Single(page.Families, f => f.HasDetail);

                // A reload (as after Record) keeps the rows, so the details bar under them is not rebuilt.
                var before = page.FloorGroups.SelectMany(g => g.Rows).Single(r => r.HasDetail);
                page.LoadUnitsCommand.Execute(null);
                Assert.Same(before, page.FloorGroups.SelectMany(g => g.Rows).Single(r => r.HasDetail));
                Assert.True(Tile(page, unit.id!.Value).IsSelected);

                Tile(page, unit.id!.Value).OpenCommand.Execute(null);
                Assert.True(page.IsAllUnits);
                Assert.DoesNotContain(page.FloorGroups.SelectMany(g => g.Rows), r => r.HasDetail);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Look_alike_units_share_a_model_family()
    {
        var (db, _, _) = Setup();
        using (db)
        {
            try
            {
                var page = new QualityControlViewModel();
                page.ShowFamiliesCommand.Execute(null);

                Assert.True(page.IsFamiliesView);
                var ct = Assert.Single(page.Families, f => f.Rooms.Count == 2);
                Assert.Equal("× 2", ct.CountText);
                Assert.Equal("No checklist", ct.SetUpText);
                Assert.True(ct.IsNoneSetUp);
                Assert.Equal("All set up", Assert.Single(page.Families, f => f.Rooms.Count == 1).SetUpText);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_overview_shows_health_rings_and_a_picked_day_shows_the_plan_as_it_was()
    {
        var (db, unit, _) = Setup();
        using (db)
        {
            try
            {
                var page = new QualityControlViewModel();

                Assert.True(page.IsOverviewOpen);
                Assert.True(page.IsHealthTab);
                var site = page.HealthRings[0];
                Assert.NotNull(site.Share);
                Assert.Empty(page.WeekDays);    // QC-09: the calendars are built the first time Week or Month opens
                Assert.Empty(page.MonthDays);

                page.ShowOverviewTabCommand.Execute(QcOverviewTab.Week);
                Assert.True(page.IsWeekTab);
                Assert.Equal(1, page.OverviewTabIndex);
                Assert.Equal(7, page.WeekDays.Count);
                Assert.Equal(QcDayGrid.FourWeeks, page.MonthDays.Count);
                Assert.Contains(page.WeekDays, d => d.IsToday);
                page.ShowOverviewTabCommand.Execute(QcOverviewTab.Week);
                Assert.False(page.IsOverviewOpen);   // the open tab again folds the panel
                Assert.False(string.IsNullOrEmpty(page.OverviewSummary));

                // Two days ago the check was out of limit: picking that day shows the room so.
                var day = page.MonthDays.Single(d => d.Day == DateTime.Today.AddDays(-2));
                day.PickCommand.Execute(null);
                Assert.True(page.IsShowingPastDay);
                Assert.True(day.IsFocused);
                Assert.True(Tile(page, unit.id!.Value).IsOutOfLimit);

                page.BackToTodayCommand.Execute(null);
                Assert.False(page.IsShowingPastDay);
                Assert.False(Tile(page, unit.id!.Value).IsOutOfLimit);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void With_several_sites_the_page_opens_on_the_cards_and_a_card_opens_its_site()
    {
        var (db, _, _) = Setup(secondSite: true);
        using (db)
        {
            try
            {
                var page = new QualityControlViewModel();

                Assert.True(page.IsSitePickerOpen);
                Assert.Equal(2, page.SiteCards.Count);
                var test = page.SiteCards.Single(c => c.Name == "Test Hospital");
                Assert.Equal("3 units · 1 with a checklist", test.CountText);

                page.OpenSiteCommand.Execute(page.SiteCards.Single(c => c.Name == "North Clinic"));
                Assert.False(page.IsSitePickerOpen);
                Assert.Equal("North Clinic", page.SelectedSite?.Name);
                Assert.Single(page.FloorGroups.SelectMany(g => g.Rows).SelectMany(r => r.Tiles));

                page.ShowSitePickerCommand.Execute(null);
                Assert.True(page.IsSitePickerOpen);
                Assert.Equal("North Clinic", page.SelectedSite?.Name);   // the open site stays selected

                page.SiteFilterText = "north";
                Assert.Single(page.SiteCards);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }
}

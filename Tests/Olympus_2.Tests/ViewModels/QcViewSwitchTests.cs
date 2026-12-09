using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// QC-07: the overview's Health, Week and Month are tabs (a tab picked on a folded overview opens it), the floor plan and
/// model families are one view switch, and an earlier day shows as a removable chip. QC-09: the calendars are built when
/// Week or Month first opens.
/// </summary>
public class QcViewSwitchTests
{
    private static QualityControlViewModel OpenSite(TestDatabase db)
    {
        GlobalConfig.currentUser = new User { UserId = 98, Username = "phys.switch", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        var (site, unit) = db.AddSiteAndUnit();
        var id = QualityControl.AddCheck(new QcCheck
        {
            UnitId = unit.id!.Value, Name = "Output", Frequency = QcCheck.Daily, CreatedDate = DateTime.Today.AddDays(-20),
            WorkingDays = QcWorkingDays.EveryDay
        });
        QualityControl.Record(id, DateTime.Today.AddDays(-1), null, "Tech");
        var page = new QualityControlViewModel();
        page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
        return page;
    }

    [AvaloniaFact]
    public void A_tab_opens_a_folded_overview_and_builds_the_calendar_once()
    {
        using var db = TestDatabase.Create();
        try
        {
            var page = OpenSite(db);
            Assert.Equal(0, page.OverviewTabIndex);
            Assert.Empty(page.MonthDays);

            page.ToggleOverviewCommand.Execute(null);
            Assert.False(page.IsOverviewOpen);
            page.OverviewTabIndex = 2;

            Assert.True(page.IsOverviewOpen);
            Assert.True(page.IsMonthTab);
            Assert.Equal(QcDayGrid.FourWeeks, page.MonthDays.Count);

            page.OverviewTabIndex = 0;
            Assert.NotEmpty(page.MonthDays);   // kept once built: going back is instant
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_view_switch_and_the_past_day_chip()
    {
        using var db = TestDatabase.Create();
        try
        {
            var page = OpenSite(db);
            Assert.True(page.IsFloorPlanChecked);

            page.IsFamiliesChecked = true;
            Assert.True(page.IsFamiliesView);
            Assert.False(page.IsFloorPlanChecked);

            page.OverviewTabIndex = 1;
            var yesterday = page.MonthDays.Single(d => d.Day == DateTime.Today.AddDays(-1));
            yesterday.PickCommand.Execute(null);
            Assert.True(page.IsShowingPastDay);
            Assert.Equal($"Showing {DateTime.Today.AddDays(-1):ddd d MMM}", page.ShownDayChip);

            page.BackToTodayCommand.Execute(null);
            Assert.False(page.IsShowingPastDay);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}

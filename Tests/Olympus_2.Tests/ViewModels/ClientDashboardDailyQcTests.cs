using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Client Dashboard's hand-off to Daily QC (DQC-10, CDB-02): a Daily QC account sees "QC today: ..." in Waiting on you for
/// each of its sites with checks left, with Open Daily QC; the site picker narrows it; other client accounts see no such row.
/// </summary>
public class ClientDashboardDailyQcTests
{
    private sealed record Seed(int North, int South, int TechId, int ClientId);

    private static Seed SeedSites(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (north, northUnit) = db.AddSiteAndUnit("North Clinic", "SN-CQ-N");
        var (south, southUnit) = db.AddSiteAndUnit("South Hospital", "SN-CQ-S");
        foreach (var unit in new[] { northUnit, southUnit })
            QualityControl.AddCheck(new QcCheck
                { UnitId = unit.id!.Value, Name = "CT number of water", LowLimit = -7, HighLimit = 7, Units = "HU", WorkingDays = QcWorkingDays.EveryDay });
        var tech = UserManager.AddUser(new User { Username = "tech.cq", FirstName = "Dana", AccessLevel = AccessLevels.Client, CanEnterDailyQc = true }, "test-pass");
        var client = UserManager.AddUser(new User { Username = "cli.cq", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "test-pass");
        foreach (var id in new[] { tech, client }) ClientAccess.SetSites(id, [north.SiteID!.Value, south.SiteID!.Value]);
        return new Seed(north.SiteID!.Value, south.SiteID!.Value, tech, client);
    }

    [AvaloniaFact]
    public void A_daily_qc_account_sees_qc_today_per_site_and_opens_daily_qc()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSites(db);
            GlobalConfig.currentUser = UserManager.GetUser(seed.TechId);
            var opened = 0;
            var page = new ClientDashboardViewModel { OpenDailyQc = () => opened++ };
            Assert.False(page.Loading.HasError);

            var rows = page.Waiting.Where(t => t.Kind == ClientTodoKind.DailyQc).ToList();
            Assert.Equal(2, rows.Count);
            Assert.All(rows, r => Assert.Equal("QC today: 0 of 1 done", r.Title));
            Assert.Equal(new[] { "North Clinic", "South Hospital" }, rows.Select(r => r.Detail).Order());
            Assert.All(rows, r => Assert.Equal(("Open Daily QC", "Daily QC", StatusBadgeCell.Info), (r.ActionText, r.PillText, r.PillTone)));

            page.SelectedSite = page.SiteChoices.Single(c => c.Id == seed.North);
            var north = Assert.Single(page.Waiting, t => t.Kind == ClientTodoKind.DailyQc);
            Assert.Equal("North Clinic", north.Detail);

            page.DoTodoCommand.Execute(north);
            Assert.Equal(1, opened);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_client_account_without_daily_qc_sees_no_qc_row()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSites(db);
            GlobalConfig.currentUser = UserManager.GetUser(seed.ClientId);
            var page = new ClientDashboardViewModel();
            Assert.DoesNotContain(page.Waiting, t => t.Kind == ClientTodoKind.DailyQc);
            Assert.Empty(ClientDashboardViewModel.ReadQcToday(UserManager.GetUser(seed.ClientId), DateTime.Today));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}

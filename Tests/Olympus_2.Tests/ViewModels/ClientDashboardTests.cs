using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Client Dashboard (ADD-014): a client sees only its assigned sites' units, its planned visits (scheduled, open, linked to a
/// unit or site, within 90 days), the follow-ups its site was told about from complete sessions, and its signed reports. Every
/// row opens the Client Report Viewer.
/// </summary>
public class ClientDashboardTests
{
    private static readonly DateTime Today = new(2026, 12, 8);

    private sealed record Seed(int North, int South, int East, Units NorthXRay, Units NorthCt, Units SouthMammo, Units EastMri);

    /// <summary>North (X-ray and CT), South (mammography) and East (MRI), signed in as Admin to set up.</summary>
    private static Seed SeedSites(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        foreach (var name in new[] { "North Clinic", "South Hospital", "East Imaging" })
            EquipmentManager.AddSite(new Sites
            {
                Name = name, FacilityName = "Test Health", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska",
                ZIP = "99501", Shortcode = name[..2].ToUpperInvariant()
            });
        var sites = EquipmentManager.GetSites().ToDictionary(s => s.Name!, s => s.SiteID!.Value);
        var serial = 0;
        foreach (var (site, modality) in new[]
                 {
                     ("North Clinic", Modalities.XRayRoom), ("North Clinic", Modalities.CT), ("South Hospital", Modalities.MammoRoom),
                     ("East Imaging", Modalities.MRI)
                 })
            EquipmentManager.AddUnit(new Units
            {
                SiteID = sites[site], Modality = modality, Make = "Acme", Model = $"M{++serial}", SerialNumber = $"SN-{serial}"
            });
        var units = EquipmentManager.GetUnits().ToDictionary(u => u.SerialNumber!);
        return new Seed(sites["North Clinic"], sites["South Hospital"], sites["East Imaging"], units["SN-1"], units["SN-2"], units["SN-3"],
            units["SN-4"]);
    }

    /// <summary>A client account assigned to North and South, signed in.</summary>
    private static User SignInClient(Seed seed)
    {
        var id = UserManager.AddUser(new User { Username = "cli", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "test-pass");
        ClientAccess.SetSites(id, new[] { seed.North, seed.South });
        var client = UserManager.GetUser(id)!;
        GlobalConfig.currentUser = client;
        return client;
    }

    private static void Task(DateTime start, int? unitId = null, int? siteId = null, bool scheduled = true, bool completed = false)
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      INSERT INTO CalendarTasks (Name, StartAt, EndAt, AssignedUserID, CreatedByUserID, CreatedAt, IsCompleted, IsScheduled, UnitID, SiteID)
                      VALUES ('Swap the tube', $start, $end, 1, 1, $start, $done, $scheduled, $unit, $site)
                      """,
            ("$start", start.ToString("yyyy-MM-ddTHH:mm:ss")), ("$end", start.AddHours(2).ToString("yyyy-MM-ddTHH:mm:ss")),
            ("$done", completed ? 1 : 0), ("$scheduled", scheduled ? 1 : 0), ("$unit", unitId), ("$site", siteId));
    }

    private static int Session(Units unit, string status, DateTime date, bool signed = false, string? result = "Pass")
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, SignedDate)
                      VALUES ($unit, $type, $date, $status, $result, $signed)
                      """,
            ("$unit", unit.id), ("$type", unit.Modality), ("$date", date.ToString("yyyy-MM-dd")), ("$status", status), ("$result", result),
            ("$signed", signed ? date.ToString("yyyy-MM-dd") : null));
        return (int)Db.ScalarLong(c, "SELECT last_insert_rowid()");
    }

    private static void Issue(int sessionId, string testName, string severity = TestIssues.Major, bool told = true, bool resolved = false,
        int? verificationId = null)
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, NotifiedDate, Responsible, OpenedDate, ResolvedDate, Resolution, VerificationID)
                      VALUES ($session, $test, $test, $severity, $told, 'Service engineer', '2026-11-30', $resolved, 'Parts ordered', $verification)
                      """,
            ("$session", sessionId), ("$test", testName), ("$severity", severity), ("$told", told ? "2026-12-01" : null),
            ("$resolved", resolved ? "2026-12-02" : null), ("$verification", verificationId));
    }

    [AvaloniaFact]
    public void A_client_sees_only_its_sites_units_visits_told_follow_ups_and_signed_reports()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSites(db);
            Task(Today.AddDays(2).AddHours(9), unitId: seed.NorthXRay.id);
            Task(Today.AddDays(12).AddHours(9), siteId: seed.North);                       // the whole site
            Task(Today.AddDays(2).AddHours(9), unitId: seed.EastMri.id);                  // not its site
            Task(Today.AddDays(3), unitId: seed.NorthCt.id, completed: true);
            Task(Today.AddDays(4), siteId: seed.South, scheduled: false);                  // a board card with no date
            Task(Today.AddDays(-7), unitId: seed.NorthCt.id);                              // past
            Task(Today.AddDays(ClientDashboard.VisitDays + 2), unitId: seed.NorthCt.id);  // too far ahead

            var complete = Session(seed.NorthXRay, TestSession.Complete, Today.AddDays(-10), signed: true);
            var unsigned = Session(seed.NorthCt, TestSession.Complete, Today.AddDays(-9));
            var draft = Session(seed.NorthCt, TestSession.Draft, Today.AddDays(-8));
            var east = Session(seed.EastMri, TestSession.Complete, Today.AddDays(-7), signed: true);
            Issue(complete, "Noise");
            Issue(complete, "kVp accuracy", TestIssues.Critical);
            Issue(complete, "Not told yet", told: false);
            Issue(complete, "Already fixed", resolved: true);
            Issue(unsigned, "Collimation", TestIssues.Minor);
            Issue(draft, "From a draft");
            Issue(east, "Another site");
            Issue(0, "Barrier 1", verificationId: 5);

            var client = SignInClient(seed);
            var data = ClientDashboard.Load(ClientAccess.VisibleSiteIds(client), null, Today);

            Assert.Equal(new[] { "North Clinic", "South Hospital" }, data.Sites.Select(s => s.Name));
            Assert.Equal(new[] { "SN-1", "SN-2", "SN-3" }, data.Units.Select(r => r.Unit.SerialNumber).Order());

            Assert.Equal(2, data.Visits.Count);
            Assert.Equal(Today.AddDays(2), data.Visits[0].Day);
            Assert.Equal("SN-1", Assert.Single(data.Visits[0].Units).SerialNumber);
            Assert.Equal("Whole site", data.Visits[1].UnitsText);
            Assert.True(data.Units.Single(r => r.Unit.SerialNumber == "SN-2").HasPlannedVisit);   // covered by the whole-site visit
            Assert.False(data.Units.Single(r => r.Unit.SerialNumber == "SN-3").HasPlannedVisit);

            Assert.Equal(new[] { "kVp accuracy", "Noise", "Collimation" }, data.FollowUps.Select(f => f.TestName));
            Assert.Equal(2, data.Units.Single(r => r.Unit.SerialNumber == "SN-1").OpenFollowUps);

            var report = Assert.Single(data.Reports);
            Assert.Equal(complete, report.SessionId);

            var south = ClientDashboard.Load(ClientAccess.VisibleSiteIds(client), seed.South, Today);
            Assert.Equal("SN-3", Assert.Single(south.Units).Unit.SerialNumber);
            Assert.Empty(south.Visits);
            Assert.Empty(south.FollowUps);

            // Staff see every site, to check what clients see.
            Assert.Equal(4, ClientDashboard.Load(null, null, Today).Units.Count);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Theory]
    [InlineData(WorkState.AwaitingService)]
    [InlineData(WorkState.AwaitingRetest)]
    public void A_unit_waiting_on_service_or_a_retest_says_so_to_a_client(WorkState state) =>
        Assert.Equal(UnitWork.Text(state), ClientDashboard.StateText(state, null!));   // waiting, not "In progress"

    [AvaloniaFact]
    public void A_client_with_no_sites_sees_an_empty_dashboard()
    {
        using var db = TestDatabase.Create();
        try
        {
            SeedSites(db);
            var id = UserManager.AddUser(new User { Username = "cli", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "test-pass");
            GlobalConfig.currentUser = UserManager.GetUser(id);
            var page = new ClientDashboardViewModel();
            Assert.False(page.HasUnitRows);
            Assert.False(page.CanPickSite);
            Assert.All(page.Tiles, t => Assert.Equal(0, t.Count));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Tiles_filter_the_units_and_rows_open_the_Client_Report_Viewer()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSites(db);
            Task(DateTime.Today.AddDays(2).AddHours(9), unitId: seed.NorthXRay.id);
            var session = Session(seed.NorthCt, TestSession.Complete, DateTime.Today.AddDays(-5), signed: true);
            Issue(session, "Noise");
            SignInClient(seed);

            var page = new ClientDashboardViewModel();
            Assert.False(page.Loading.HasError);
            Assert.Equal(new[] { "All my sites", "North Clinic", "South Hospital" }, page.SiteChoices.Select(c => c.Name));
            Assert.True(page.CanPickSite);
            var visits = page.Tiles.Single(t => t.Kind == ClientTileKind.Visits);
            var followUps = page.Tiles.Single(t => t.Kind == ClientTileKind.FollowUps);
            Assert.Equal(1, visits.Count);
            Assert.Equal(1, followUps.Count);

            page.ToggleTileCommand.Execute(visits);
            Assert.True(page.IsFiltered);
            Assert.Equal("SN-1", Assert.Single(page.UnitGroups.SelectMany(g => g.Items)).Unit.SerialNumber);
            page.ToggleTileCommand.Execute(followUps);
            Assert.Equal("SN-2", Assert.Single(page.UnitGroups.SelectMany(g => g.Items)).Unit.SerialNumber);
            page.ClearFilterCommand.Execute(null);
            Assert.Equal(3, page.UnitGroups.Sum(g => g.Items.Count));

            var opened = new List<ClientDashboardDestination>();
            page.OpenRequested += opened.Add;
            page.OpenFollowUpCommand.Execute(page.FollowUps[0]);
            page.OpenVisitCommand.Execute(page.Visits[0]);
            Assert.Equal(new ClientDashboardDestination(seed.North, seed.NorthCt.id, ClientDashboardViewModel.TestResultsTab), opened[0]);
            Assert.Equal(new ClientDashboardDestination(seed.North, seed.NorthXRay.id, null), opened[1]);

            page.SelectedSite = page.SiteChoices.Single(c => c.Id == seed.South);
            Assert.Equal(0, visits.Count);
            Assert.Equal("SN-3", Assert.Single(page.UnitGroups.SelectMany(g => g.Items)).Unit.SerialNumber);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_client_starts_on_the_Client_Dashboard_and_a_row_opens_its_unit_in_the_viewer()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSites(db);
            SignInClient(seed);
            var home = new HomeViewModel(new PageFactory(name => name switch
            {
                ApplicationPageNames.ClientDashboard => new ClientDashboardViewModel(),
                ApplicationPageNames.ClientReportViewer => new ClientReportViewerViewModel(),
                _ => new PageViewModel { PageName = name }
            }));
            Assert.Equal(ApplicationPageNames.ClientDashboard, home.CurrentPageName);

            home.OpenClientDashboardDestination(new ClientDashboardDestination(seed.North, seed.NorthCt.id, ClientDashboardViewModel.TestResultsTab));
            Assert.Equal(ApplicationPageNames.ClientReportViewer, home.CurrentPageName);
            var viewer = Assert.IsType<ClientReportViewerViewModel>(home.CurrentView);
            Assert.Equal("SN-2", viewer.SelectedUnit?.SerialNumber);
            Assert.Equal(ClientDashboardViewModel.TestResultsTab, viewer.SelectedUnitTabIndex);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}

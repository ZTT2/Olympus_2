using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Dashboard's overview (UI/UX wave 4): one read, the scope chip, the site rows and every drill-down.</summary>
public class DashboardOverviewTests
{
    private static readonly DateTime Today = new(2026, 12, 9);   // a Wednesday

    private static DueItem Item(int id, int site, string modality, string? owner, DueState state, int? dueInDays) =>
        new(new Units { id = id, SiteID = site, Modality = modality, Owner = owner }, "Site " + site, 12, false, null,
            dueInDays is { } d ? Today.AddDays(d) : null, state, Today);

    private static readonly Sites[] TwoSites = [new() { SiteID = 1, Name = "Alpha" }, new() { SiteID = 2, Name = "Beta" }];

    private static readonly DueItem[] Schedule =
    [
        Item(1, 1, Modalities.CT, "Dr Ray", DueState.Overdue, -5),
        Item(2, 1, Modalities.CT, "Dr Ray", DueState.UpToDate, 60),
        Item(3, 2, Modalities.XRayRoom, "Dr Kim", DueState.DueSoon, 10),
        Item(4, 2, Modalities.XRayRoom, "Dr Kim", DueState.UpToDate, 200),
        Item(5, 2, Modalities.XRayRoom, null, DueState.NotScheduled, null),
        Item(6, 2, Modalities.CT, "Dr Kim", DueState.Retired, null),
    ];

    [Fact]
    public void The_overview_counts_once_and_ranks_the_sites_most_urgent_first()
    {
        var o = DashboardOverview.Build(Schedule, TwoSites, openIssueUnits: [3, 3], expiringDocumentSites: [1], DashboardScope.AllSites, Today);

        Assert.Equal(4, o.ScheduledUnits);                                                   // not scheduled and retired don't count
        Assert.Equal(2, o.UpToDate);
        Assert.Equal(50, o.CompliancePercent);
        Assert.Equal((1, 1, 2), (o.Overdue, o.DueSoon, o.OpenFollowUps));
        Assert.Equal(["Alpha", "Beta"], o.SitesNeedingAttention.Select(s => s.Name));         // overdue first
        Assert.Equal(new SiteAttention(1, "Alpha", 1, 0, 1, 0, 1), o.SitesNeedingAttention[0]);
        Assert.Equal(2, o.SitesNeedingAttention[1].OpenFollowUps);
        Assert.Equal(Modalities.CT, o.ByModality[0].Modality);                                // most overdue first
        Assert.Equal(new PhysicistLoad("Dr Ray", 1, 0, 1, 0), o.Workload[0]);
        Assert.Equal(new PhysicistLoad("Dr Kim", 0, 1, 0, 2), o.Workload[1]);

        Assert.Equal(DashboardOverview.HorizonWeeks, o.Horizon.Count);
        Assert.True(o.Horizon[0].IsThisWeek);
        Assert.Equal(new DateTime(2026, 12, 6), o.Horizon[0].WeekStart);                    // Sunday, as the calendar
        Assert.Equal(1, o.Horizon[1].Total);                                                  // due in 10 days
        Assert.Equal(1, o.Horizon.Sum(w => w.Total) - o.Horizon[1].Total);                    // due in 60 days; 200 is past the horizon
    }

    [Fact]
    public void A_physicists_scope_counts_only_their_units_and_their_sites()
    {
        var o = DashboardOverview.Build(Schedule, TwoSites, [3, 1], [1], DashboardScope.Of("dr kim"), Today);

        Assert.Equal(2, o.ScheduledUnits);
        Assert.Equal((0, 1, 1), (o.Overdue, o.DueSoon, o.OpenFollowUps));
        Assert.Equal(1, o.Sites);
        Assert.Equal("Beta", Assert.Single(o.SitesNeedingAttention).Name);                     // Alpha's document is not Dr Kim's
        Assert.Null(DashboardOverview.Build([], TwoSites, [], [], DashboardScope.AllSites, Today).CompliancePercent);
    }

    [AvaloniaFact]
    public void Tiles_rows_and_marks_open_the_list_or_the_site_they_count()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        db.AddSiteAndUnit("Hub Site", "SN-1");
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var opened = new List<SiteWorkspaceRequest>();
        var previous = SiteWorkspaceNavigator.OpenHandler;
        SiteWorkspaceNavigator.OpenHandler = opened.Add;
        try
        {
            var dashboard = new DashboardViewModel();
            var destinations = new List<DashboardDestination>();
            dashboard.OpenRequested += destinations.Add;

            Assert.False(dashboard.ShowsSkeleton);
            Assert.All(dashboard.TileRow, t => Assert.True(t.IsKnown));                       // no false zeros: every count is read
            Assert.Equal(1, dashboard.TileRow.Single(t => t.Key == "Overdue").Count);          // never tested: due now

            dashboard.OpenTileCommand.Execute(dashboard.TileRow.Single(t => t.Key == "Overdue"));
            Assert.Equal(ApplicationPageNames.EquipmentManager, destinations[^1].Page);
            Assert.True(destinations[^1].LensView!.Flag(EquipmentRegisterViewModel.OverdueKey));
            dashboard.OpenTileCommand.Execute(dashboard.TileRow.Single(t => t.Key == "FollowUps"));
            Assert.Equal(ApplicationPageNames.FollowUps, destinations[^1].Page);

            var row = Assert.Single(dashboard.SiteRows);
            dashboard.OpenSiteCommand.Execute(row);
            Assert.Equal(row.Site.SiteId, opened[^1].SiteId);
            Assert.Equal(WorkspaceTabKind.Units, opened[^1].Tab);
            Assert.Equal("Dashboard", opened[^1].ReturnLabel);

            dashboard.OpenMarkCommand.Execute(dashboard.ModalityMarks[0]);
            Assert.Equal(dashboard.ModalityMarks[0].Name, destinations[^1].LensView!.Text(EquipmentRegisterViewModel.ModalityKey));

            // The scope chip is kept with the page's remembered view.
            var mine = dashboard.Scopes.First(s => !s.IsAll);
            dashboard.SelectedScope = mine;
            Assert.Equal(mine.Label, dashboard.CaptureListView().Text("Scope"));
            dashboard.SelectedScope = DashboardScope.AllSites;
            dashboard.ApplyListView(new ListViewState().With("Scope", mine.Label));
            Assert.Equal(mine, dashboard.SelectedScope);
        }
        finally
        {
            SiteWorkspaceNavigator.OpenHandler = previous;
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_stale_draft_says_its_age_and_a_chart_with_no_list_has_no_link()
    {
        var draft = new OpenDraft(7, 3, 1, "GE Revolution", "Alpha", Today.AddDays(-20), 12, 30);
        var row = new DraftRow(draft, Today);
        Assert.True(row.IsStale);
        Assert.Equal("edited 20 days ago", row.AgeText);
        Assert.Equal("Stale · edited 20 days ago", row.StaleText);
        Assert.Equal(30, row.Maximum);
        // DSH.12: the age counts from the last edit, not the test date.
        var edited = new DraftRow(draft with { LastEdited = Today.AddDays(-2).AddHours(15) }, Today);
        Assert.False(edited.IsStale);
        Assert.Equal("edited 2 days ago", edited.AgeText);

        var card = DashboardViewModel.Card(new DashboardChart(DashboardCharts.MostFailedTests, DashboardChartKind.Rows,
            [new ChartValue("Kerma", 3), new ChartValue("HVL", 1)], "None"));
        Assert.Equal("Most: Kerma, 3 of 4", card.Takeaway);
        Assert.All(card.Marks, m => Assert.False(m.CanOpen));
        Assert.Equal(ApplicationPageNames.FollowUps, DashboardViewModel.PageOf(DashboardCharts.FollowUpsBySeverity));
    }
}

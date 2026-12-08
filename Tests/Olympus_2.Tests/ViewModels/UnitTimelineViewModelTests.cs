using Avalonia.Headless.XUnit;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Unit Timeline dialog and the Site Workspace's Activity card that opens it.</summary>
public class UnitTimelineViewModelTests
{
    private static ActivityEvent Event(DateTime when, string what) =>
        new(when, what, "", "Neutral", LucideIconKind.Clock, new RelayCommand(() => { }));

    [AvaloniaFact]
    public void The_timeline_groups_by_year_and_a_chip_keeps_one_kind()
    {
        var events = new List<(TimelineKind, ActivityEvent)>
        {
            (TimelineKind.Test, Event(new DateTime(2025, 6, 1), "Annual survey")),
            (TimelineKind.Service, Event(new DateTime(2026, 2, 1), "Service call opened")),
            (TimelineKind.Test, Event(new DateTime(2026, 3, 1), "Test signed")),
            (TimelineKind.Unit, Event(new DateTime(2019, 1, 1), "Installed")),
        };

        var vm = new UnitTimelineViewModel(new DialogManager(), "Unit Timeline", "Room 3", events);

        Assert.Equal(new[] { "All (4)", "Unit (1)", "Tests (2)", "Service (1)" }, vm.Filters.Select(f => f.Label));
        Assert.True(vm.Filters[0].IsActive);
        Assert.Equal(new[] { "2026 (2)", "2025 (1)", "2019 (1)" }, vm.Years.Select(y => y.Title));
        Assert.Equal(new[] { "Test signed", "Service call opened" }, vm.Years[0].Events.Select(e => e.What));
        Assert.Equal("4 events since 2019", vm.CountText);

        vm.Filters.Single(f => f.Kind == TimelineKind.Test).Select.Execute(null);
        Assert.Equal(new[] { "2026 (1)", "2025 (1)" }, vm.Years.Select(y => y.Title));
        Assert.True(vm.Filters.Single(f => f.Kind == TimelineKind.Test).IsActive);

        vm.Filters[0].Select.Execute(null);
        Assert.Equal(3, vm.Years.Count);
        Assert.False(new UnitTimelineViewModel(new DialogManager(), "t", "h", Array.Empty<(TimelineKind, ActivityEvent)>()).HasEvents);
    }

    [AvaloniaFact]
    public void A_units_Activity_card_shows_service_calls_and_reports_and_offers_View_Timeline()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var site = TestingTestData.AddSite("Timeline Site");
        var unit = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", "TL-1", null);
        var session = TestingTestData.CompleteSession(unit, DateTime.Today.AddDays(-20));
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            TestManager.Sign(session.Id!.Value, "Dr Test", "DABR", DateTime.Today.AddDays(-10));
            ReportDeliveries.MarkSent(session.Id!.Value, DateTime.Today.AddDays(-5));
            ServiceCalls.Add(unit.id!.Value, DateTime.Today.AddDays(-3), null, "Siemens", "Tube arcing");

            var page = new SiteWorkspaceViewModel();
            DashboardDestination? asked = null;
            page.OpenElsewhere = d => asked = d;
            page.Show(site, unit.id);

            var activity = page.OverviewRight.Single(c => c.Title == "Activity");
            Assert.True(activity.HasViewAll);
            Assert.Equal("View Timeline", activity.ViewAllLabel);
            // Newest first (the unit was added to Olympus today, so its Added event leads).
            Assert.Equal(new[] { "Added to Olympus", "Service call opened · Siemens", "Report sent", "Test signed · Annual survey" },
                activity.Events.Take(4).Select(e => e.What));

            activity.Events[1].Go.Execute(null);   // a service call opens the unit's Service Log on the Equipment Manager
            Assert.Equal(new DashboardDestination(ApplicationPageNames.EquipmentManager, site, unit.id, DashboardDestination.ServiceLogTab), asked);

            page.OpenSiteCommand.Execute(null);   // a site's Activity card has no timeline: it spans every unit
            Assert.False(page.OverviewRight.Single(c => c.Title == "Activity").HasViewAll);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}

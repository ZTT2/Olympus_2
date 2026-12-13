using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Maps;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Maps;

/// <summary>Plan a Route on the Site Map (SWS.17): due counts, the suggested order, approximate miles and visit travel.</summary>
public class SiteMapRouteTests
{
    private static readonly DateTime Today = new(2026, 12, 8);

    private static User Physicist() => new() { UserId = 9001, Username = "phys", AccessLevel = AccessLevels.Physicist };

    private static SiteMapInput Input()
    {
        var sites = new[]
        {
            new Sites { SiteID = 1, Name = "Albany", Latitude = 42.65, Longitude = -73.75 },
            new Sites { SiteID = 2, Name = "Troy", Latitude = 42.73, Longitude = -73.69 },
            new Sites { SiteID = 3, Name = "Schenectady", Latitude = 42.81, Longitude = -73.94 },
        };
        var schedule = new[]
        {
            TestSchedule.Evaluate(new Units { id = 10, SiteID = 2, Modality = "CT", Make = "GE", Model = "A" }, new Dictionary<string, int> { ["CT"] = 12 }, Today),
            TestSchedule.Evaluate(new Units { id = 11, SiteID = 2, Modality = "CT", Make = "GE", Model = "B" }, new Dictionary<string, int> { ["CT"] = 12 }, Today),
        };
        return new SiteMapInput(sites, schedule, new Dictionary<int, WorkState> { [10] = WorkState.Overdue, [11] = WorkState.Overdue });
    }

    [Fact]
    public void A_pin_counts_its_due_units_and_route_miles_go_to_the_arriving_site()
    {
        var input = Input();
        var (pins, _) = SiteMap.Build(input.Sites, input.Schedule, input.Work);
        Assert.Equal(2, pins.Single(p => p.SiteId == 2).DueCount);
        Assert.Equal(0, pins.Single(p => p.SiteId == 1).DueCount);

        var plan = RouteOrder.Plan(pins.Select(p => new RouteStop(p.SiteId, p.Name, p.Latitude, p.Longitude)));
        var legs = RouteTravel.LegMiles(plan);
        Assert.Equal(2, legs.Count);
        Assert.DoesNotContain(legs, l => l.SiteId == plan.Order[0].Id);
        Assert.All(legs, l => Assert.True(l.Miles > 0));
        Assert.StartsWith("≈ ", RouteTravel.MilesText(16.09344));
        Assert.Contains("10 mi", RouteTravel.MilesText(16.09344));
    }

    [AvaloniaFact]
    public void Plan_a_Route_orders_the_ticked_sites_and_labels_the_distance_approximate()
    {
        var map = new SiteMapViewModel(new DialogManager(), Physicist(), Input, NoMapTiles.Instance, new Geocoder(FakeOsmServer.Offline()));
        Assert.False(map.IsPlanningRoute);
        map.IsPlanningRoute = true;
        Assert.Equal(3, map.RouteChoices.Count);
        Assert.Equal("Troy", map.RouteChoices[0].Name);   // most due first
        Assert.Equal("2 units due", map.RouteChoices[0].DueText);

        map.RouteChoices[0].IsPicked = true;
        Assert.False(map.HasRoute);
        map.RouteChoices[1].IsPicked = true;
        map.RouteChoices[2].IsPicked = true;
        Assert.True(map.HasRoute);
        Assert.Equal(2, map.RouteLegs.Count);
        Assert.StartsWith("Total ≈ ", map.RouteTotalText);
        Assert.Contains("straight-line", map.RouteEstimateNote);
    }

    [Fact]
    public void Recording_route_miles_fills_visit_travel_and_keeps_miles_already_recorded()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Physicist();
        try
        {
            var site = db.AddSiteAndUnit("First Site", "SN-1").Site;
            var second = db.AddSiteAndUnit("Second Site", "SN-2").Site;
            var thirdId = db.AddSiteAndUnit("Third Site", "SN-3").Site.SiteID!.Value;
            VisitTravel.Save(thirdId, Today, new VisitTravelInput(null, null, 99, 30, "Real odometer"));
            var plan = RouteOrder.Plan([
                new RouteStop(site.SiteID!.Value, "First", 42.65, -73.75),
                new RouteStop(second.SiteID!.Value, "Second", 42.73, -73.69),
                new RouteStop(thirdId, "Third", 42.81, -73.94)
            ], keepFirst: true);
            var result = RouteTravel.Record(plan, Today);

            Assert.Equal(new RouteTravelResult(1, 1), result);
            Assert.True(VisitTravel.ForVisit(second.SiteID.Value, Today)!.Miles > 0);
            Assert.Equal(99, VisitTravel.ForVisit(thirdId, Today)!.Miles);
            Assert.Null(VisitTravel.ForVisit(site.SiteID.Value, Today));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}

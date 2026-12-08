using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Maps;

/// <summary>The Site Map's pins (colour, tooltip, filters) and a site's location fields, without a database.</summary>
public class SiteMapTests
{
    [Theory]
    [InlineData(WorkState.Overdue, PinTone.Error)]
    [InlineData(WorkState.AwaitingRetest, PinTone.Error)]
    [InlineData(WorkState.AwaitingService, PinTone.Error)]
    [InlineData(WorkState.DueSoon, PinTone.Warning)]
    [InlineData(WorkState.Scheduled, PinTone.Warning)]
    [InlineData(WorkState.BeingTested, PinTone.Warning)]
    [InlineData(WorkState.ReportBeingFinalized, PinTone.Warning)]
    [InlineData(WorkState.Done, PinTone.Success)]
    [InlineData(WorkState.ReportSent, PinTone.Success)]
    [InlineData(WorkState.NotScheduled, PinTone.Muted)]
    public void Each_work_state_has_a_pin_colour(WorkState state, PinTone tone)
    {
        Assert.Equal(tone, SiteMap.ToneOf(state));
    }

    [Fact]
    public void A_site_takes_the_colour_of_its_worst_unit()
    {
        Assert.Equal(PinTone.Error, SiteMap.ToneOf(new[] { WorkState.Done, WorkState.Overdue, WorkState.DueSoon }));
        Assert.Equal(PinTone.Warning, SiteMap.ToneOf(new[] { WorkState.Done, WorkState.Scheduled }));
        Assert.Equal(PinTone.Success, SiteMap.ToneOf(new[] { WorkState.Done, WorkState.NotScheduled }));
        Assert.Equal(PinTone.Muted, SiteMap.ToneOf(Array.Empty<WorkState>()));
    }

    private static readonly DateTime Today = new(2026, 12, 8);

    private static DueItem Due(int unitId, int siteId, DateTime? lastTested, string? owner) =>
        TestSchedule.Evaluate(new Units { id = unitId, SiteID = siteId, Modality = "CT", Make = "GE", Model = "M" + unitId, Owner = owner, LastTested = lastTested },
            new Dictionary<string, int> { ["CT"] = 12 }, Today);

    [Fact]
    public void Build_puts_sites_with_coordinates_on_the_map_and_lists_the_others()
    {
        var sites = new[]
        {
            new Sites { SiteID = 1, Name = "North Clinic", City = "Albany", State = "NY", Latitude = 42.65, Longitude = -73.75, Owner = "Pat" },
            new Sites { SiteID = 2, Name = "South Clinic", AddressLine1 = "1 Main St", City = "Trenton", State = "NJ", ZIP = "08608" },
        };
        var schedule = new[]
        {
            Due(10, 1, null, "Sam"),                                    // never tested: overdue
            Due(11, 1, Today.AddMonths(-2), null),                      // done
            Due(20, 2, Today.AddMonths(-2), "Sam"),
        };
        var work = new Dictionary<int, WorkState> { [10] = WorkState.Overdue, [11] = WorkState.Done, [20] = WorkState.Done };

        var (pins, missing) = SiteMap.Build(sites, schedule, work);

        var pin = Assert.Single(pins);
        Assert.Equal(1, pin.SiteId);
        Assert.Equal(PinTone.Error, pin.Tone);
        Assert.Equal(new[] { "Pat", "Sam" }, pin.Physicists);
        Assert.True(pin.NeedsVisitSoon);
        Assert.Contains("North Clinic", pin.Tooltip);
        Assert.Contains("Albany, NY", pin.Tooltip);
        Assert.Contains("1 overdue · 1 done", pin.Tooltip);

        var other = Assert.Single(missing);
        Assert.Equal("South Clinic", other.Name);
        Assert.Equal("1 Main St, Trenton, NJ 08608, USA", other.AddressText);
        Assert.False(other.NeedsVisitSoon);

        Assert.Equal(new[] { SiteMap.AllPhysicists, "Pat", "Sam" }, SiteMap.PhysicistChoices(pins, missing));
    }

    [Fact]
    public void A_site_with_no_units_is_a_muted_pin()
    {
        var (pins, _) = SiteMap.Build(new[] { new Sites { SiteID = 1, Name = "Empty", Latitude = 1, Longitude = 2 } },
            Array.Empty<DueItem>(), new Dictionary<int, WorkState>());
        Assert.Equal(PinTone.Muted, Assert.Single(pins).Tone);
        Assert.Contains("No units in use", pins[0].Tooltip);
    }

    [Theory]
    [InlineData(null, false, true)]
    [InlineData(SiteMap.AllPhysicists, false, true)]
    [InlineData("pat", false, true)]                // names compare without case
    [InlineData("Lee", false, false)]
    [InlineData("Pat", true, false)]                 // nothing due within 30 days
    public void The_filters_pick_the_physicist_and_what_is_due_soon(string? physicist, bool dueWithin30, bool passes)
    {
        Assert.Equal(passes, SiteMap.Passes(new[] { "Pat", "Sam" }, needsVisitSoon: false, physicist, dueWithin30));
    }

    [Fact]
    public void Due_within_30_days_keeps_a_site_that_needs_a_visit()
    {
        Assert.True(SiteMap.Passes(new[] { "Pat" }, needsVisitSoon: true, SiteMap.AllPhysicists, dueWithin30Days: true));
    }

    [Theory]
    [InlineData("", "", null, null, null)]
    [InlineData(" 40.5 ", "-74.25", 40.5, -74.25, null)]
    [InlineData("40.5", "", null, null, SiteLocation.BothOrNeither)]
    [InlineData("", "-74", null, null, SiteLocation.BothOrNeither)]
    [InlineData("91", "0", null, null, SiteLocation.LatitudeProblem)]
    [InlineData("north", "0", null, null, SiteLocation.LatitudeProblem)]
    [InlineData("10", "181", null, null, SiteLocation.LongitudeProblem)]
    public void The_location_fields_read_both_coordinates_or_neither(string lat, string lon, double? expectedLat, double? expectedLon, string? problem)
    {
        var read = SiteLocation.Read(lat, lon);
        Assert.Equal(expectedLat, read.Latitude);
        Assert.Equal(expectedLon, read.Longitude);
        Assert.Equal(problem, read.Problem);
    }

    [Fact]
    public void The_address_sent_is_the_sites_address_only()
    {
        Assert.Equal("1 Main St, Suite 2, Albany, NY 12207, USA", SiteLocation.Address("1 Main St", "Suite 2", "Albany", "NY", "12207"));
        Assert.Equal("Albany, NY, USA", SiteLocation.Address(null, " ", "Albany", "NY", null));
        Assert.Equal(string.Empty, SiteLocation.Address(null, null, null, "NY", "12207"));
        Assert.Equal("40.712728", SiteLocation.Text(40.7127281));
        Assert.Null(SiteLocation.Text(null));
    }
}

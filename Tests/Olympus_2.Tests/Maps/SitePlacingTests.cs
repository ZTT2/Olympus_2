using Olympus_2.Models;

namespace Olympus_2.Tests.Maps;

/// <summary>Where the map starts when a site is placed: near the sites of its city, else of its state, else where it is.</summary>
public class SitePlacingTests
{
    private static Sites Site(int id, string? city, string? state, double? latitude = null, double? longitude = null) =>
        new() { SiteID = id, Name = $"Site {id}", City = city, State = state, Latitude = latitude, Longitude = longitude };

    private static readonly Sites[] All =
    [
        Site(1, "Seattle", "WA", 47.6, -122.3), Site(2, "Spokane", "WA", 47.7, -117.4), Site(3, "Anchorage", "AK", 61.2, -149.9),
        Site(4, "Seattle", "WA"), Site(5, "Portland", "ME", 43.7, -70.3)
    ];

    [Fact]
    public void Same_city_first_then_same_state_then_the_view_stays()
    {
        var (places, zoom) = SitePlacing.StartNear(Site(9, " seattle ", "wa"), All)!.Value;
        Assert.Equal((47.6, -122.3), Assert.Single(places));
        Assert.Equal(SitePlacing.CityZoom, zoom);

        (places, zoom) = SitePlacing.StartNear(Site(9, "Tacoma", "WA"), All)!.Value;
        Assert.Equal(2, places.Count);
        Assert.Equal(SitePlacing.StateZoom, zoom);

        Assert.Equal(SitePlacing.StateZoom, SitePlacing.StartNear(Site(9, null, "AK"), All)!.Value.MaxZoom);
        Assert.Null(SitePlacing.StartNear(Site(9, "Portland", "OR"), All));      // another Portland
        Assert.Null(SitePlacing.StartNear(Site(9, "Seattle", null), All));
        Assert.Null(SitePlacing.StartNear(Site(3, "Anchorage", "AK"), All));     // not near itself
    }
}

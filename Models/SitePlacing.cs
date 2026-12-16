using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>
/// Where the Site Map starts when a site without a location is placed (glossary: Placing mode): the sites already on the map in
/// the same city, else in the same state. Only stored records are read; no address is sent anywhere. Pure.
/// </summary>
public static class SitePlacing
{
    /// <summary>The largest zoom for a start at the same city's sites (a town) and at the same state's.</summary>
    public const double CityZoom = 13;
    public const double StateZoom = 9;

    /// <summary>The places to start near and the largest zoom for them; null when no site of the same city or state has a location.</summary>
    public static (IReadOnlyList<(double Latitude, double Longitude)> Places, double MaxZoom)? StartNear(Sites site, IEnumerable<Sites> sites)
    {
        if (string.IsNullOrWhiteSpace(site.State)) return null;
        var sameState = sites.Where(s => s.HasLocation && s.SiteID != site.SiteID && Same(s.State, site.State)).ToList();
        var sameCity = sameState.Where(s => Same(s.City, site.City)).ToList();
        var near = sameCity.Count > 0 ? sameCity : sameState;
        if (near.Count == 0) return null;
        return (near.Select(s => (s.Latitude!.Value, s.Longitude!.Value)).ToList(), sameCity.Count > 0 ? CityZoom : StateZoom);
    }

    private static bool Same(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && string.Equals(a.Trim(), b?.Trim(), StringComparison.CurrentCultureIgnoreCase);
}

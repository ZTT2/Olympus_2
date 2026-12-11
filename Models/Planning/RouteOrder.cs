using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Planning;

/// <summary>A place to visit on a route: an ID the caller knows it by, a name, and its location (null when the site has none).</summary>
public sealed record RouteStop(int Id, string Name, double? Latitude, double? Longitude)
{
    public bool HasLocation => Latitude is not null && Longitude is not null;
}

/// <summary>One leg of a route: from a stop to the next, with the estimated road distance.</summary>
public sealed record RouteLeg(RouteStop From, RouteStop To, double Kilometres);

/// <summary>A suggested order of stops, its legs and the stops that have no location (kept at the end, in their order).</summary>
public sealed record RoutePlan(IReadOnlyList<RouteStop> Order, IReadOnlyList<RouteLeg> Legs, IReadOnlyList<RouteStop> WithoutLocation)
{
    public double TotalKilometres => Legs.Sum(l => l.Kilometres);

    /// <summary>"Providence → Warwick → Cranston · 42 km".</summary>
    public string Text => Order.Count == 0 ? "No stops"
        : string.Join(" → ", Order.Select(s => s.Name)) + (Legs.Count > 0 ? $" · {RouteOrder.KilometresText(TotalKilometres)}" : "");
}

/// <summary>
/// Route order and distance between sites (shared block #15; the Boards planning lane is the first user, the Site Workspace will
/// reuse it). Uses the sites' own latitude and longitude (the Site Map's, <see cref="SiteLocation"/>), no map service: the
/// distance is the great-circle distance times <see cref="RoadFactor"/>, and the order is nearest-next from the first stop,
/// then improved by swapping legs (2-opt) while that makes the route shorter.
/// </summary>
public static class RouteOrder
{
    /// <summary>Roads are longer than the straight line; this factor makes the estimate closer to a road distance.</summary>
    public const double RoadFactor = 1.3;

    private const double EarthRadiusKm = 6371.0;

    /// <summary>The estimated road distance between two locations, in kilometres.</summary>
    public static double Kilometres(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a))) * RoadFactor;
    }

    public static double Kilometres(RouteStop from, RouteStop to) =>
        from.HasLocation && to.HasLocation ? Kilometres(from.Latitude!.Value, from.Longitude!.Value, to.Latitude!.Value, to.Longitude!.Value) : 0;

    /// <summary>
    /// The suggested order of <paramref name="stops"/> (one per site; repeats are dropped). With <paramref name="keepFirst"/> the
    /// first stop stays first (the start of the day); otherwise the route starts at the stop that gives the shortest route.
    /// </summary>
    public static RoutePlan Plan(IEnumerable<RouteStop> stops, bool keepFirst = false)
    {
        var unique = stops.GroupBy(s => s.Id).Select(g => g.First()).ToList();
        var located = unique.Where(s => s.HasLocation).ToList();
        var missing = unique.Where(s => !s.HasLocation).ToList();
        if (located.Count <= 1) return new RoutePlan(located.Concat(missing).ToList(), Array.Empty<RouteLeg>(), missing);

        var starts = keepFirst ? new[] { located[0] } : located.ToArray();
        List<RouteStop>? best = null;
        foreach (var start in starts)
        {
            var route = Improve(NearestNext(start, located), fixedFirst: true);
            if (best is null || Length(route) < Length(best) - 1e-9) best = route;
        }

        var chosen = best!;
        var legs = chosen.Zip(chosen.Skip(1), (a, b) => new RouteLeg(a, b, Kilometres(a, b))).ToList();
        return new RoutePlan(chosen.Concat(missing).ToList(), legs, missing);
    }

    /// <summary>"42 km".</summary>
    public static string KilometresText(double km) => $"{Math.Round(km).ToString("0", CultureInfo.CurrentCulture)} km";

    public static double Length(IReadOnlyList<RouteStop> route)
    {
        var total = 0.0;
        for (var i = 1; i < route.Count; i++) total += Kilometres(route[i - 1], route[i]);
        return total;
    }

    private static List<RouteStop> NearestNext(RouteStop start, IReadOnlyCollection<RouteStop> stops)
    {
        var route = new List<RouteStop> { start };
        var left = stops.Where(s => s != start).ToList();
        while (left.Count > 0)
        {
            var next = left.OrderBy(s => Kilometres(route[^1], s)).ThenBy(s => s.Id).First();
            route.Add(next);
            left.Remove(next);
        }

        return route;
    }

    /// <summary>2-opt on an open route: reverse a stretch while that makes the route shorter (a few passes at most).</summary>
    private static List<RouteStop> Improve(List<RouteStop> route, bool fixedFirst)
    {
        var from = fixedFirst ? 1 : 0;
        for (var pass = 0; pass < 20; pass++)
        {
            var better = false;
            for (var i = from; i < route.Count - 1; i++)
            for (var j = i + 1; j < route.Count; j++)
            {
                var candidate = route.Take(i).Concat(route.Skip(i).Take(j - i + 1).Reverse()).Concat(route.Skip(j + 1)).ToList();
                if (Length(candidate) < Length(route) - 1e-9)
                {
                    route = candidate;
                    better = true;
                }
            }

            if (!better) break;
        }

        return route;
    }
}

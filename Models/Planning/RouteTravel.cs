using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Planning;

/// <summary>What Add Miles to Visit Travel did: the sites given miles, and those skipped because they already had travel recorded.</summary>
public sealed record RouteTravelResult(int Recorded, int Skipped);

/// <summary>
/// A planned route's approximate mileage fed to visit travel (SWS.17, Site Map › Plan a Route): each leg's estimated miles go to the
/// visit travel of the site the leg arrives at, on the route's day. The distance is <see cref="RouteOrder"/>'s straight-line
/// (great-circle) estimate times its road factor, never a road route: on screen it is always labelled approximate.
/// </summary>
public static class RouteTravel
{
    public const double KilometresPerMile = 1.609344;

    /// <summary>What is approximate, for the label beside every figure.</summary>
    public const string EstimateNote = "Approximate: straight-line distance × 1.3, not a road route.";

    public static double Miles(double kilometres) => kilometres / KilometresPerMile;

    /// <summary>"≈ 27 mi (43 km)".</summary>
    public static string MilesText(double kilometres) =>
        $"≈ {Math.Round(Miles(kilometres)).ToString("0", CultureInfo.CurrentCulture)} mi ({RouteOrder.KilometresText(kilometres)})";

    /// <summary>The miles of each leg, for the site the leg arrives at (one decimal); the first stop gets none.</summary>
    public static List<(int SiteId, double Miles)> LegMiles(RoutePlan plan) =>
        plan.Legs.Select(l => (l.To.Id, Math.Round(Miles(l.Kilometres), 1))).ToList();

    /// <summary>
    /// Writes each leg's miles to the arriving site's visit travel on <paramref name="day"/>. A site whose visit already has miles or
    /// odometer readings is left as it is (skipped); other fields (travel time, notes) are kept. Needs edit rights (throws otherwise).
    /// </summary>
    public static RouteTravelResult Record(RoutePlan plan, DateTime day)
    {
        var recorded = 0;
        var skipped = 0;
        foreach (var (siteId, miles) in LegMiles(plan))
        {
            var existing = VisitTravel.ForVisit(siteId, day);
            if (existing is { } e && (e.Miles is not null || e.StartOdometer is not null || e.EndOdometer is not null))
            {
                skipped++;
                continue;
            }

            var notes = existing?.Notes ?? "Miles estimated from the Site Map route (straight-line × 1.3).";
            VisitTravel.Save(siteId, day, new VisitTravelInput(null, null, miles, existing?.TravelMinutes, notes));
            recorded++;
        }

        return new RouteTravelResult(recorded, skipped);
    }
}

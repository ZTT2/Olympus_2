using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>One line of the approval readiness checklist: what was checked, and whether it is met.</summary>
public sealed record ReadinessItem(string Text, bool Ok);

/// <summary>
/// The approval readiness checklist of a shielding design (SHD.06): before a design moves to In Review or Approved, every area
/// has T and P, every barrier has a source (or a distance), every barrier is calculated, and a traced drawing has its scale set.
/// The editor lists the gaps; it does not refuse the status. Pure.
/// </summary>
public static class ShieldingApprovalReadiness
{
    /// <summary>The statuses the checklist is shown for.</summary>
    public static bool AppliesTo(string? status) => status is "In Review" or "Approved";

    /// <summary>
    /// The checklist: the passed checks as one line each, then one line per gap (naming the barrier or area). An outside design
    /// is not calculated here, so it is checked for its specification only.
    /// </summary>
    public static List<ReadinessItem> Check(ShieldingDesign design, FloorplanModel? plan, bool hasDrawing)
    {
        var items = new List<ReadinessItem>();
        var barriers = design.Barriers;
        if (barriers.Count == 0)
        {
            items.Add(new ReadinessItem("No barriers yet: draw walls or add barrier rows", false));
            return items;
        }

        if (design.IsOutside)
        {
            var unspecified = barriers.Where(b => string.IsNullOrWhiteSpace(b.SpecifiedThickness) && string.IsNullOrWhiteSpace(b.RequiredByDesigner)).ToList();
            items.Add(unspecified.Count == 0
                ? new ReadinessItem("Every barrier has the designer's specification", true)
                : new ReadinessItem("No specification: " + Names(unspecified), false));
            return items;
        }

        // Areas: every floorplan area has an occupancy factor (P follows its Controlled flag), every barrier T and P.
        var badZones = plan?.Zones.Where(z => !(z.Occupancy > 0 && z.Occupancy <= 1)).ToList() ?? new List<FloorplanZone>();
        var noTp = barriers.Where(b => b.OccupancyFactor is not > 0 || b.DesignGoal is not > 0).ToList();
        if (badZones.Count == 0 && noTp.Count == 0) items.Add(new ReadinessItem("All areas have T and P", true));
        foreach (var z in badZones) items.Add(new ReadinessItem($"Area {Label(z.Name, "unnamed")}: occupancy T must be above 0 and at most 1", false));
        if (noTp.Count > 0) items.Add(new ReadinessItem("No T or P: " + Names(noTp), false));

        // Sources: a floorplan wall needs at least one source on the plan; a hand-entered row its own distance.
        var noSource = new List<ShieldingBarrier>();
        foreach (var b in barriers)
        {
            var wall = b.WallId is { } id ? plan?.Walls.FirstOrDefault(w => w.Id == id) : null;
            var hasSource = wall is not null ? plan!.IncludedSources(wall).Count > 0 : b.Distance is > 0;
            if (!hasSource) noSource.Add(b);
        }

        items.Add(noSource.Count == 0
            ? new ReadinessItem("Every barrier has a source", true)
            : new ReadinessItem("No source selected: " + Names(noSource), false));

        var notCalculated = barriers.Where(b => b.RequiredThickness is null).ToList();
        items.Add(notCalculated.Count == 0
            ? new ReadinessItem("Every barrier is calculated", true)
            : new ReadinessItem("Not calculated: " + Names(notCalculated), false));

        if (hasDrawing)
            items.Add(plan?.ScaleSet == true
                ? new ReadinessItem("Scale set", true)
                : new ReadinessItem("Scale not set: use Set Scale on the imported drawing", false));

        return items;
    }

    /// <summary>The number of gaps.</summary>
    public static int Gaps(IEnumerable<ReadinessItem> items) => items.Count(i => !i.Ok);

    private static string Label(string? name, string fallback) => string.IsNullOrWhiteSpace(name) ? fallback : name.Trim();

    private static string Names(IReadOnlyList<ShieldingBarrier> barriers)
    {
        var names = barriers.Select(b => Label(b.Name, "unnamed barrier")).ToList();
        return names.Count <= 4 ? string.Join(", ", names) : string.Join(", ", names.Take(4)) + $" and {names.Count - 4} more";
    }
}

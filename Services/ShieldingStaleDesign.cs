using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// Stale design after a unit swap (SHD.16). A design belongs to the unit it was made for. When that unit is retired and replaced by
/// another, the design needs review: this lists what the new unit changes and which barriers rest on those assumptions. Worked out
/// on the fly from <c>Units.ReplacedByUnitID</c>, so nothing new is stored. Pure.
/// </summary>
public static class ShieldingStaleDesign
{
    /// <summary>The reasons the design no longer fits <paramref name="replacement"/>; empty when nothing changed.</summary>
    public static List<string> Reasons(ShieldingDesign design, Units designed, Units replacement)
    {
        var reasons = new List<string>();
        static string Same(string? s) => s?.Trim().ToUpperInvariant() ?? "";
        if (Same(designed.Modality) != Same(replacement.Modality))
            reasons.Add($"Modality changed from {designed.Modality} to {replacement.Modality}: the calculation method may change.");
        if (Same(designed.Make) != Same(replacement.Make) || Same(designed.Model) != Same(replacement.Model))
        {
            var model = $"{replacement.Make} {replacement.Model}".Trim();
            if (design.IsCt)
                reasons.Add($"New scanner ({model}): head and body DLP and the workload came from the old one.");
            else if (design.BeamKvp is not null || design.TubeOutput is not null)
                reasons.Add($"New unit ({model}): the beam kVp and tube output in the design came from the old one.");
            else
                reasons.Add($"New unit ({model}): check the workload and the use factors.");
        }

        if (!string.IsNullOrWhiteSpace(replacement.Room) && Same(replacement.Room) != Same(designed.Room))
            reasons.Add($"The new unit is in room {replacement.Room.Trim()}, not {designed.Room?.Trim() ?? "the same room"}.");
        return reasons;
    }

    /// <summary>The barriers whose required lead rests on the changed assumptions: all of them for CT or a modality change, else the primary ones.</summary>
    public static List<string> AffectedBarriers(ShieldingDesign design, Units designed, Units replacement)
    {
        var all = string.Equals(designed.Modality?.Trim(), replacement.Modality?.Trim(), StringComparison.OrdinalIgnoreCase) is false || design.IsCt;
        return design.Barriers
            .Where(b => all || (b.BarrierType?.Contains("Primary", StringComparison.OrdinalIgnoreCase) ?? false))
            .Select(b => b.Name?.Trim())
            .OfType<string>()
            .Where(n => n.Length > 0)
            .ToList();
    }

    /// <summary>The banner text for the design of a replaced unit, or null when the unit is not replaced.</summary>
    public static string? Notice(ShieldingDesign design, Units designed, Units? replacement)
    {
        if (designed.ReplacedByUnitID is null || replacement is null) return null;
        var model = $"{replacement.Make} {replacement.Model}".Trim();
        var reasons = Reasons(design, designed, replacement);
        var barriers = AffectedBarriers(design, designed, replacement);
        var text = $"Needs review: this unit was replaced by {model}" +
                   (designed.RetiredDate is { } d ? $" on {d:d}" : "") + ".";
        if (reasons.Count > 0) text += " " + string.Join(" ", reasons);
        if (barriers.Count > 0) text += " Check " + string.Join(", ", barriers) + ".";
        return text + " Use Duplicate design… to copy it to the new unit.";
    }
}

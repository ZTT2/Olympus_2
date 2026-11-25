using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

/// <summary>
/// An Approved nuclear medicine design, or a Complete or Signed check-source verification, that uses a nuclide whose values
/// the tolerant radionuclide-data.json reader changed (A14-22). <see cref="VerificationId"/> is null for a design.
/// </summary>
public sealed record RadionuclideDataReviewEntry(
    int DesignId,
    int? VerificationId,
    DateTime? Date,
    string? Status,
    IReadOnlyList<RadionuclideDataChange> Changes);

/// <summary>
/// The lead-equivalent review list's "Radionuclide data file now read" section (A14-22): Approved NM designs whose sources,
/// and Complete or Signed verifications whose check source, use an affected nuclide (<see cref="RadionuclideDataService.AffectedNuclides"/>,
/// computed from the file the app loaded, never stored). Read-only: nothing is recalculated, re-evaluated or written.
/// </summary>
public static class RadionuclideDataReview
{
    /// <summary>The review list's section and reason.</summary>
    public const string Reason = "Radionuclide data file now read";

    private const string ApprovedStatus = "Approved";

    /// <summary>The changes of the nuclides in <paramref name="nuclides"/> that the file changed.</summary>
    internal static List<RadionuclideDataChange> ChangesFor(IEnumerable<string?> nuclides, IReadOnlyList<RadionuclideDataChange> changes)
    {
        var used = nuclides.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return changes.Where(c => used.Contains(c.Nuclide)).ToList();
    }

    /// <summary>Every listed design and verification, designs first, each in design id order. Empty when no nuclide changed.</summary>
    public static List<RadionuclideDataReviewEntry> Scan()
    {
        var changes = RadionuclideDataService.FileStatus.Changes;
        var entries = new List<RadionuclideDataReviewEntry>();
        if (changes.Count == 0) return entries;

        var designs = ShieldingManager.GetDesignCountsByUnit().Keys.Order()
            .SelectMany(unitId => ShieldingManager.GetDesignsForUnit(unitId))
            .Where(d => d.DesignID is not null)
            .OrderBy(d => d.DesignID)
            .ToList();
        var skipped = 0;
        foreach (var d in designs.Where(d => d.IsNm && string.Equals(d.Status, ApprovedStatus, StringComparison.Ordinal)))
        {
            // A design whose floorplan can't be read (not JSON, or no source list) is skipped, never the whole list.
            if (SourceNuclides(d) is not { } nuclides)
            {
                skipped++;
                continue;
            }

            var used = ChangesFor(nuclides, changes);
            if (used.Count > 0) entries.Add(new RadionuclideDataReviewEntry(d.DesignID!.Value, null, null, d.Status, used));
        }

        if (skipped > 0)
            LogService.Warn($"Radionuclide data review: {skipped} approved nuclear medicine design(s) skipped; their floorplan could not be read.");

        foreach (var d in designs)
        foreach (var v in ShieldingVerificationManager.GetForDesign(d.DesignID!.Value).Where(v => v is { IsComplete: true, IsCheckSource: true, Id: not null }))
        {
            var used = ChangesFor([v.SourceNuclide], changes);
            if (used.Count > 0) entries.Add(new RadionuclideDataReviewEntry(d.DesignID.Value, v.Id, v.Date, v.Status, used));
        }

        return entries;
    }

    /// <summary>The nuclides of a design's floorplan sources, or null when the floorplan can't be read.</summary>
    private static List<string?>? SourceNuclides(ShieldingDesign design)
    {
        if (!string.IsNullOrWhiteSpace(design.FloorplanData))
        {
            try
            {
                using var _ = JsonDocument.Parse(design.FloorplanData);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        var sources = FloorplanModel.FromJson(design.FloorplanData).Sources;
        return sources?.Select(s => s?.Nuclide).ToList();
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>A unit that uses a reference model, as the Resources page lists it: the site, the unit's own label and whether it is retired.</summary>
public sealed record LinkedUnitRef(int UnitId, int SiteId, string SiteName, string UnitLabel, bool IsRetired = false);

/// <summary>
/// Which units use each reference model (its linked units, and unlinked units of the same make and model, as
/// <see cref="PerformanceAverages.FindUnits"/> counts them) and how many units have each catalogue entry fitted. Read
/// once per load of the Resources page (two queries and the fitted counts) instead of once per row. Only units at sites
/// the signed-in account may see are listed.
/// </summary>
public sealed class ReferenceUsage
{
    private readonly IReadOnlyDictionary<int, int> _fitted;

    // Built once: a grid's Units column and the Library's search ask for every model, so a call is a lookup, not a scan.
    private readonly Dictionary<int, List<LinkedUnitRef>> _byReferenceModel = new();
    private readonly Dictionary<(string Group, string Make, string Model), List<LinkedUnitRef>> _unlinked = new();

    public ReferenceUsage(IReadOnlyList<(Units Unit, string? Group, string SiteName)> units, IReadOnlyDictionary<int, int> fitted)
    {
        _fitted = fitted;
        foreach (var (unit, group, siteName) in units)
        {
            var unitRef = new LinkedUnitRef(unit.id!.Value, unit.SiteID!.Value, siteName, UnitLabel(unit),
                UnitServiceStatus.IsRetired(unit.ServiceStatus));
            if (unit.ReferenceModelID is { } id)
                Add(_byReferenceModel, id, unitRef);
            else if (group is not null && Key(group, unit.Make, unit.Model) is { } key)
                Add(_unlinked, key, unitRef);
        }
    }

    private static void Add<TKey>(Dictionary<TKey, List<LinkedUnitRef>> map, TKey key, LinkedUnitRef unit) where TKey : notnull
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = new List<LinkedUnitRef>();
        list.Add(unit);
    }

    /// <summary>Group, make and model, trimmed and lower case; null without a make or a model.</summary>
    private static (string, string, string)? Key(string group, string? make, string? model) =>
        string.IsNullOrWhiteSpace(make) || string.IsNullOrWhiteSpace(model)
            ? null
            : (group.ToLowerInvariant(), make.Trim().ToLowerInvariant(), model.Trim().ToLowerInvariant());

    /// <summary>No units and nothing fitted (before the first load, or after a failed one).</summary>
    public static ReferenceUsage Empty { get; } = new(Array.Empty<(Units, string?, string)>(), new Dictionary<int, int>());

    /// <summary>
    /// Reads the units, their sites and the fitted counts. <paramref name="visibleSiteIds"/> limits the units to those
    /// sites (null: every site, as <see cref="ClientAccess.VisibleSiteIds"/> gives an administrator or physicist).
    /// </summary>
    public static ReferenceUsage Load(IReadOnlySet<int>? visibleSiteIds)
    {
        var sites = EquipmentManager.GetSites()
            .Where(s => s.SiteID is not null)
            .GroupBy(s => s.SiteID!.Value)
            .ToDictionary(g => g.Key, g => g.First().Name ?? g.First().FacilityName ?? $"Site {g.Key}");
        var units = EquipmentManager.GetUnits()
            .Where(u => u.id is not null && u.SiteID is { } site && (visibleSiteIds is null || visibleSiteIds.Contains(site)))
            .Select(u => (u, ModalityGroup.ForModality(u.Modality)?.Name, sites.TryGetValue(u.SiteID!.Value, out var name) ? name : $"Site {u.SiteID}"))
            .ToList();
        return new ReferenceUsage(units, ReferenceComponents.CountFittedByComponent());
    }

    /// <summary>The units that use <paramref name="model"/>, by site name, then unit label.</summary>
    public IReadOnlyList<LinkedUnitRef> UnitsOf(ReferenceModel model)
    {
        var linked = model.Id is { } id && _byReferenceModel.TryGetValue(id, out var byId) ? byId : null;
        var same = Key(model.Modality, model.Make, model.Model) is { } key && _unlinked.TryGetValue(key, out var byName) ? byName : null;
        if (linked is null && same is null) return Array.Empty<LinkedUnitRef>();
        return (linked ?? Enumerable.Empty<LinkedUnitRef>()).Concat(same ?? Enumerable.Empty<LinkedUnitRef>())
            .OrderBy(u => u.SiteName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(u => u.UnitLabel, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>How many units <see cref="UnitsOf"/> lists, without building the list (a grid column).</summary>
    public int CountOf(ReferenceModel model) =>
        (model.Id is { } id && _byReferenceModel.TryGetValue(id, out var byId) ? byId.Count : 0) +
        (Key(model.Modality, model.Make, model.Model) is { } key && _unlinked.TryGetValue(key, out var byName) ? byName.Count : 0);

    /// <summary>How many units have this catalogue entry fitted (at any site: a count names no site).</summary>
    public int FittedCount(ReferenceComponent component) =>
        component.Id is { } id && _fitted.TryGetValue(id, out var count) ? count : 0;

    /// <summary>"Room 2 · DEMO-XR-014": the unit's room and local ID, else its department, else its make and model.</summary>
    private static string UnitLabel(Units unit)
    {
        var parts = new[] { unit.Room, unit.LocalID }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()).ToList();
        if (parts.Count > 0) return string.Join(" · ", parts);
        return string.IsNullOrWhiteSpace(unit.Department) ? Units.MakeModelLabel(unit) : unit.Department.Trim();
    }
}

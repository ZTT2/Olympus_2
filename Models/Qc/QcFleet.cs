using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Qc;

/// <summary>One unit that a checklist could be copied to (QC.05): how many checks would be added and how many it has already.</summary>
public sealed record QcCopyTarget(Units Unit, string Label, IReadOnlyList<QcCheck> ToAdd, int Existing, bool SameFamily)
{
    /// <summary>"12 checks added", "9 added, 3 exist", "All 12 exist", "Different model".</summary>
    public string Text => !SameFamily ? "Different model"
        : ToAdd.Count == 0 ? $"All {Existing} exist"
        : Existing == 0 ? $"{ToAdd.Count.Plural("check")} added"
        : $"{ToAdd.Count} added, {Existing} exist";
}

/// <summary>
/// The QC of units of one model family (same make and model, every site): the same check on similar units (QC.04), copying a
/// checklist to them (QC.05). Checks are matched by name, ignoring case.
/// </summary>
public static class QcFleet
{
    /// <summary>The make and model that make a model family ("ge|revolution evo"), or null when either is blank.</summary>
    public static string? FamilyKey(Units unit) =>
        string.IsNullOrWhiteSpace(unit.Make) || string.IsNullOrWhiteSpace(unit.Model)
            ? null
            : $"{unit.Make.Trim().ToLowerInvariant()}|{unit.Model.Trim().ToLowerInvariant()}";

    /// <summary>"CT 1 · North Clinic": the unit's own label (local ID, room, else make and model) and its site.</summary>
    public static string Label(Units unit, string? siteName)
    {
        var own = unit.LocalID.NullIfBlank() ?? unit.Room.NullIfBlank() ?? Units.MakeModelLabel(unit);
        return string.IsNullOrWhiteSpace(siteName) ? own : $"{own} · {siteName}";
    }

    private static string NameKey(string name) => name.Trim().ToLowerInvariant();

    /// <summary>
    /// Units whose mean is an outlier among the family (QC.04): more than two standard deviations of the others' values away
    /// from the others' mean. Each unit needs at least three values; the others together at least five.
    /// </summary>
    public static HashSet<string> Outliers(IReadOnlyDictionary<string, IReadOnlyList<double>> valuesByUnit)
    {
        var outliers = new HashSet<string>();
        foreach (var (unit, values) in valuesByUnit)
        {
            if (values.Count < 3) continue;
            var others = valuesByUnit.Where(kv => kv.Key != unit).SelectMany(kv => kv.Value).ToList();
            if (others.Count < 5) continue;
            var mean = others.Average();
            var sd = Math.Sqrt(others.Sum(v => (v - mean) * (v - mean)) / (others.Count - 1));
            if (sd < 1e-9) sd = 1e-9;
            if (Math.Abs(values.Average() - mean) > 2 * sd) outliers.Add(unit);
        }

        return outliers;
    }

    /// <summary>
    /// The same check (by name) on the unit's model family since <paramref name="since"/> (QC.04): one series per other unit with
    /// records, and whether this unit (<c>Self</c>) is the outlier. Every site; retired units and checks are left out.
    /// </summary>
    public static (IReadOnlyList<QcTrendSeries> Peers, bool SelfIsOutlier) Peers(int unitId, string checkName, DateTime since)
    {
        var units = EquipmentManager.GetUnits();
        var self = units.FirstOrDefault(u => u.id == unitId);
        if (self is null || FamilyKey(self) is not { } family) return ([], false);
        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name);
        var family_ = units.Where(u => u.id is not null && FamilyKey(u) == family && u.RetiredDate is null).ToList();
        if (family_.Count < 2) return ([], false);
        var ids = string.Join(",", family_.Select(u => u.id!.Value.ToString(CultureInfo.InvariantCulture)));
        var key = NameKey(checkName);
        var checks = Db.Query($"SELECT ID, UnitID, Name FROM QcChecks WHERE UnitID IN ({ids}) AND Active = 1",
                r => (Id: r.Int(0) ?? 0, Unit: r.Int(1) ?? 0, Name: r.Str(2) ?? string.Empty))
            .Where(c => NameKey(c.Name) == key).ToList();
        if (checks.Count < 2) return ([], false);
        var checkIds = string.Join(",", checks.Select(c => c.Id.ToString(CultureInfo.InvariantCulture)));
        var records = Db.Query($"""
                                SELECT ID, CheckID, UnitID, PerformedDate, ResultValue, Status FROM QcRecords
                                WHERE CheckID IN ({checkIds}) AND PerformedDate >= $from AND ResultValue IS NOT NULL
                                ORDER BY PerformedDate, ID
                                """,
            r => new QcRecord(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2) ?? 0, r.Date(3) ?? DateTime.MinValue, null, r.Real(4),
                r.Str(5) ?? QualityControl.Recorded, null), ("$from", since.ToIsoDay()));
        var byUnit = records.GroupBy(r => r.UnitId).ToDictionary(g => g.Key, g => (IReadOnlyList<QcRecord>)g.ToList());
        var labels = family_.ToDictionary(u => u.id!.Value, u => Label(u, u.SiteID is { } s ? sites.GetValueOrDefault(s) : null));
        var outliers = Outliers(byUnit.ToDictionary(kv => labels[kv.Key], kv => (IReadOnlyList<double>)kv.Value.Select(r => r.Value!.Value).ToList()));
        var peers = byUnit.Where(kv => kv.Key != unitId)
            .Select(kv => new QcTrendSeries(labels[kv.Key], kv.Value, outliers.Contains(labels[kv.Key])))
            .OrderBy(s => s.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
        return (peers, outliers.Contains(labels[unitId]));
    }

    /// <summary>
    /// What copying <paramref name="source"/>'s checks to each candidate would do (QC.05, pure): the checks it lacks by name (with
    /// the source's frequency, limits, units and working days), how many it already has, and whether it is in the same family.
    /// </summary>
    public static IReadOnlyList<QcCopyTarget> CopyPlan(Units source, IReadOnlyList<QcCheck> sourceChecks,
        IEnumerable<(Units Unit, string Label, IReadOnlyCollection<string> CheckNames)> candidates, DateTime today)
    {
        var family = FamilyKey(source);
        var targets = new List<QcCopyTarget>();
        foreach (var (unit, label, names) in candidates)
        {
            if (unit.id == source.id) continue;
            var have = names.Select(NameKey).ToHashSet();
            var same = family is not null && FamilyKey(unit) == family;
            var toAdd = same
                ? sourceChecks.Where(c => !have.Contains(NameKey(c.Name))).Select(c =>
                {
                    var copy = c.Copy();
                    copy.Id = null;
                    copy.UnitId = unit.id ?? 0;
                    copy.CreatedDate = today.Date;
                    copy.Active = true;
                    return copy;
                }).ToList()
                : [];
            targets.Add(new QcCopyTarget(unit, label, toAdd, sourceChecks.Count(c => have.Contains(NameKey(c.Name))), same));
        }

        return targets.OrderByDescending(t => t.SameFamily).ThenBy(t => t.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>The copy plan for a unit (QC.05): every other unit of the same make and model with its check names, then any other unit of the modality.</summary>
    public static IReadOnlyList<QcCopyTarget> CopyPlanFor(int sourceUnitId, DateTime today)
    {
        var units = EquipmentManager.GetUnits();
        var source = units.FirstOrDefault(u => u.id == sourceUnitId) ?? throw new InvalidOperationException("That unit no longer exists.");
        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name);
        var sourceChecks = QualityControl.ChecksFor(sourceUnitId);
        var candidates = units.Where(u => u.id is not null && u.id != sourceUnitId && u.RetiredDate is null
                                          && (FamilyKey(u) == FamilyKey(source) || Modalities.Is(u.Modality, source.Modality ?? string.Empty)))
            .ToList();
        var names = Db.Query("SELECT UnitID, Name FROM QcChecks WHERE Active = 1", r => (Unit: r.Int(0) ?? 0, Name: r.Str(1) ?? string.Empty))
            .ToLookup(x => x.Unit, x => x.Name);
        return CopyPlan(source, sourceChecks,
            candidates.Select(u => (u, Label(u, u.SiteID is { } s ? sites.GetValueOrDefault(s) : null), (IReadOnlyCollection<string>)names[u.id!.Value].ToList())),
            today);
    }

    /// <summary>Copies the planned checks to the chosen units in one transaction (all or none). Returns how many checks were added.</summary>
    public static int Copy(IEnumerable<QcCopyTarget> chosen)
    {
        var checks = chosen.Where(t => t.SameFamily).SelectMany(t => t.ToAdd).ToList();
        if (checks.Count == 0) return 0;
        QualityControl.AddChecks(checks);
        return checks.Count;
    }
}

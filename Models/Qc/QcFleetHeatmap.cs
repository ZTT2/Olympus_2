using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models.Qc;

/// <summary>
/// The fleet heat map of QC checks (QC.17): units across, checks down (matched by name), each cell the z-score of the unit's last
/// three values of that check against its own earlier values (<see cref="TrendStatistics.RecentZ"/>) over the last
/// <see cref="Days"/> days. A row or a column of warm cells shows a problem across a model or a site at a glance. Drawn by the
/// shared <c>Controls/HeatMapGrid</c> with <see cref="HeatMapScale.ZScore"/>.
/// </summary>
public static class QcFleetHeatmap
{
    public const int Days = 90;

    /// <summary>One unit's values of one check, oldest first.</summary>
    public sealed record Series(string UnitLabel, string CheckName, IReadOnlyList<double> Values);

    /// <summary>The heat map from each unit's series (pure). A series with too few values gets an empty cell ("—").</summary>
    public static HeatMapData Build(IEnumerable<Series> series)
    {
        var list = series.ToList();
        var rows = list.GroupBy(s => s.CheckName.Trim(), StringComparer.CurrentCultureIgnoreCase).Select(g => g.Key)
            .OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToList();
        var canonical = rows.ToDictionary(r => r, r => r, StringComparer.CurrentCultureIgnoreCase);
        return HeatMapData.From(list.Select(s =>
        {
            var z = TrendStatistics.RecentZ(s.Values);
            var text = z is { } v ? v.ToString("0.0", CultureInfo.CurrentCulture) : "—";
            var tip = z is { } zz
                ? $"{s.UnitLabel} · {s.CheckName}: last 3 values {zz.ToString("+0.0;-0.0;0.0", CultureInfo.CurrentCulture)} SD from this unit's earlier values"
                : $"{s.UnitLabel} · {s.CheckName}: {s.Values.Count} values, too few to compare";
            return (canonical[s.CheckName.Trim()], s.UnitLabel, new HeatMapCell(z, text, tip));
        }), rows);
    }

    /// <summary>The heat map of every unit in service with numeric QC values (optionally one site and one modality), in three queries.</summary>
    public static HeatMapData Read(DateTime today, int? siteId = null, string? modality = null)
    {
        var snapshot = SitesAndUnits.Read();
        var units = snapshot.Sites.Where(s => s.SiteID is { } id && (siteId is null || id == siteId))
            .SelectMany(s => snapshot.UnitsOf(s.SiteID!.Value).Where(u => u.id is not null && u.RetiredDate is null
                                                                          && (modality is null || string.Equals(u.Modality, modality, StringComparison.OrdinalIgnoreCase)))
                .Select(u => (Unit: u, Label: QcFleet.Label(u, siteId is null ? s.Name : null))))
            .ToList();
        if (units.Count == 0) return HeatMapData.Empty;
        // Two units with the same label (same room name) each keep their own column.
        var labels = units.GroupBy(u => u.Label, StringComparer.CurrentCultureIgnoreCase)
            .SelectMany(g => g.Count() == 1 ? g.Select(u => (u.Unit, u.Label)) : g.Select(u => (u.Unit, Label: $"{u.Label} ({u.Unit.SerialNumber ?? u.Unit.id.ToString()})")))
            .ToDictionary(u => u.Unit.id!.Value, u => u.Label);
        var list = string.Join(",", labels.Keys.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var checks = Db.Query($"SELECT ID, UnitID, Name FROM QcChecks WHERE Active = 1 AND UnitID IN ({list})",
            r => (Id: r.Int(0) ?? 0, Unit: r.Int(1) ?? 0, Name: r.Str(2) ?? string.Empty)).ToDictionary(c => c.Id);
        if (checks.Count == 0) return HeatMapData.Empty;
        var values = Db.Query($"""
                               SELECT CheckID, ResultValue FROM QcRecords
                               WHERE UnitID IN ({list}) AND ResultValue IS NOT NULL AND PerformedDate >= $from
                               ORDER BY PerformedDate, ID
                               """, r => (Check: r.Int(0) ?? 0, Value: r.Real(1) ?? 0),
                ("$from", today.Date.AddDays(-Days).ToIsoDay()))
            .Where(v => checks.ContainsKey(v.Check)).ToLookup(v => v.Check, v => v.Value);
        return Build(checks.Values.Where(c => values[c.Id].Any())
            .Select(c => new Series(labels[c.Unit], c.Name, values[c.Id].ToList())));
    }
}

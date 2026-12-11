using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>One line of a revision comparison: a group (Design, or a barrier's name), the field, both values and whether it changed.</summary>
public sealed record RevisionDiffRow(string Group, string Field, string Left, string Right, bool Changed)
{
    /// <summary>"Changed", "Same", "Added" or "Removed".</summary>
    public string State => !Changed ? "Same" : Left == "—" && Field == "Barrier" ? "Added" : Right == "—" && Field == "Barrier" ? "Removed" : "Changed";

    /// <summary>The pill tone: Warn for a change, Neutral for the same.</summary>
    public string Tone => Changed ? "Warn" : "Neutral";
}

/// <summary>
/// Compares two revisions of a shielding design (SHD.02): the design's workload and method fields, then each barrier (matched by its
/// floorplan wall, else its name) field by field: type, material, specified thickness, T, P, distance and the required lead. Items
/// as columns (left, right), changed fields marked, as the shared compare table does (block 5); built here on its own until that
/// block is merged. Pure.
/// </summary>
public static class ShieldingRevisionCompare
{
    private static readonly CultureInfo C = CultureInfo.CurrentCulture;

    private static string N(double? v, string unit = "") => v is { } x ? x.ToString("0.###", C) + unit : "—";
    private static string T(string? v) => string.IsNullOrWhiteSpace(v) ? "—" : v.Trim();

    public static List<RevisionDiffRow> Compare(ShieldingDesign left, ShieldingDesign right)
    {
        var rows = new List<RevisionDiffRow>();
        void Add(string group, string field, string l, string r) => rows.Add(new RevisionDiffRow(group, field, l, r, l != r));

        const string design = "Design";
        Add(design, "Status", T(left.Status), T(right.Status));
        Add(design, "Calculation method", left.EffectiveCalculationMethod, right.EffectiveCalculationMethod);
        Add(design, "Designer", T(left.Designer), T(right.Designer));
        if (left.IsCt || right.IsCt)
        {
            Add(design, "Head procedures / wk", N(left.HeadProceduresPerWeek), N(right.HeadProceduresPerWeek));
            Add(design, "Body procedures / wk", N(left.BodyProceduresPerWeek), N(right.BodyProceduresPerWeek));
            Add(design, "Head DLP", N(left.HeadDlp, " mGy·cm"), N(right.HeadDlp, " mGy·cm"));
            Add(design, "Body DLP", N(left.BodyDlp, " mGy·cm"), N(right.BodyDlp, " mGy·cm"));
        }
        else
        {
            Add(design, "Workload", N(left.PatientsPerWeek, " pt/wk"), N(right.PatientsPerWeek, " pt/wk"));
            Add(design, "Workload per patient", N(left.WorkloadPerPatient, " mA·min"), N(right.WorkloadPerPatient, " mA·min"));
            Add(design, "Workload distribution", T(left.WorkloadDistribution), T(right.WorkloadDistribution));
        }

        var leftKeys = Keyed(left.Barriers);
        var rightKeys = Keyed(right.Barriers);
        foreach (var key in leftKeys.Keys.Concat(rightKeys.Keys).Distinct())
        {
            leftKeys.TryGetValue(key, out var l);
            rightKeys.TryGetValue(key, out var r);
            var name = T((r ?? l)!.Name);
            if (l is null || r is null)
            {
                Add(name, "Barrier", l is null ? "—" : Summary(l), r is null ? "—" : Summary(r));
                continue;
            }

            Add(name, "Type", T(l.BarrierType), T(r.BarrierType));
            Add(name, "Material", T(l.Material), T(r.Material));
            Add(name, "Specified", T(l.SpecifiedThickness ?? l.Thickness), T(r.SpecifiedThickness ?? r.Thickness));
            Add(name, "Required lead", RequiredLead(l), RequiredLead(r));
            Add(name, "Occupancy T", N(l.OccupancyFactor), N(r.OccupancyFactor));
            Add(name, "Design goal P", N(l.DesignGoal), N(r.DesignGoal));
            Add(name, "Distance", N(l.Distance, " m"), N(r.Distance, " m"));
        }

        return rows;
    }

    /// <summary>The number of changed lines.</summary>
    public static int Changes(IEnumerable<RevisionDiffRow> rows) => rows.Count(r => r.Changed);

    private static string RequiredLead(ShieldingBarrier b)
    {
        var lead = Data.ShieldingMaterials.IsLead(b.Material) ? b.RequiredThickness : b.RequiredLeadEquivalent;
        return lead is { } x ? x.ToString("0.##", C) + " mm Pb" : "—";
    }

    private static string Summary(ShieldingBarrier b) => $"{T(b.SpecifiedThickness ?? b.Thickness)} {T(b.Material)}".Trim();

    /// <summary>Barriers by wall id, else by name (a repeated name gets "#2").</summary>
    private static Dictionary<string, ShieldingBarrier> Keyed(IEnumerable<ShieldingBarrier> barriers)
    {
        var result = new Dictionary<string, ShieldingBarrier>(StringComparer.Ordinal);
        foreach (var b in barriers)
        {
            var key = b.WallId ?? "name:" + (b.Name?.Trim().ToLowerInvariant() ?? "");
            var k = key;
            for (var n = 2; result.ContainsKey(k); n++) k = key + "#" + n.ToString(CultureInfo.InvariantCulture);
            result[k] = b;
        }

        return result;
    }
}

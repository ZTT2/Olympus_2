using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Models;

/// <summary>
/// The audit rows for a saved design: every changed calculation input and every changed barrier value, recorded
/// under the design. Barriers are stored by delete and re-insert, so they are matched by a label key, never by row ID.
/// </summary>
public static partial class ShieldingManager
{
    /// <summary>Text for "added" and "removed" barriers and for a changed floorplan (the plan data is never logged).</summary>
    internal const string AuditAdded = "added", AuditRemoved = "removed", AuditChanged = "changed";

    private const string UnnamedBarrier = "(unnamed)";

    /// <summary>
    /// The design inputs that the UPDATE statement writes and that the core field list in <see cref="UpdateDesign"/>
    /// does not cover. Numbers use the invariant culture, so the text doesn't depend on the machine's language.
    /// </summary>
    internal static IEnumerable<(string Field, string? Before, string? After)> DesignInputChanges(ShieldingDesign before, ShieldingDesign after)
    {
        yield return ("WorkloadDistribution", before.WorkloadDistribution, after.WorkloadDistribution);
        yield return ("PatientsPerWeek", AuditText(before.PatientsPerWeek), AuditText(after.PatientsPerWeek));
        yield return ("WorkloadPerPatient", AuditText(before.WorkloadPerPatient), AuditText(after.WorkloadPerPatient));
        yield return ("BeamKvp", AuditText(before.BeamKvp), AuditText(after.BeamKvp));
        yield return ("TubeOutput", AuditText(before.TubeOutput), AuditText(after.TubeOutput));
        yield return ("HeadProceduresPerWeek", AuditText(before.HeadProceduresPerWeek), AuditText(after.HeadProceduresPerWeek));
        yield return ("BodyProceduresPerWeek", AuditText(before.BodyProceduresPerWeek), AuditText(after.BodyProceduresPerWeek));
        yield return ("HeadDlp", AuditText(before.HeadDlp), AuditText(after.HeadDlp));
        yield return ("BodyDlp", AuditText(before.BodyDlp), AuditText(after.BodyDlp));
        yield return ("CtKvp", AuditText(before.CtKvp), AuditText(after.CtKvp));
        yield return ("CtContrastRepeatPercent", AuditText(before.CtContrastRepeatPercent), AuditText(after.CtContrastRepeatPercent));
        yield return ("NmHourlyCheck", AuditText(before.NmHourlyCheck), AuditText(after.NmHourlyCheck));
        yield return ("OutsideDesigner", before.OutsideDesigner, after.OutsideDesigner);
        yield return ("OutsideCompany", before.OutsideCompany, after.OutsideCompany);
        yield return ("OutsideReportReference", before.OutsideReportReference, after.OutsideReportReference);
        yield return ("FloorplanImagePath", before.FloorplanImagePath, after.FloorplanImagePath);
        if (!string.Equals(Blank(before.FloorplanData), Blank(after.FloorplanData), StringComparison.Ordinal))
            yield return ("Floorplan", null, AuditChanged);
    }

    /// <summary>
    /// One entry per changed barrier value, named "Barrier &lt;key&gt; · &lt;field&gt;", plus one entry per added or
    /// removed barrier, named "Barrier &lt;key&gt;". See <see cref="BarrierKeys"/> for the key.
    /// </summary>
    internal static IEnumerable<(string Field, string? Before, string? After)> BarrierChanges(
        IReadOnlyList<ShieldingBarrier> before, IReadOnlyList<ShieldingBarrier> after)
    {
        var old = BarrierKeys(before);
        var now = BarrierKeys(after);
        var nowByKey = new Dictionary<string, ShieldingBarrier>(StringComparer.Ordinal);
        foreach (var (key, barrier) in now) nowByKey[key] = barrier;
        var oldKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (key, b) in old)
        {
            oldKeys.Add(key);
            if (!nowByKey.TryGetValue(key, out var a))
            {
                yield return ($"Barrier {key}", BarrierName(b), AuditRemoved);
                continue;
            }

            foreach (var (field, was, isNow) in BarrierValues(b, a))
                yield return ($"Barrier {key} · {field}", was, isNow);
        }

        foreach (var (key, _) in now)
            if (!oldKeys.Contains(key))
                yield return ($"Barrier {key}", null, AuditAdded);
    }

    /// <summary>
    /// Each barrier with its audit key: its WallId when it has one, else "&lt;Name&gt;#&lt;n&gt;", where n is its
    /// 1-based position among the design's barriers with the same name. A key that would repeat (two barriers
    /// with one WallId) gets "#&lt;n&gt;" added, so every key is unique.
    /// </summary>
    internal static List<(string Key, ShieldingBarrier Barrier)> BarrierKeys(IReadOnlyList<ShieldingBarrier> barriers)
    {
        var keyed = new List<(string, ShieldingBarrier)>(barriers.Count);
        var perName = new Dictionary<string, int>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var barrier in barriers)
        {
            string key;
            if (!string.IsNullOrWhiteSpace(barrier.WallId))
                key = barrier.WallId.Trim();
            else
            {
                var name = BarrierName(barrier);
                perName[name] = perName.GetValueOrDefault(name) + 1;
                key = $"{name}#{perName[name].ToString(CultureInfo.InvariantCulture)}";
            }

            var unique = key;
            for (var n = 2; !used.Add(unique); n++) unique = $"{key}#{n.ToString(CultureInfo.InvariantCulture)}";
            keyed.Add((unique, barrier));
        }

        return keyed;
    }

    /// <summary>Every stored barrier column except WallId, which is the key (so it can't differ on a matched pair).</summary>
    private static IEnumerable<(string Field, string? Before, string? After)> BarrierValues(ShieldingBarrier b, ShieldingBarrier a)
    {
        yield return ("Name", b.Name, a.Name);
        yield return ("BarrierType", b.BarrierType, a.BarrierType);
        yield return ("AdjacentArea", b.AdjacentArea, a.AdjacentArea);
        yield return ("Material", b.Material, a.Material);
        yield return ("Distance", AuditText(b.Distance), AuditText(a.Distance));
        yield return ("OccupancyFactor", AuditText(b.OccupancyFactor), AuditText(a.OccupancyFactor));
        yield return ("UseFactor", AuditText(b.UseFactor), AuditText(a.UseFactor));
        yield return ("DesignGoal", AuditText(b.DesignGoal), AuditText(a.DesignGoal));
        yield return ("Thickness", b.Thickness, a.Thickness);
        yield return ("Preshielding", b.Preshielding, a.Preshielding);
        yield return ("PreshieldingCustom", AuditText(b.PreshieldingCustom), AuditText(a.PreshieldingCustom));
        yield return ("SecondaryKerma", b.SecondaryKerma, a.SecondaryKerma);
        yield return ("SpecifiedThickness", b.SpecifiedThickness, a.SpecifiedThickness);
        yield return ("RequiredByDesigner", b.RequiredByDesigner, a.RequiredByDesigner);
        yield return ("RequiredThickness", AuditText(b.RequiredThickness), AuditText(a.RequiredThickness));
        yield return ("RequiredLeadEquivalent", AuditText(b.RequiredLeadEquivalent), AuditText(a.RequiredLeadEquivalent));
        yield return ("Notes", b.Notes, a.Notes);
    }

    private static string BarrierName(ShieldingBarrier barrier) =>
        string.IsNullOrWhiteSpace(barrier.Name) ? UnnamedBarrier : barrier.Name.Trim();

    private static string Blank(string? text) => text ?? string.Empty;

    private static string? AuditText(double? value) => value?.ToString("R", CultureInfo.InvariantCulture);

    private static string? AuditText(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    private static string? AuditText(bool? value) => value?.ToString(CultureInfo.InvariantCulture);
}

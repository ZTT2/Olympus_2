using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// An interval preset (ADM.08): a regulator's or accreditor's physicist survey intervals per modality, which Administration ›
/// Practice › Test Intervals can apply in one step. Only the modalities it names change; the others, and every unit's own
/// interval, stay as they are.
/// </summary>
/// <param name="Name">The name in the preset list ("MQSA (federal)").</param>
/// <param name="Source">Where the rule comes from, shown under the list ("21 CFR 900.12(e)(9)").</param>
/// <param name="Months">Modality (a <see cref="Modalities"/> name) → interval in months.</param>
public sealed record IntervalPreset(string Name, string Source, IReadOnlyDictionary<string, int> Months);

/// <summary>One standard interval a preset changes: the modality, its interval now and the preset's.</summary>
public sealed record IntervalPresetChange(string Modality, int Was, int Months)
{
    /// <summary>"CT: 24 → 12 months".</summary>
    public string Text => $"{Modality}: {Was} → {Months.ToString(CultureInfo.CurrentCulture)} {(Months == 1 ? "month" : "months")}";
}

/// <summary>
/// The built-in interval presets (ADM.08) and what applying one changes. Only federal and accreditation rules are built in;
/// state rules differ by state and change often, so they wait until someone checks each value against the state's text.
/// </summary>
public static class IntervalPresets
{
    /// <summary>
    /// MQSA: a medical physicist surveys each mammography unit at least once a year (21 CFR 900.12(e)(9)). Interventional
    /// (stereotactic) units are outside MQSA, so only the mammography room is in it.
    /// </summary>
    public static readonly IntervalPreset Mqsa = new("MQSA (federal)", "21 CFR 900.12(e)(9): a medical physicist surveys each mammography unit at least once a year.",
        new Dictionary<string, int> { [Modalities.MammoRoom] = 12 });

    /// <summary>
    /// ACR accreditation: an annual medical physicist survey of each accredited unit (CT, MRI, ultrasound, nuclear medicine,
    /// PET, mammography with its review monitors, and stereotactic breast biopsy).
    /// </summary>
    public static readonly IntervalPreset AcrAnnual = new("ACR accreditation (annual surveys)",
        "ACR accreditation programmes: an annual medical physicist survey of each accredited unit.",
        new Dictionary<string, int>
        {
            [Modalities.CT] = 12,
            [Modalities.MRI] = 12,
            [Modalities.Ultrasound] = 12,
            [Modalities.MammoRoom] = 12,
            [Modalities.MammoStereotactic] = 12,
            [Modalities.MammoMonitor] = 12,
            [Modalities.NMGammaCamera] = 12,
            [Modalities.NMPET] = 12
        });

    /// <summary>Every built-in preset, in list order.</summary>
    public static readonly IReadOnlyList<IntervalPreset> BuiltIn = new[] { Mqsa, AcrAnnual };

    /// <summary>
    /// The standard intervals <paramref name="preset"/> changes, given the intervals now (a modality without a stored interval
    /// counts as <see cref="TestSchedule.DefaultIntervalMonths"/>), in <see cref="Modalities.All"/> order. Empty when the
    /// preset changes nothing.
    /// </summary>
    public static List<IntervalPresetChange> ChangesFor(IntervalPreset preset, IReadOnlyDictionary<string, int> current)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(current);
        return preset.Months
            .Select(p => new IntervalPresetChange(p.Key, current.TryGetValue(p.Key, out var was) ? was : TestSchedule.DefaultIntervalMonths, p.Value))
            .Where(c => c.Was != c.Months)
            .OrderBy(c => Array.IndexOf(Modalities.All, c.Modality))
            .ToList();
    }

    /// <summary>
    /// Applies <paramref name="preset"/>: sets each interval it changes in one transaction (each change audited like a
    /// single one). Returns what changed, for the toast and for Undo (<see cref="Restore"/>).
    /// </summary>
    public static List<IntervalPresetChange> Apply(IntervalPreset preset)
    {
        var changes = ChangesFor(preset, TestSchedule.GetIntervals());
        TestSchedule.SetIntervals(changes.Select(c => (c.Modality, c.Months)));
        return changes;
    }

    /// <summary>Puts back the intervals <paramref name="changes"/> replaced (the Undo of <see cref="Apply"/>).</summary>
    public static void Restore(IEnumerable<IntervalPresetChange> changes) =>
        TestSchedule.SetIntervals(changes.Select(c => (c.Modality, c.Was)));
}

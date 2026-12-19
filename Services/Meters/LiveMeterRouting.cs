using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Services.Meters;

/// <summary>The value of an exposure that goes into the focused reading, in the reading's unit, or why none does.</summary>
public sealed record MeterPick(MeterReading? Reading, double? Value, string? Problem)
{
    public static MeterPick Refused(string problem) => new(null, null, problem);
}

/// <summary>
/// Which of an exposure's values the live meter link (B3.27) enters in the focused reading. The rules keep a value out of a reading it
/// may not belong in:
/// <list type="bullet">
/// <item>Reading with a unit: only values with a unit of the same quantity (µGy into mGy moves the decimal point,
/// <see cref="MeasurementUnits.Compare"/>). One such value is entered; with several, the one whose name the reading's label contains,
/// else none. A value without a unit is never entered there.</item>
/// <item>Reading without a unit: only the value whose name the label contains (kV into "Measured kVp"); a unit-less value also when it
/// is the only value sent. A value with a unit goes in only by its name.</item>
/// </list>
/// Anything else is refused with a reason for the panel, so a dose never lands in a kV box.
/// </summary>
public static class LiveMeterRouting
{
    public static MeterPick Pick(IReadOnlyList<MeterReading> readings, string? unit, string? label)
    {
        var values = readings.Where(r => r.Value is not null).ToList();
        if (values.Count == 0) return MeterPick.Refused("The meter sent no value.");
        return string.IsNullOrWhiteSpace(unit) ? PickWithoutUnit(values, label) : PickWithUnit(values, unit.Trim(), label);
    }

    private static MeterPick PickWithUnit(List<MeterReading> values, string unit, string? label)
    {
        var fits = values.Where(r => !string.IsNullOrWhiteSpace(r.Unit))
            .Select(r => (Reading: r, Check: MeasurementUnits.Compare(r.Unit, unit)))
            .Where(c => c.Check.Fit is UnitFit.Fill or UnitFit.Convert)
            .ToList();
        if (fits.Count == 0)
            return MeterPick.Refused(values.All(r => string.IsNullOrWhiteSpace(r.Unit))
                ? $"The meter sent values without a unit, and this reading is in {unit}: not entered ({MeterLine.Describe(values)})."
                : $"The meter sent nothing in {unit} ({MeterLine.Describe(values)}).");
        var chosen = fits.Count == 1 ? fits[0] : fits.Where(c => Names(label, c.Reading.Name)).ToList() is [var only] ? only : default;
        if (chosen.Reading is null)
            return MeterPick.Refused($"The meter sent several values in {unit} ({string.Join(", ", fits.Select(f => f.Reading.Name))}) " +
                                     "and the reading's label names none of them.");
        if (chosen.Check.Fit == UnitFit.Fill) return new MeterPick(chosen.Reading, chosen.Reading.Value, null);
        return MeasurementUnits.TryShift(chosen.Reading.Value!.Value, chosen.Check.Shift, out var shifted)
            ? new MeterPick(chosen.Reading, (double)shifted, null)
            : MeterPick.Refused($"{chosen.Reading.Name} could not be converted to {unit}.");
    }

    private static MeterPick PickWithoutUnit(List<MeterReading> values, string? label)
    {
        var named = values.Where(r => Names(label, r.Name)).ToList();
        if (named.Count == 1) return new MeterPick(named[0], named[0].Value, null);
        if (named.Count > 1) return MeterPick.Refused("The reading's label names more than one of the meter's values.");
        if (values.Count == 1 && string.IsNullOrWhiteSpace(values[0].Unit)) return new MeterPick(values[0], values[0].Value, null);
        return MeterPick.Refused(values.Count == 1
            ? $"The meter sent {MeterLine.Describe(values)} and this reading has no unit: give the input a unit, or a label that names the value."
            : "The meter sent several values and the reading has no unit to choose by: give the input a unit, or a label that names one of them.");
    }

    /// <summary>True when <paramref name="label"/> contains <paramref name="name"/> as a whole word ("kV" also in "kVp").</summary>
    private static bool Names(string? label, string name)
    {
        if (string.IsNullOrWhiteSpace(label) || name.Length == 0) return false;
        var at = label.IndexOf(name, StringComparison.OrdinalIgnoreCase);
        while (at >= 0)
        {
            var before = at == 0 || !char.IsLetter(label[at - 1]);
            var end = at + name.Length;
            var after = end >= label.Length || !char.IsLetter(label[end]) || (name.Equals("kV", StringComparison.OrdinalIgnoreCase) && label[end] is 'p' or 'P');
            if (before && after) return true;
            at = label.IndexOf(name, at + 1, StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }
}

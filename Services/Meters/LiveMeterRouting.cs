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
/// Which of an exposure's values the live meter link (B3.27) enters in the focused reading. With a unit on the reading: the value in
/// that unit, else one of the same quantity converted (µGy into mGy moves the decimal point, <see cref="MeasurementUnits.Compare"/>);
/// a value of another quantity is never entered. Without a unit: the value whose name the reading's label contains (kV into "Measured
/// kV"), or the only value. Anything else is refused with a reason, so a dose never lands in a kV box.
/// </summary>
public static class LiveMeterRouting
{
    public static MeterPick Pick(IReadOnlyList<MeterReading> readings, string? unit, string? label)
    {
        var values = readings.Where(r => r.Value is not null).ToList();
        if (values.Count == 0) return MeterPick.Refused("The meter sent no value.");
        if (!string.IsNullOrWhiteSpace(unit))
        {
            var withUnit = values.Where(r => !string.IsNullOrWhiteSpace(r.Unit)).Select(r => (Reading: r, Check: MeasurementUnits.Compare(r.Unit, unit))).ToList();
            var exact = withUnit.FirstOrDefault(c => c.Check.Fit == UnitFit.Fill && c.Check.Shift == 0);
            if (exact.Reading is not null) return new MeterPick(exact.Reading, exact.Reading.Value, null);
            var convert = withUnit.FirstOrDefault(c => c.Check.Fit == UnitFit.Convert);
            if (convert.Reading is not null)
                return MeasurementUnits.TryShift(convert.Reading.Value!.Value, convert.Check.Shift, out var shifted)
                    ? new MeterPick(convert.Reading, (double)shifted, null)
                    : MeterPick.Refused($"{convert.Reading.Name} could not be converted to {unit}.");
            // a value without a unit fits only by its name, or as the only value
            if (ByName(values.Where(r => string.IsNullOrWhiteSpace(r.Unit)), label, unit) is { } named) return new MeterPick(named, named.Value, null);
            return MeterPick.Refused($"The meter sent nothing in {unit.Trim()} ({MeterLine.Describe(values)}).");
        }
        if (ByName(values, label, null) is { } byName) return new MeterPick(byName, byName.Value, null);
        if (values.Count == 1) return new MeterPick(values[0], values[0].Value, null);
        return MeterPick.Refused("The meter sent several values and the reading has no unit to choose by: give the input a unit, or a label that names one of them.");
    }

    /// <summary>The value whose name is in the label (or the unit), when exactly one is.</summary>
    private static MeterReading? ByName(IEnumerable<MeterReading> values, string? label, string? unit)
    {
        var text = $"{label} {unit}";
        if (string.IsNullOrWhiteSpace(text)) return null;
        var matches = values.Where(r => r.Name.Length > 0 && Contains(text, r.Name)).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    private static bool Contains(string text, string word)
    {
        // whole words only, so "Time" is not found in "Timer" and "kV" is found in "kVp"
        var at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        while (at >= 0)
        {
            var before = at == 0 || !char.IsLetter(text[at - 1]);
            var end = at + word.Length;
            var after = end >= text.Length || !char.IsLetter(text[end]) || (word.Equals("kV", StringComparison.OrdinalIgnoreCase) && text[end] is 'p' or 'P');
            if (before && after) return true;
            at = text.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }
}

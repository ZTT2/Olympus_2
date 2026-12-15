using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Olympus_2.Models.Testing;

/// <summary>One input of a test with the values entered so far, for reading back (Q49).</summary>
public sealed record ReadbackLine(string Test, string Label, string? Unit, IReadOnlyList<string> Values);

/// <summary>
/// The sentence Olympus says when it reads a section's entered values back (Q49): each test with its values and their unit in words, so the
/// physicist can check them by ear without looking away from the equipment. Empty values are skipped; a test with nothing entered is not
/// mentioned. Pure.
/// </summary>
public static class ReadingReadback
{
    private static readonly Dictionary<string, string> UnitWords = new(StringComparer.Ordinal)
    {
        ["mGy"] = "milligray", ["µGy"] = "microgray", ["uGy"] = "microgray", ["Gy"] = "gray", ["mGy/min"] = "milligray per minute",
        ["mGy/s"] = "milligray per second", ["µGy/s"] = "microgray per second", ["mR"] = "milliroentgen", ["R"] = "roentgen",
        ["mm"] = "millimetres", ["cm"] = "centimetres", ["m"] = "metres", ["kV"] = "kilovolts", ["kVp"] = "kilovolts", ["mA"] = "milliamps",
        ["mAs"] = "milliamp seconds", ["ms"] = "milliseconds", ["s"] = "seconds", ["min"] = "minutes", ["%"] = "percent",
        ["HU"] = "Hounsfield units", ["mm Al"] = "millimetres of aluminium", ["mmAl"] = "millimetres of aluminium",
        ["lp/mm"] = "line pairs per millimetre", ["lp/cm"] = "line pairs per centimetre", ["°"] = "degrees", ["mSv"] = "millisievert",
        ["µSv"] = "microsievert", ["cd/m²"] = "candela per square metre",
    };

    /// <summary>How a unit is said ("mGy" → "milligray"); an unknown unit is said as written.</summary>
    public static string SayUnit(string? unit)
    {
        var trimmed = unit?.Trim() ?? "";
        return trimmed.Length == 0 ? "" : UnitWords.TryGetValue(trimmed, out var words) ? words : trimmed;
    }

    /// <summary>A value as it is said: "-5" is "minus 5"; text (Pass, N/A) is kept.</summary>
    public static string SayValue(string value)
    {
        var trimmed = value.Trim();
        return trimmed.StartsWith('-') || trimmed.StartsWith('−') ? "minus " + trimmed[1..].Trim() : trimmed.Replace("N/A", "not applicable", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The text to speak: "Output repeatability. Output 10, 10.1, 12 percent. Noise 3.2 HU." A test whose only input is named like the test
    /// says its name once. Nothing entered gives "No values entered yet."
    /// </summary>
    public static string Say(IEnumerable<ReadbackLine> lines)
    {
        var text = new StringBuilder();
        string? lastTest = null;
        foreach (var line in lines)
        {
            var values = line.Values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(SayValue).ToList();
            if (values.Count == 0) continue;
            var unit = SayUnit(line.Unit);
            var spoken = string.Join(", ", values) + (unit.Length > 0 ? " " + unit : "");
            var sameName = string.Equals(line.Label, line.Test, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(line.Label);
            if (lastTest != line.Test)
            {
                lastTest = line.Test;
                text.Append(line.Test).Append(sameName ? " " : ". ");
            }

            if (!sameName) text.Append(line.Label).Append(' ');
            text.Append(spoken).Append(". ");
        }

        return text.Length == 0 ? "No values entered yet." : text.ToString().TrimEnd();
    }
}
